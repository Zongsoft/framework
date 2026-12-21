/*
 *   _____                                ______
 *  /_   /  ____  ____  ____  _________  / __/ /_
 *    / /  / __ \/ __ \/ __ \/ ___/ __ \/ /_/ __/
 *   / /__/ /_/ / / / / /_/ /\_ \/ /_/ / __/ /_
 *  /____/\____/_/ /_/\__  /____/\____/_/  \__/
 *                   /____/
 *
 * Authors:
 *   钟峰(Popeye Zhong) <zongsoft@qq.com>
 *
 * Copyright (c) Zongsoft Studio. All rights reserved.
 *
 * Licensed under the MIT License (see LICENSE).
 */

using System;
using System.Threading;
using System.Data.Common;
using System.Collections;
using System.Globalization;
using System.Threading.Tasks;
using System.Collections.Generic;

using Apache.Arrow;
using InfluxDB3.Client.Write;

namespace Zongsoft.Data.Influx.Common;

/// <summary>以异步方式读取 InfluxDB 的查询结果。</summary>
public class InfluxDataReader : DbDataReader
{
	#region 成员字段
	private readonly CancellationTokenSource _cancellation;
	private readonly IAsyncEnumerator<PointDataValues> _points;
	private readonly IAsyncEnumerator<RecordBatch> _batches;
	private RecordBatch _batch;
	private Column[] _columns;
	private int _index;
	private bool _buffered;
	private bool _hasRows;
	private Task _disposing;
	#endregion

	#region 构造函数
	/// <summary>使用异步数据点序列创建读取器。</summary>
	/// <param name="data">待读取的数据点序列。</param>
	/// <param name="cancellation">用于取消读取操作的令牌。</param>
	public InfluxDataReader(IAsyncEnumerable<PointDataValues> data, CancellationToken cancellation = default)
	{
		ArgumentNullException.ThrowIfNull(data);

		_cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
		_points = data.GetAsyncEnumerator(_cancellation.Token);
	}

	internal InfluxDataReader(IAsyncEnumerable<RecordBatch> data, CancellationToken cancellation)
	{
		_cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
		_batches = data.GetAsyncEnumerator(_cancellation.Token);
	}
	#endregion

	#region 公共属性
	public override object this[int ordinal] => this.GetValue(ordinal);
	public override object this[string name] => this.GetValue(name);

	public override int Depth => 0;
	public override int FieldCount => _columns?.Length ?? 0;
	public override bool HasRows => _hasRows && !this.IsClosed;
	public override bool IsClosed => _disposing != null;
	public override int RecordsAffected => -1;
	#endregion

	#region 取值方法
	/// <summary>按列名读取当前行的值。</summary>
	/// <param name="name">要读取的列名。</param>
	/// <returns>返回指定列的值，空值返回 <see cref="DBNull.Value"/>。</returns>
	public object GetValue(string name) => this.GetValue(this.GetOrdinal(name));

	/// <summary>按列序号读取当前行的值。</summary>
	/// <param name="ordinal">从零开始的列序号。</param>
	/// <returns>返回指定列的值，空值返回 <see cref="DBNull.Value"/>。</returns>
	public override object GetValue(int ordinal)
	{
		var column = this.GetColumn(ordinal);

		if(_points != null)
			return _points.Current.GetTag(column.Name) ?? _points.Current.GetField(column.Name) ?? DBNull.Value;

		var array = _batch.Column(ordinal);
		return array.IsNull(_index) ? DBNull.Value : column.Read(array, _index);
	}

	public override bool IsDBNull(int ordinal) => _points == null ? _batch.Column(ordinal).IsNull(_index) : this.GetValue(ordinal) is DBNull;
	public override int GetValues(object[] values)
	{
		ArgumentNullException.ThrowIfNull(values);

		var count = Math.Min(this.FieldCount, values.Length);

		for(int i = 0; i < count; i++)
			values[i] = this.GetValue(i);

		return count;
	}

