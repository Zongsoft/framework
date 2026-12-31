using System;
using System.IO;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Zongsoft.Data.Common;

partial class DataSession
{
	#region 活动读取器
	private HashSet<SessionReader> _readers;
	private SessionReader _physicalReader;

	private void Attach(SessionReader reader)
	{
		lock(_synchrolock)
		{
			if(this.IsCompletionRequested || this.IsAmbientClosing())
				throw new DataException(Properties.Resources.DataSession_Completed_Message);

			(_readers ??= []).Add(reader);
			_physicalReader = reader;
		}
	}

	private void Detach(SessionReader reader, bool completed)
	{
		lock(_synchrolock)
		{
			if(ReferenceEquals(_physicalReader, reader))
				_physicalReader = null;

			if(completed && _readers.Remove(reader))
				this.ExitIfIdle();
		}
	}

	private ValueTask BufferReaderAsync(CancellationToken cancellation)
	{
		if(_ambient == null)
			return ValueTask.CompletedTask;

		SessionReader reader;

		lock(_synchrolock)
		{
			if(this.IsAmbientClosing() || this.IsCompletionRequested)
				throw new DataException(Properties.Resources.DataSession_Completed_Message);

			reader = _physicalReader;
		}

		return reader == null ? ValueTask.CompletedTask : reader.BufferAsync(cancellation);
	}

	private async ValueTask ReclaimReadersAsync()
	{
		SessionReader[] readers;

		lock(_synchrolock)
			readers = _readers == null ? [] : [.. _readers];

		foreach(var reader in readers)
		{
			try { await reader.CloseAsync(true, out _).ConfigureAwait(false); }
			catch(Exception exception) { await this.ReportAsync(exception, nameof(DbDataReader)).ConfigureAwait(false); }
		}
	}
	#endregion

	#region 缓冲读取器
	// 每个结果集保留原列顺序和名称。当前行仍可供后续从属查询读取关联参数。
	private sealed class BufferedReader : DbDataReader, IDbColumnSchemaGenerator
	{
		private readonly List<ResultSet> _results = [];
		private int _index;
		private int _position;
		private bool _closed;
		private int _affected;

		private ResultSet Current => _results[_index];
		private object[] Values => this.Current.Rows[_position];

		public static async ValueTask<BufferedReader> CreateAsync(DbDataReader source, bool positioned, SessionReader owner, CancellationToken cancellation)
		{
			var buffer = new BufferedReader { _position = positioned ? 0 : -1 };

			while(true)
			{
				// 关闭原生读取器之前，为后续拦截器保留当前结果集的列定义。
				var columns = owner.Interception != null && source.FieldCount > 0 ?
					await DataReaderExtension.GetSchemaAsync(source, cancellation).ConfigureAwait(false) : null;
				var result = new ResultSet(source, columns);
				buffer._results.Add(result);

				if(positioned)
					result.Append(source);

				while(true)
				{
					using(owner.Measure())
					{
						if(!await source.ReadAsync(cancellation).ConfigureAwait(false))
							break;
					}

					cancellation.ThrowIfCancellationRequested();
					result.Append(source);
				}

				positioned = false;

				using(owner.Measure())
				{
					if(!await source.NextResultAsync(cancellation).ConfigureAwait(false))
						break;
				}
			}

			buffer._affected = source.RecordsAffected;
			return buffer;
		}

		public override bool Read()
		{
			ObjectDisposedException.ThrowIf(_closed, this);
			var rows = this.Current.Rows;

			if((uint)_position < (uint)rows.Count)
				rows[_position] = null;

			return ++_position < rows.Count;
		}

		public override bool NextResult()
		{
			ObjectDisposedException.ThrowIf(_closed, this);

			if(_index + 1 >= _results.Count)
				return false;

			_results[_index++] = null;
			_position = -1;
			return true;
		}

		public override void Close()
		{
			_closed = true;
			_results.Clear();
		}

		public override bool IsClosed => _closed;
		public override int Depth => this.Current.Depth;
		public override int FieldCount => this.Current.Names.Length;
		public ReadOnlyCollection<DbColumn> GetColumnSchema() => this.Current.Columns ?? DataReaderExtension.GetBasicSchema(this);
		public override int VisibleFieldCount => this.Current.VisibleCount;
		public override int RecordsAffected => _affected;
		public override bool HasRows => this.Current.Rows.Count > 0;
		public override object this[int ordinal] => this.Values[ordinal];
		public override object this[string name] => this.Values[this.GetOrdinal(name)];
		public override string GetName(int ordinal) => this.Current.Names[ordinal];
		public override Type GetFieldType(int ordinal) => this.Current.Types[ordinal];
		public override string GetDataTypeName(int ordinal) => this.Current.DataTypes[ordinal];
		public override object GetValue(int ordinal) => this.Values[ordinal];
		public override bool IsDBNull(int ordinal) => this.Values[ordinal] is null or DBNull;

