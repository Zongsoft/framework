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
using System.IO;
using System.Data;
using System.Data.Common;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;

using DuckDB.NET.Data;

using Zongsoft.Data.Common;
using Zongsoft.Data.Features;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.DuckDB;

public partial class DuckDBDriver : DataDriverBase
{
	#region 公共常量
	/// <summary>驱动程序的标识：DuckDB。</summary>
	public const string NAME = "DuckDB";
	#endregion

	#region 单例字段
	public static readonly DuckDBDriver Instance = new();
	#endregion

	#region 私有构造
	private DuckDBDriver()
	{
		this.Features.Set<IProberFeature>(new DuckDBProberFeature());
		this.Features.Set<IReturningFeature>(new ReturningFeature(older: false));
		this.Features.Set<Zongsoft.Common.IValidator<DbTransaction>>(new TransactionValidator());
	}
	#endregion

	#region 公共属性
	public override string Name => NAME;
	public override IStatementBuilder Builder => DuckDBStatementBuilder.Default;
	#endregion

	#region 公共方法
	public override ValueTask<Exception> OnErrorAsync(IDataAccessContext context, Exception exception, CancellationToken cancellation = default)
	{
		if(exception is DuckDBException error)
		{
			switch(error.ErrorCode)
			{
				case -1:
					break;
			}
		}

		return new ValueTask<Exception>(exception);
	}

	public override DbCommand CreateCommand() => new DuckDBCommandAdapter();
	public override DbCommand CreateCommand(string text, CommandType commandType = CommandType.Text) => new DuckDBCommandAdapter(text)
	{
		CommandType = commandType,
	};

	public override DbCommand CreateCommand(IDataAccessContextBase context, IStatementBase statement)
	{
		var write = statement is ExecutionStatement { Command.Mutability: not Metadata.DataCommandMutability.None };
		var command = (DuckDBCommandAdapter)base.CreateCommand(context, statement);
		command.DrainScalarResults = write;
		return command;
	}

	public override DbConnection CreateConnection(string connectionString = null) =>
		new DuckDBConnectionAdapter(Configuration.DuckDBConnectionSettingsDriver.Instance.GetSettings(connectionString).GetOptions().ConnectionString);
	public override DbConnectionStringBuilder CreateConnectionBuilder(string connectionString = null) =>
		Configuration.DuckDBConnectionSettingsDriver.Instance.GetSettings(connectionString).GetOptions();
	#endregion

	#region 保护方法
	protected override IDataImporter CreateImporter() => new DuckDBImporter();
	protected override ExpressionVisitorBase CreateVisitor() => new DuckDBExpressionVisitor();
	#endregion

	#region 嵌套子类
	// DuckDB 对已失效的事务执行 COMMIT 可能静默回滚。普通语句能在提交前暴露事务错误。
	private sealed class TransactionValidator : Zongsoft.Common.IValidator<DbTransaction>
	{
		public bool Validate(DbTransaction transaction, object argument, Action<string> failure = null)
		{
			using var command = CreateCommand(transaction);
			command.ExecuteNonQuery();
			return true;
		}

		public async Task<bool> ValidateAsync(DbTransaction transaction, object argument, Action<string> failure = null, CancellationToken cancellation = default)
		{
			await using var command = CreateCommand(transaction);
			await command.ExecuteNonQueryAsync(cancellation).ConfigureAwait(false);
			return true;
		}

		private static DbCommand CreateCommand(DbTransaction transaction)
		{
			var command = transaction.Connection.CreateCommand();
			command.Transaction = transaction;
			command.CommandText = "SELECT 1";
			return command;
		}
	}

	private sealed class DuckDBCommandAdapter : DuckDBCommand
	{
		public DuckDBCommandAdapter() { }
		public DuckDBCommandAdapter(string text) : base(text) { }

		public bool DrainScalarResults { get; set; }

		protected override DbParameter CreateDbParameter() => new Parameter();

		public override object ExecuteScalar()
		{
			using var reader = base.ExecuteDbDataReader(CommandBehavior.SingleResult | CommandBehavior.SingleRow);
			return reader.Read() && reader.FieldCount > 0 ? reader.GetValue(0) : null;
		}

		public override async Task<object> ExecuteScalarAsync(CancellationToken cancellation)
		{
			if(!this.DrainScalarResults)
			{
				await using var single = await this.ExecuteReaderAsync(CommandBehavior.SingleResult | CommandBehavior.SingleRow, cancellation).ConfigureAwait(false);
				return await single.ReadAsync(cancellation).ConfigureAwait(false) && single.FieldCount > 0 ? single.GetValue(0) : null;
			}

			// DuckDB 在切换结果集时执行后续语句。可写命令必须在原租约内执行完整脚本后才能返回首个标量。
			cancellation.ThrowIfCancellationRequested();
			var reader = await this.ExecuteReaderAsync(CommandBehavior.Default, cancellation).ConfigureAwait(false);
			object value = null;

			try
			{
				var first = true;
				do
				{
					cancellation.ThrowIfCancellationRequested();
					while(await reader.ReadAsync(cancellation).ConfigureAwait(false))
					{
						if(first && reader.FieldCount > 0)
							value = reader.GetValue(0);

						first = false;
						cancellation.ThrowIfCancellationRequested();
					}

					first = false;
					cancellation.ThrowIfCancellationRequested();
				}
				while(await reader.NextResultAsync(cancellation).ConfigureAwait(false));

				cancellation.ThrowIfCancellationRequested();
			}
			catch(Exception cause)
			{
				try
				{
					await reader.DisposeAsync().ConfigureAwait(false);
				}
				catch(Exception cleanup)
				{
					throw new AggregateException(cause, cleanup);
				}

				throw;
			}

			await reader.DisposeAsync().ConfigureAwait(false);
			return value;
		}