	public override bool GetBoolean(int ordinal) => Convert.ToBoolean(this.GetValue(ordinal), CultureInfo.InvariantCulture);
	public override byte GetByte(int ordinal) => Convert.ToByte(this.GetValue(ordinal), CultureInfo.InvariantCulture);
	public override short GetInt16(int ordinal) => Convert.ToInt16(this.GetValue(ordinal), CultureInfo.InvariantCulture);
	public override int GetInt32(int ordinal) => Convert.ToInt32(this.GetValue(ordinal), CultureInfo.InvariantCulture);
	public override long GetInt64(int ordinal) => Convert.ToInt64(this.GetValue(ordinal), CultureInfo.InvariantCulture);
	public override decimal GetDecimal(int ordinal) => Convert.ToDecimal(this.GetValue(ordinal), CultureInfo.InvariantCulture);
	public override float GetFloat(int ordinal) => Convert.ToSingle(this.GetValue(ordinal), CultureInfo.InvariantCulture);
	public override double GetDouble(int ordinal) => Convert.ToDouble(this.GetValue(ordinal), CultureInfo.InvariantCulture);
	public override char GetChar(int ordinal) => this.GetString(ordinal)[0];
	public override string GetString(int ordinal) => (string)this.GetValue(ordinal);
	public override Guid GetGuid(int ordinal) => Guid.Parse(this.GetString(ordinal));

