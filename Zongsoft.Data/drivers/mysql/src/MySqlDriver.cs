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
using System.Linq;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

using MySqlConnector;

using Zongsoft.Data.Common;
using Zongsoft.Data.Common.Expressions;
using Zongsoft.Data.Features;
using Zongsoft.Data.Exploring;

namespace Zongsoft.Data.MySql;

public class MySqlDriver : DataDriverBase
{
	#region 公共常量
	/// <summary>驱动程序的标识：MySql。</summary>
	public const string NAME = "MySql";
	#endregion

	#region 单例字段
	public static readonly MySqlDriver Instance = new();
	#endregion

	#region 私有构造
	private MySqlDriver()
	{
		this.Features.Set<Func<DbColumn, Field>>(GetField);
		this.Features.Set<IMultitableFeature>(new MultitableFeature(true, true));
		this.Features.Set<IReturningFeature>(new Features.MySqlReturningFeature());
		this.Features.Set<Func<DbTransaction, string, ValueTask>>(RenewSavepointAsync);

		// InnoDB 死锁和锁表空间耗尽会结束整笔事务。默认的锁等待超时只撤销当前语句。
		this.Features.Set<Func<DbTransaction, DbException, bool>>(static (transaction, error) =>
			transaction is MySqlTransaction && error is MySqlException { ErrorCode: MySqlErrorCode.LockDeadlock or MySqlErrorCode.LockTableFull });
	}
	#endregion

	#region 公共属性
	public override string Name => NAME;
	public override IStatementBuilder Builder => MySqlStatementBuilder.Default;
	#endregion

	#region 公共方法
	public override async ValueTask<Exception> OnErrorAsync(IDataAccessContext context, Exception exception, CancellationToken cancellation = default)
	{
		if(exception is MySqlException error)
		{
			switch(error.Number)
			{
				case 1406:
					/*
					 * 参考文档：https://dev.mysql.com/doc/mysql-errors/8.0/en/server-error-reference.html#error_er_data_too_long
					 */
					var start = error.Message.IndexOf('\'');
					var end = start < 0 ? -1 : error.Message.IndexOf('\'', start + 1);
					return new DataArgumentException(end > start ? error.Message[(start + 1)..end] : null, error);
				case 1062:
				case 1586:
					/*
					 * 参考文档：唯一约束冲突
					 * https://dev.mysql.com/doc/mysql-errors/8.0/en/server-error-reference.html#error_er_dup_entry
					 * https://dev.mysql.com/doc/mysql-errors/8.0/en/server-error-reference.html#error_er_dup_entry_with_key_name
					 */
					GetConstraint(error.Message, out var table, out var key, out var value);
					var (kind, fields) = await GetIndexerAsync(context, table, key, cancellation).ConfigureAwait(false);
					if(string.Equals(key, "PRIMARY", StringComparison.OrdinalIgnoreCase))
						kind = DataConstraintKind.PrimaryKey;

					return new DataConstraintException(NAME, error.Number, kind, key, value, table, fields, error);
				case 1216:
				case 1217:
				case 1451:
				case 1452:
					/*
					 * 参考文档：外键引用约束
					 * https://dev.mysql.com/doc/mysql-errors/8.0/en/server-error-reference.html#error_er_no_referenced_row
					 * https://dev.mysql.com/doc/mysql-errors/8.0/en/server-error-reference.html#error_er_row_is_referenced
					 * https://dev.mysql.com/doc/mysql-errors/8.0/en/server-error-reference.html#error_er_row_is_referenced_2
					 * https://dev.mysql.com/doc/mysql-errors/8.0/en/server-error-reference.html#error_er_no_referenced_row_2
					 */
					return new DataConflictException(NAME, error.Number, null, null, error);
			}
		}

		return exception;
	}

	public override DbCommand CreateCommand() => new MySqlCommand();
	public override DbCommand CreateCommand(string text, CommandType commandType = CommandType.Text) => new MySqlCommand(text)
	{
		CommandType = commandType,
	};

	public override DbConnection CreateConnection(string connectionString = null) =>
		new MySqlConnection(Configuration.MySqlConnectionSettingsDriver.Instance.GetSettings(connectionString).GetOptions().ConnectionString);
	public override DbConnectionStringBuilder CreateConnectionBuilder(string connectionString = null) =>
		Configuration.MySqlConnectionSettingsDriver.Instance.GetSettings(connectionString).GetOptions();
	#endregion