		protected override async Task<DbDataReader> ExecuteDbDataReaderAsync(CommandBehavior behavior, CancellationToken cancellation)
		{
			var reader = await base.ExecuteDbDataReaderAsync(behavior, cancellation).ConfigureAwait(false);
			return reader is DataReader ? reader : new DataReader(reader);
		}

		protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) => new DataReader(base.ExecuteDbDataReader(behavior));

		private sealed class Parameter : DuckDBParameter
		{
			public override string ParameterName
			{
				get => base.ParameterName;
				set => base.ParameterName = string.IsNullOrEmpty(value) || value[0] is not ('@' or '$') ? value : value[1..];
			}
		}

		private sealed class DataReader(DbDataReader reader) : DbDataReader
		{
			private readonly DbDataReader _reader = reader ?? throw new ArgumentNullException(nameof(reader));
			private int _count;

			public override object this[int ordinal] => _reader[ordinal];
			public override object this[string name] => _reader[name];
			public override int Depth => _reader.Depth;
			public override int FieldCount => _reader.FieldCount;
			public override bool HasRows => _reader.HasRows;
			public override bool IsClosed => _reader.IsClosed;
			public override int RecordsAffected => _reader.RecordsAffected < 0 ? _count : _reader.RecordsAffected;
			public override int VisibleFieldCount => _reader.VisibleFieldCount;

			public override bool GetBoolean(int ordinal) => _reader.GetBoolean(ordinal);
			public override byte GetByte(int ordinal) => _reader.GetByte(ordinal);
			public override long GetBytes(int ordinal, long offset, byte[] buffer, int bufferOffset, int length) => _reader.GetBytes(ordinal, offset, buffer, bufferOffset, length);
			public override char GetChar(int ordinal) => _reader.GetChar(ordinal);
			public override long GetChars(int ordinal, long offset, char[] buffer, int bufferOffset, int length) => _reader.GetChars(ordinal, offset, buffer, bufferOffset, length);
			public override DateTime GetDateTime(int ordinal) => _reader.GetDateTime(ordinal);
			public override decimal GetDecimal(int ordinal) => _reader.GetDecimal(ordinal);
			public override double GetDouble(int ordinal) => _reader.GetDouble(ordinal);
			public override float GetFloat(int ordinal) => _reader.GetFloat(ordinal);
			public override Guid GetGuid(int ordinal) => _reader.GetGuid(ordinal);
			public override short GetInt16(int ordinal) => _reader.GetInt16(ordinal);
			public override int GetInt32(int ordinal) => _reader.GetInt32(ordinal);
			public override long GetInt64(int ordinal) => _reader.GetInt64(ordinal);
			public override string GetString(int ordinal) => _reader.GetString(ordinal);
			public override Stream GetStream(int ordinal) => _reader.GetStream(ordinal);
			public override object GetValue(int ordinal) => _reader.GetValue(ordinal);
			public override int GetValues(object[] values) => _reader.GetValues(values);
			public override string GetName(int ordinal) => _reader.GetName(ordinal);
			public override int GetOrdinal(string name) => _reader.GetOrdinal(name);
			public override string GetDataTypeName(int ordinal) => _reader.GetDataTypeName(ordinal);
			public override Type GetFieldType(int ordinal) => _reader.GetFieldType(ordinal);
			public override T GetFieldValue<T>(int ordinal) => _reader.GetFieldValue<T>(ordinal);
			public override Task<T> GetFieldValueAsync<T>(int ordinal, CancellationToken cancellation) => _reader.GetFieldValueAsync<T>(ordinal, cancellation);
			public override TextReader GetTextReader(int ordinal) => _reader.GetTextReader(ordinal);
			public override IEnumerator GetEnumerator() => new DbEnumerator(this, false);
			public override DataTable GetSchemaTable() => _reader.GetSchemaTable();
			public override bool IsDBNull(int ordinal) => _reader.IsDBNull(ordinal);
			public override Task<bool> IsDBNullAsync(int ordinal, CancellationToken cancellation) => _reader.IsDBNullAsync(ordinal, cancellation);

			public override bool NextResult() => _reader.NextResult();
			public override Task<bool> NextResultAsync(CancellationToken cancellation) => _reader.NextResultAsync(cancellation);

			public override bool Read()
			{
				if(!_reader.Read())
					return false;

				_count++;
				return true;
			}

			public override async Task<bool> ReadAsync(CancellationToken cancellation)
			{
				if(!await _reader.ReadAsync(cancellation).ConfigureAwait(false))
					return false;

				_count++;
				return true;
			}

			public override void Close() => _reader.Close();
			public override Task CloseAsync() => _reader.CloseAsync();
			public override ValueTask DisposeAsync() => _reader.DisposeAsync();
			protected override void Dispose(bool disposing)
			{
				if(disposing)
					_reader.Dispose();

				base.Dispose(disposing);
			}
		}
	}

	private sealed class DuckDBConnectionAdapter(string connectionString) : DuckDBConnection(connectionString)
	{
		//DuckDB仅支持单一事务隔离模式，其驱动不接受显式指定的ADO.NET隔离级别
		protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => base.BeginTransaction();
	}
	#endregion
}
