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
using System.Data;
using System.Text;
using System.Threading;
using System.Data.Common;
using System.Threading.Tasks;

using DuckDB.NET.Data;

using Zongsoft.Data.Common;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.DuckDB;

/// <summary>提供基于 DuckDB 的数据批量导入功能。</summary>
/// <remarks>
/// <para>
/// 对于常规数据类型，本导入器使用 DuckDB.NET 的 <see cref="DuckDBAppender"/> 执行批量写入。
/// 由于标准 Appender 要求写入值与目标表的物理列在数量、顺序和类型上完全一致，而数据引擎允许只导入任意字段子集，
/// 因此先按照导入字段创建一个临时表并通过 Appender 批量写入，再以单条 <c>INSERT ... SELECT</c> 语句写入目标表。
/// 该方式既利用了 Appender 的批量写入能力，也保留了字段映射、目标表默认值以及忽略约束冲突等导入语义。
/// </para>
/// <para>对于 <see cref="DbType.Object"/> 表示的数据库自定义类型，运行时无法安全确定 Appender 所需的具体 DuckDB 类型，
/// 因此回退为参数化的逐行 <c>INSERT</c>，由 DuckDB.NET 的参数绑定机制完成自定义类型转换。</para>
/// <para>两种方式默认关联当前环境事务，通过导入选项可以禁用该关联；不在环境事务中或禁用关联时，
/// 使用独立连接及内部事务保证当前导入批次在失败时能够完整回滚。</para>
/// </remarks>
public class DuckDBImporter : DataImporterBase
{
	#region 重写方法
	/// <summary>批量写入 DuckDB，无法使用追加器时执行插入语句。</summary>
	/// <param name="context">当前导入上下文。</param>
	/// <param name="members">按导入顺序排列的成员集合。</param>
	/// <param name="cancellation">用于取消导入操作的令牌。</param>
	/// <returns>表示异步导入操作的任务。</returns>
	protected override async ValueTask OnImportAsync(DataImportContext context, MemberCollection members, CancellationToken cancellation = default)
	{
		var options = context.GetFeature<DataImportOptions>() ?? throw new InvalidOperationException();
		var acquire = context.GetFeature<Func<bool, CancellationToken, ValueTask<DataSession.ConnectionLease>>>() ?? throw new InvalidOperationException();
		await using var lease = await acquire(options.TransactionSuppressed, cancellation);

		if(!CanAppend(members))
		{
			await InsertAsync(context, members, lease, options.ConstraintIgnored, cancellation);
			return;
		}

		var connection = (DuckDBConnection)lease.Connection;
		await using var transaction = lease.Transaction == null ? await connection.BeginTransactionAsync(cancellation) : null;
		var current = lease.Transaction ?? transaction;

		try
		{
			var temporary = $"__zongsoft_import_{Guid.NewGuid():N}";
			var fields = GetFields(members);

			await using(var command = connection.CreateCommand())
			{
				command.Transaction = current;
				command.CommandText = $"CREATE TEMP TABLE \"{temporary}\" AS SELECT {fields} FROM \"{context.Entity.GetTableName()}\" WHERE false;";
				await command.ExecuteNonQueryAsync(cancellation);

				await AppendAsync(context, members, connection, temporary, cancellation).ConfigureAwait(false);

				command.CommandText = $"{(options.ConstraintIgnored ? "INSERT OR IGNORE" : "INSERT")} INTO \"{context.Entity.GetTableName()}\" ({fields}) SELECT {fields} FROM \"{temporary}\";";
				context.Count += await command.ExecuteNonQueryAsync(cancellation);

				// 分开执行以保留 INSERT 的影响行数，避免同一事务的后续批次累积临时表。
				command.CommandText = $"DROP TABLE \"{temporary}\";";
				await command.ExecuteNonQueryAsync(CancellationToken.None);
			}

			if(transaction != null)
				await transaction.CommitAsync(cancellation);
		}
		catch
		{
			if(transaction != null)
				await transaction.RollbackAsync(CancellationToken.None);

			throw;
		}
	}
	#endregion

