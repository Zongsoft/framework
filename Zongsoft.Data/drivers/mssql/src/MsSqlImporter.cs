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
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

using Microsoft.Data.SqlClient;

using Zongsoft.Data.Common;
using Zongsoft.Data.Features;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.MsSql;

public class MsSqlImporter : DataImporterBase
{
	#region 常量定义
	private const int BATCH_SIZE = 1024;
	#endregion

	#region 重写方法
	/// <summary>将记录分批写入 SQL Server。</summary>
	/// <param name="context">当前导入上下文。</param>
	/// <param name="members">按导入顺序排列的成员集合。</param>
	/// <param name="cancellation">用于取消导入操作的令牌。</param>
	/// <returns>表示异步导入操作的任务。</returns>
	protected override async ValueTask OnImportAsync(DataImportContext context, MemberCollection members, CancellationToken cancellation = default)
	{
		var options = context.GetFeature<DataImportOptions>() ?? throw new InvalidOperationException();
		var acquire = context.GetFeature<Func<bool, CancellationToken, ValueTask<DataSession.ConnectionLease>>>() ?? throw new InvalidOperationException();

		// 独立导入的输入回调可以终结环境事务，必须在读取输入前借出连接。
		await using var independent = context.Session.InTransaction && (options.TransactionSuppressed || context.Source.Features.Get<ITransactionFeature>()?.Suppressed == true) ?
			await acquire(options.TransactionSuppressed, cancellation).ConfigureAwait(false) : null;
		var batches = GetBatchesAsync(context, members, cancellation).GetAsyncEnumerator(cancellation);
		Exception failure = null;

		try
		{
			if(!await batches.MoveNextAsync().ConfigureAwait(false))
				return;

			await using var shared = independent == null ?
				await acquire(options.TransactionSuppressed, cancellation).ConfigureAwait(false) : null;
			var lease = independent ?? shared;
			using var bulker = GetBulker(batches.Current, (SqlConnection)lease.Connection, (SqlTransaction)lease.Transaction);
			var count = 0;

			do
			{
				await bulker.WriteToServerAsync(batches.Current, cancellation);
				count += batches.Current.Rows.Count;
			} while(await batches.MoveNextAsync().ConfigureAwait(false));

			context.Count = count;
		}
		catch(Exception error)
		{
			failure = error;
			throw;
		}
		finally { await DisposeAsync(batches, failure).ConfigureAwait(false); }
	}
	#endregion

	#region 私有方法
	private static async ValueTask DisposeAsync(IAsyncDisposable resource, Exception failure)
	{
		try
		{
			await resource.DisposeAsync().ConfigureAwait(false);
		}
		catch(Exception cleanup) when(failure != null && !ReferenceEquals(failure, cleanup))
		{
			throw new AggregateException(failure, cleanup);
		}
	}

	private static SqlBulkCopy GetBulker(DataTable table, SqlConnection connection, SqlTransaction transaction)
	{
		var bulker = new SqlBulkCopy(connection, SqlBulkCopyOptions.Default, transaction)
		{
			DestinationTableName = table.TableName,
		};

		foreach(DataColumn column in table.Columns)
			bulker.ColumnMappings.Add(column.ColumnName, column.ColumnName);

		return bulker;
	}

	private static async IAsyncEnumerable<DataTable> GetBatchesAsync(DataImportContext context, MemberCollection members, [EnumeratorCancellation] CancellationToken cancellation)
	{
		using var table = new DataTable(context.Entity.GetTableName());
		var columns = members.Where(member => member.IsSimplex(out _)).ToArray();

		foreach(var member in columns)
		{
			var type = GetDbType(((IDataEntitySimplexProperty)member.Property).Type);
			table.Columns.Add(member.Property.GetFieldName(out _), type == DbType.Time ? typeof(TimeSpan) : type.AsType());
		}

		var input = GetRecordsAsync(context).GetAsyncEnumerator(cancellation);
		Exception failure = null;

		try
		{
			while(true)
			{
				try { await FillAsync(input, table, columns, cancellation).ConfigureAwait(false); }
				catch(Exception error)
				{
					failure = error;
					throw;
				}

				if(table.Rows.Count < BATCH_SIZE)
					break;

				yield return table;
				table.Clear();
			}
		}
		finally { await DisposeAsync(input, failure).ConfigureAwait(false); }

		if(table.Rows.Count > 0)
			yield return table;
	}

	private static async ValueTask FillAsync(IAsyncEnumerator<object> input, DataTable table, Member[] columns, CancellationToken cancellation)
	{
		while(table.Rows.Count < BATCH_SIZE && await input.MoveNextAsync().ConfigureAwait(false))
		{
			cancellation.ThrowIfCancellationRequested();

			var target = input.Current;
			if(target == null)
				continue;

			var row = table.NewRow();

			for(int i = 0; i < columns.Length; i++)
			{
				var prepared = await columns[i].GetValueAsync(target, cancellation).ConfigureAwait(false);
				target = prepared.Target;
				var value = prepared.Value;

				row[i] = value switch
				{
					null or DBNull => DBNull.Value,
					_ when columns[i].Property is IDataEntitySimplexProperty { Type.DbType: DbType.Date } =>
						((DateOnly)DbType.Date.ConvertValue(value)).ToDateTime(TimeOnly.MinValue),
					_ when table.Columns[i].DataType == typeof(TimeSpan) => ((TimeOnly)DbType.Time.ConvertValue(value)).ToTimeSpan(),
					_ => Zongsoft.Common.Convert.ConvertValue(value, table.Columns[i].DataType),
				};
			}

			table.Rows.Add(row);
		}
	}

	private static DbType GetDbType(DataType type)
	{
		if(type.DbType == DbType.Object && type.Name.Equals("text", StringComparison.OrdinalIgnoreCase))
			return DbType.String;

		return type.DbType switch
		{
			DbType.SByte => DbType.Byte,
			DbType.UInt16 => DbType.Int16,
			DbType.UInt32 => DbType.Int32,
			DbType.UInt64 => DbType.Int64,
			_ => type,
		};
	}
	#endregion
}