	/// <summary>读取指定列的日期时间值。</summary>
	/// <param name="ordinal">从零开始的列序号。</param>
	/// <returns>返回指定列的日期时间值。</returns>
	/// <remarks>带时区偏移量的时间戳以协调世界时返回。</remarks>
	public override DateTime GetDateTime(int ordinal) => this.GetValue(ordinal) switch
	{
		DateTimeOffset timestamp => timestamp.UtcDateTime,
		string text => DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.NoCurrentDateDefault | DateTimeStyles.RoundtripKind),
		var value => Convert.ToDateTime(value, CultureInfo.InvariantCulture),
	};
	#endregion

	#region 其他方法
	public override string GetName(int ordinal) => this.GetColumn(ordinal).Name;
	public override string GetDataTypeName(int ordinal) => this.GetFieldType(ordinal).Name;
	public override Type GetFieldType(int ordinal) => this.GetColumn(ordinal).Type;

	/// <summary>按名称查找列序号。</summary>
	/// <param name="name">要查找的列名。</param>
	/// <returns>返回从零开始的列序号。未找到时返回 <c>-1</c>。</returns>
	public override int GetOrdinal(string name)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);

		for(int i = 0; i < this.FieldCount; i++)
		{
			if(_columns[i].Name == name)
				return i;
		}

		return -1;
	}
	#endregion

	#region 不支持的
	public override long GetBytes(int ordinal, long offset, byte[] buffer, int bufferOffset, int length) => throw new NotSupportedException();
	public override long GetChars(int ordinal, long offset, char[] buffer, int bufferOffset, int length) => throw new NotSupportedException();
	public override bool NextResult() => throw new NotSupportedException();
	public override IEnumerator GetEnumerator() => throw new NotSupportedException();
	#endregion

	#region 读取方法
	//预读首行以确定列信息，首次读取时直接返回该行。
	internal async ValueTask InitializeAsync(CancellationToken cancellation) => _buffered = await this.ReadAsync(cancellation).ConfigureAwait(false);

	public override bool Read() => throw new NotSupportedException();

	// 所有批次属于同一个结果集。
	public override Task<bool> NextResultAsync(CancellationToken cancellation)
	{
		ObjectDisposedException.ThrowIf(this.IsClosed, this);
		cancellation.ThrowIfCancellationRequested();
		return Task.FromResult(false);
	}

	/// <summary>异步读取下一行，自动跳过空批次。</summary>
	/// <param name="cancellation">用于取消读取操作的令牌。</param>
	/// <returns>成功读取一行则返回真，到达结果末尾则返回假。</returns>
	public override async Task<bool> ReadAsync(CancellationToken cancellation)
	{
		ObjectDisposedException.ThrowIf(this.IsClosed, this);
		cancellation.ThrowIfCancellationRequested();

		if(_buffered)
		{
			_buffered = false;
			return true;
		}

		if(_batch != null && ++_index < _batch.Length)
			return true;

		using var registration = cancellation.Register(_cancellation.Cancel);

		if(_points != null)
		{
			if(!await _points.MoveNextAsync().ConfigureAwait(false))
				return false;

			_columns ??= GetColumns(_points.Current);
			_hasRows = true;
			return true;
		}

		_batch?.Dispose();
		_batch = null;

		while(await _batches.MoveNextAsync().ConfigureAwait(false))
		{
			_batch = _batches.Current;
			_columns ??= GetColumns(_batch);

			if(_batch.Length > 0)
			{
				_index = 0;
				_hasRows = true;
				return true;
			}

			_batch.Dispose();
			_batch = null;
		}

		return false;
	}
	#endregion

	#region 处置方法
	protected override void Dispose(bool disposing)
	{
		if(disposing && _disposing is not { IsCompleted: true })
			throw new NotSupportedException();
	}

	public override ValueTask DisposeAsync() => new(_disposing ??= this.DisposeCoreAsync());
	private async Task DisposeCoreAsync()
	{
		try
		{
			_batch?.Dispose();

			if(_batches != null)
				await _batches.DisposeAsync().ConfigureAwait(false);
			if(_points != null)
				await _points.DisposeAsync().ConfigureAwait(false);
		}
		finally
		{
			_batch = null;
			_columns = null;
			_cancellation.Dispose();
			GC.SuppressFinalize(this);
		}
	}

	public override void Close() => this.Dispose(true);
	public override Task CloseAsync() => this.DisposeAsync().AsTask();
	#endregion

	#region 私有方法
	private Column GetColumn(int ordinal)
	{
		if(_columns == null)
			throw new InvalidOperationException();
		if(ordinal < 0 || ordinal >= _columns.Length)
			throw new ArgumentOutOfRangeException(nameof(ordinal));

		return _columns[ordinal];
	}

	private static Column[] GetColumns(PointDataValues point)
	{
		var tags = point.GetTagNames();
		var fields = point.GetFieldNames();
		var columns = new Column[tags.Length + fields.Length];

		for(int i = 0; i < tags.Length; i++)
			columns[i] = new(tags[i], typeof(string), null);

		for(int i = 0; i < fields.Length; i++)
			columns[tags.Length + i] = new(fields[i], point.GetFieldType(fields[i]), null);

		return columns;
	}

	//按查询的列定义建立映射，首行缺少的标签和字段仍然占据各自的序号。
	private static Column[] GetColumns(RecordBatch batch)
	{
		var columns = new Column[batch.ColumnCount];

		for(int i = 0; i < columns.Length; i++)
		{
			var name = batch.Schema[i].Name;
			columns[i] = batch.Column(i) switch
			{
				StringArray => new(name, typeof(string), static (array, index) => ((StringArray)array).GetString(index)),
				StringViewArray => new(name, typeof(string), static (array, index) => ((StringViewArray)array).GetString(index)),
				LargeStringArray => new(name, typeof(string), static (array, index) => ((LargeStringArray)array).GetString(index)),
				DictionaryArray => new(name, typeof(string), static (array, index) =>
				{
					var dictionary = (DictionaryArray)array;
					return ((StringArray)dictionary.Dictionary).GetString(((Int32Array)dictionary.Indices).GetValue(index).Value);
				}),
				BooleanArray => new(name, typeof(bool), static (array, index) => ((BooleanArray)array).GetValue(index)),
				DoubleArray => new(name, typeof(double), static (array, index) => ((DoubleArray)array).GetValue(index)),
				Int32Array => new(name, typeof(int), static (array, index) => ((Int32Array)array).GetValue(index)),
				Int64Array => new(name, typeof(long), static (array, index) => ((Int64Array)array).GetValue(index)),
				UInt64Array => new(name, typeof(ulong), static (array, index) => ((UInt64Array)array).GetValue(index)),
				TimestampArray => new(name, typeof(DateTimeOffset), static (array, index) => ((TimestampArray)array).GetTimestamp(index)),
				NullArray => new(name, typeof(DBNull), static (_, _) => DBNull.Value),
				_ => throw new NotSupportedException(batch.Schema[i].DataType.Name),
			};
		}

		return columns;
	}
	#endregion

	#region 嵌套结构
	private readonly record struct Column(string Name, Type Type, Func<IArrowArray, int, object> Read);
	#endregion
}