	#region 私有方法
	private static async ValueTask DisposeAsync(IAsyncDisposable resource, Exception error)
	{
		try
		{
			await resource.DisposeAsync().ConfigureAwait(false);
		}
		catch(Exception cleanup) when(!ReferenceEquals(error, cleanup))
		{
			throw new AggregateException(error, cleanup);
		}
	}

	private static bool CanAppend(MemberCollection members)
	{
		foreach(var member in members)
		{
			if(!member.IsSimplex(out var property) || property.Type.DbType == DbType.Object)
				return false;
		}

		return true;
	}

	private static string GetFields(MemberCollection members)
	{
		var fields = new StringBuilder();

		foreach(var member in members)
		{
			if(fields.Length > 0)
				fields.Append(',');

			fields.Append($"\"{member.Property.GetFieldName()}\"");
		}

		return fields.ToString();
	}

	private static async ValueTask AppendAsync(DataImportContext context, MemberCollection members, DuckDBConnection connection, string temporary, CancellationToken cancellation)
	{
		var appender = connection.CreateAppender(temporary);

		try
		{
			await WriteAsync(context, members, appender, cancellation).ConfigureAwait(false);
		}
		catch(Exception error)
		{
			// 事务已失效时，关闭追加器刷新缓冲区也可能失败。
			try { appender.Dispose(); }
			catch(Exception cleanup) when(!ReferenceEquals(error, cleanup))
			{
				throw new AggregateException(error, cleanup);
			}

			throw;
		}

		appender.Dispose();
	}

	private static async ValueTask WriteAsync(DataImportContext context, MemberCollection members, DuckDBAppender appender, CancellationToken cancellation)
	{
		var input = GetRecordsAsync(context).GetAsyncEnumerator(cancellation);

		try
		{
			while(await input.MoveNextAsync().ConfigureAwait(false))
			{
				cancellation.ThrowIfCancellationRequested();

				var target = input.Current;
				var row = appender.CreateRow();

				for(int i = 0; i < members.Count; i++)
				{
					var prepared = await members[i].GetValueAsync(target, cancellation).ConfigureAwait(false);
					target = prepared.Target;
					Append(row, prepared.Value, members[i]);
				}

				row.EndRow();
			}
		}
		catch(Exception error)
		{
			await DisposeAsync(input, error).ConfigureAwait(false);
			throw;
		}

		await input.DisposeAsync().ConfigureAwait(false);
	}

	private static void Append(IDuckDBAppenderRow row, object value, Member member)
	{
		if(value is null or DBNull)
		{
			row.AppendNullValue();
			return;
		}

		member.IsSimplex(out var property);

		switch(property.Type.DbType)
		{
			case DbType.AnsiString:
			case DbType.AnsiStringFixedLength:
			case DbType.String:
			case DbType.StringFixedLength:
			case DbType.Xml:
				row.AppendValue(value.ToString());
				break;
			case DbType.Binary:
				row.AppendValue(Zongsoft.Common.Convert.ConvertValue<byte[]>(value));
				break;
			case DbType.Boolean:
				row.AppendValue(Zongsoft.Common.Convert.ConvertValue<bool>(value));
				break;
			case DbType.Byte:
				row.AppendValue(Zongsoft.Common.Convert.ConvertValue<byte>(value));
				break;
			case DbType.SByte:
				row.AppendValue(Zongsoft.Common.Convert.ConvertValue<sbyte>(value));
				break;
			case DbType.Date:
				((DuckDBAppenderRow)row).AppendValue((DateOnly?)DbType.Date.ConvertValue(value));
				break;
			case DbType.DateTime:
			case DbType.DateTime2:
				row.AppendValue(Zongsoft.Common.Convert.ConvertValue<DateTime>(value));
				break;
			case DbType.DateTimeOffset:
				row.AppendValue(Zongsoft.Common.Convert.ConvertValue<DateTimeOffset>(value));
				break;
			case DbType.Guid:
				row.AppendValue(Zongsoft.Common.Convert.ConvertValue<Guid>(value));
				break;
			case DbType.Int16:
				row.AppendValue(Zongsoft.Common.Convert.ConvertValue<short>(value));
				break;
			case DbType.Int32:
				row.AppendValue(Zongsoft.Common.Convert.ConvertValue<int>(value));
				break;
			case DbType.Int64:
				row.AppendValue(Zongsoft.Common.Convert.ConvertValue<long>(value));
				break;
			case DbType.Time:
				((DuckDBAppenderRow)row).AppendValue((TimeOnly?)DbType.Time.ConvertValue(value));
				break;
			case DbType.UInt16:
				row.AppendValue(Zongsoft.Common.Convert.ConvertValue<ushort>(value));
				break;
			case DbType.UInt32:
				row.AppendValue(Zongsoft.Common.Convert.ConvertValue<uint>(value));
				break;
			case DbType.UInt64:
				row.AppendValue(Zongsoft.Common.Convert.ConvertValue<ulong>(value));
				break;
			case DbType.Currency:
			case DbType.Decimal:
			case DbType.VarNumeric:
				row.AppendValue(Zongsoft.Common.Convert.ConvertValue<decimal>(value));
				break;
			case DbType.Double:
				row.AppendValue(Zongsoft.Common.Convert.ConvertValue<double>(value));
				break;
			case DbType.Single:
				row.AppendValue(Zongsoft.Common.Convert.ConvertValue<float>(value));
				break;
			default:
				throw new DataException(string.Format(Properties.Resources.ExpressionVisitor_DataTypeUnsupported_Message, property.Type));
		}
	}

