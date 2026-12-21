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
using System.Text;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

using Zongsoft.Data.Common;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.SQLite;

public class SQLiteImporter : DataImporterBase
{
	#region 公共方法
	protected override async ValueTask OnImportAsync(DataImportContext context, MemberCollection members, CancellationToken cancellation = default)
	{
		var options = context.GetFeature<DataImportOptions>() ?? throw new InvalidOperationException();
		var acquire = context.GetFeature<Func<bool, CancellationToken, ValueTask<DataSession.ConnectionLease>>>() ?? throw new InvalidOperationException();
		await using var lease = await acquire(options.TransactionSuppressed, cancellation);
		await using var command = GetCommand(context, members, lease.Connection, options.ConstraintIgnored);

		await using var transaction = lease.Transaction == null ? await lease.Connection.BeginTransactionAsync(cancellation) : null;
		command.Transaction = lease.Transaction ?? transaction;

		try
		{
			await WriteAsync(context, members, command, cancellation).ConfigureAwait(false);

			if(transaction != null)
				await transaction.CommitAsync(cancellation);
		}
		catch(Exception cause)
		{
			if(transaction != null)
			{
				try { await transaction.RollbackAsync(CancellationToken.None); }
				catch(Exception rollback) when(!ReferenceEquals(cause, rollback))
				{
					throw new AggregateException(SQLiteDriver.MapError(cause), rollback);
				}
			}

			throw;
		}
	}
	#endregion

	#region 私有方法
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
		catch(Exception cause)
		{
			try { await input.DisposeAsync().ConfigureAwait(false); }
			catch(Exception cleanup) when(!ReferenceEquals(cause, cleanup))
			{
				// 上层只转换单个提供程序异常，合并前先保留约束错误的结构化原因。
				throw new AggregateException(SQLiteDriver.MapError(cause), cleanup);
			}

			throw;
		}

		await input.DisposeAsync().ConfigureAwait(false);
	}

	private static DbCommand GetCommand(DataImportContext context, MemberCollection members, DbConnection connection, bool ignored)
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

			values.Append($"@{member.Name}");

			var parameter = command.CreateParameter();
			parameter.ParameterName = $"@{member.Name}";
			parameter.DbType = property.Type;
			command.Parameters.Add(parameter);
		}

		command.CommandType = System.Data.CommandType.Text;
		var keyword = ignored ? "INSERT OR IGNORE" : "INSERT";
		command.CommandText = $"{keyword} INTO \"{context.Entity.GetTableName()}\" ({fields}) VALUES ({values});";

		return command;
	}
	#endregion
}