	#region 内部方法
	// 只观察租约所属连接的提供程序调用。绑定、输入和回填回调可能在其它连接上失败。
	internal static async Task<T> ExecuteAsync<T>(IDataAccessContext context, DataSession.ConnectionLease lease,
		Func<CancellationToken, Task<T>> execute, CancellationToken cancellation)
	{
		try
		{
			return await execute(cancellation).ConfigureAwait(false);
		}
		catch(DbException exception)
		{
			context.GetFeature<Action<DataSession.ConnectionLease, DbException>>()?.Invoke(lease, exception);
			throw;
		}
	}
	#endregion

	#region 保护方法
	protected override IDataImporter CreateImporter() => new MySqlImporter();
	protected override ExpressionVisitorBase CreateVisitor() => new MySqlExpressionVisitor();
	#endregion

	#region 私有方法
	private static Field GetField(DbColumn column) => column.DataTypeName?.ToUpperInvariant() switch
	{
		"DATE" => column.ToField(DataType.Date),
		"TIME" => column.ToField(DataType.Time),
		"DATETIME" or "TIMESTAMP" => column.ToField(DataType.DateTime),
		"JSON" => column.ToField(DataType.Json),
		_ => null,
	};

	// RELEASE 必须先成功才允许重建同名保存点。单独执行 SAVEPOINT 会在原事务已丢失时掩盖故障。
	private static async ValueTask RenewSavepointAsync(DbTransaction transaction, string name)
	{
		await using var command = transaction.Connection.CreateCommand();
		command.Transaction = transaction;
		var identifier = "`" + name.Replace("`", "``") + "`";
		command.CommandText = $"RELEASE SAVEPOINT {identifier}; SAVEPOINT {identifier}";
		await command.ExecuteNonQueryAsync(CancellationToken.None).ConfigureAwait(false);
	}

	private static void GetConstraint(string message, out string table, out string name, out string value)
	{
		table = null;
		name = null;
		value = null;

		//错误码确定约束类型，只有格式明确时才补充键名和冲突值。
		const string SEPARATOR = "' for key '";
		var separator = message?.LastIndexOf(SEPARATOR, StringComparison.Ordinal) ?? -1;
		if(separator <= 0 || !message.EndsWith('\'') || separator + SEPARATOR.Length >= message.Length - 1)
			return;

		var key = message[(separator + SEPARATOR.Length)..^1];
		var index = key.IndexOf('.');

		if(index > 0)
		{
			table = key[..index];
			name = key[(index + 1)..];
		}
		else
			name = key;

		var start = message.IndexOf('\'');
		if(start >= 0 && start < separator)
			value = message[(start + 1)..separator];
	}

	private static async ValueTask<(DataConstraintKind, string[])> GetIndexerAsync(IDataAccessContext context, string tableName, string indexName, CancellationToken cancellation)
	{
		if(context == null || context.Source == null)
			return default;

		if(string.IsNullOrEmpty(tableName) || string.IsNullOrEmpty(indexName))
			return default;

		try
		{
			var table = await context.Source.GetSchemaAsync("Indexes", cancellation).ConfigureAwait(false);
			if(table == null)
				return default;

			var comparison = table.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
			var index = table.Rows.Cast<DataRow>().FirstOrDefault(row =>
				string.Equals(row.Field<string>("TABLE_NAME"), tableName, comparison) &&
				string.Equals(row.Field<string>("INDEX_NAME"), indexName, comparison));

			if(index == null)
				return default;

			var kind = index.Field<bool>("PRIMARY") ? DataConstraintKind.PrimaryKey : DataConstraintKind.Unique;
			table = await context.Source.GetSchemaAsync("IndexColumns", cancellation).ConfigureAwait(false);
			if(table == null)
				return (kind, null);

			comparison = table.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
			var fields = table.Rows.Cast<DataRow>()
				.Where(row => string.Equals(row.Field<string>("TABLE_NAME"), tableName, comparison) &&
					string.Equals(row.Field<string>("INDEX_NAME"), indexName, comparison))
				.OrderBy(row => Convert.ToInt32(row["ORDINAL_POSITION"]))
				.Select(row => row.Field<string>("COLUMN_NAME"))
				.ToArray();

			return (kind, fields);
		}
		catch(OperationCanceledException) when(cancellation.IsCancellationRequested)
		{
			throw;
		}
		catch
		{
			return default;
		}
	}
	#endregion
}