		public override T GetFieldValue<T>(int ordinal)
		{
			var value = this.Values[ordinal];
			if(value is T result)
				return result;

			// SQLite 等驱动可用同一存储类型表示多种字段类型。
			return value is null or DBNull ? throw new InvalidCastException() : Zongsoft.Common.Convert.ConvertValue<T>(value);
		}

		public override bool GetBoolean(int ordinal) => this.GetFieldValue<bool>(ordinal);
		public override byte GetByte(int ordinal) => this.GetFieldValue<byte>(ordinal);
		public override char GetChar(int ordinal) => this.GetFieldValue<char>(ordinal);
		public override DateTime GetDateTime(int ordinal) => this.GetFieldValue<DateTime>(ordinal);
		public override decimal GetDecimal(int ordinal) => this.GetFieldValue<decimal>(ordinal);
		public override double GetDouble(int ordinal) => this.GetFieldValue<double>(ordinal);
		public override float GetFloat(int ordinal) => this.GetFieldValue<float>(ordinal);
		public override Guid GetGuid(int ordinal) => this.GetFieldValue<Guid>(ordinal);
		public override short GetInt16(int ordinal) => this.GetFieldValue<short>(ordinal);
		public override int GetInt32(int ordinal) => this.GetFieldValue<int>(ordinal);
		public override long GetInt64(int ordinal) => this.GetFieldValue<long>(ordinal);
		public override string GetString(int ordinal) => this.GetFieldValue<string>(ordinal);
		public override Stream GetStream(int ordinal) => new MemoryStream((byte[])this.Values[ordinal], false);
		public override TextReader GetTextReader(int ordinal) => new StringReader(this.GetString(ordinal));
		public override IEnumerator GetEnumerator() => throw new NotSupportedException();
		public override long GetBytes(int ordinal, long offset, byte[] buffer, int index, int length) =>
			Copy((byte[])this.Values[ordinal], offset, buffer, index, length);
		public override long GetChars(int ordinal, long offset, char[] buffer, int index, int length) =>
			Copy(this.GetString(ordinal).AsSpan(), offset, buffer, index, length);

		public override int GetOrdinal(string name)
		{
			var ordinal = Array.IndexOf(this.Current.Names, name);

			if(ordinal < 0)
				ordinal = Array.FindIndex(this.Current.Names, item => string.Equals(name, item, StringComparison.OrdinalIgnoreCase));

			return ordinal < 0 ? throw new IndexOutOfRangeException(name) : ordinal;
		}

		public override int GetValues(object[] values)
		{
			var count = Math.Min(values.Length, this.FieldCount);
			Array.Copy(this.Values, values, count);
			return count;
		}

		private static long Copy<T>(ReadOnlySpan<T> source, long offset, T[] destination, int index, int length)
		{
			if(destination == null)
				return source.Length;

			ArgumentOutOfRangeException.ThrowIfNegative(offset);

			if(offset >= source.Length)
				return 0;

			var count = Math.Min(length, source.Length - (int)offset);
			source.Slice((int)offset, count).CopyTo(destination.AsSpan(index, count));
			return count;
		}

		private sealed class ResultSet
		{
			public readonly int Depth;
			public readonly int VisibleCount;
			public readonly ReadOnlyCollection<DbColumn> Columns;
			public readonly string[] Names;
			public readonly string[] DataTypes;
			public readonly Type[] Types;
			public readonly List<object[]> Rows = [];

			public ResultSet(DbDataReader source, ReadOnlyCollection<DbColumn> columns)
			{
				this.Columns = columns;
				this.Depth = source.Depth;
				this.VisibleCount = source.VisibleFieldCount;
				this.Names = new string[source.FieldCount];
				this.DataTypes = new string[source.FieldCount];
				this.Types = new Type[source.FieldCount];

				for(int i = 0; i < source.FieldCount; i++)
				{
					this.Names[i] = source.GetName(i);
					this.DataTypes[i] = source.GetDataTypeName(i);
					this.Types[i] = source.GetFieldType(i);
				}
			}

			public void Append(DbDataReader source)
			{
				var row = new object[this.Names.Length];

				for(int i = 0; i < row.Length; i++)
					row[i] = source.GetValue(i);

				this.Rows.Add(row);
			}
		}
	}
	#endregion
}