	private static async ValueTask InsertAsync(DataImportContext context, MemberCollection members, DataSession.ConnectionLease lease, bool ignored, CancellationToken cancellation)
	{
		await using var command = GetInsertCommand(context, members, lease.Connection, ignored);

		await using var transaction = lease.Transaction == null ? await lease.Connection.BeginTransactionAsync(cancellation) : null;
		command.Transaction = lease.Transaction ?? transaction;

		try
		{
			await WriteAsync(context, members, command, cancellation).ConfigureAwait(false);

			if(transaction != null)
				await transaction.CommitAsync(cancellation);
		}
		catch
		{
			if(transaction != null)
				await transaction.RollbackAsync(CancellationToken.None);

			throw;
		}
	}

	private static async ValueTask WriteAsync(DataImportContext context, MemberCollection members, DbCommand command, CancellationToken cancellation)
	{
		var input = GetRecordsAsync(context).GetAsyncEnumerator(cancellation);

		try
		{
			while(await input.MoveNextAsync().ConfigureAwait(false))
			{
				var target = input.Current;

				for(int i = 0; i < members.Count; i++)
				{
					var prepared = await members[i].GetValueAsync(target, cancellation).ConfigureAwait(false);
					target = prepared.Target;
					command.Parameters[i].Value = prepared.Value ?? DBNull.Value;
				}

				context.Count += await command.ExecuteNonQueryAsync(cancellation);
			}
		}
		catch(Exception error)
		{
			await DisposeAsync(input, error).ConfigureAwait(false);
			throw;
		}

		await input.DisposeAsync().ConfigureAwait(false);
	}

	private static DbCommand GetInsertCommand(DataImportContext context, MemberCollection members, DbConnection connection, bool ignored)
	{
		var command = connection.CreateCommand();

		var fields = new StringBuilder();
		var values = new StringBuilder();

		foreach(var member in members)
		{
			if(!member.IsSimplex(out var property))
				continue;

			if(fields.Length > 0)
				fields.Append(',');

			fields.Append($"\"{member.Property.GetFieldName()}\"");

			if(values.Length > 0)
				values.Append(',');

			values.Append('?');

			var parameter = command.CreateParameter();
			parameter.DbType = property.Type;
			command.Parameters.Add(parameter);
		}

		command.CommandText = $"{(ignored ? "INSERT OR IGNORE" : "INSERT")} INTO \"{context.Entity.GetTableName()}\" ({fields}) VALUES ({values});";

		return command;
	}
	#endregion
}
