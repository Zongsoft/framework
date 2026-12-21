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
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using ClickHouse.Driver;
using ClickHouse.Driver.ADO;
using ClickHouse.Driver.Compression;

using Zongsoft.Reflection;
using Zongsoft.Data.Common;
using Zongsoft.Data.Features;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.ClickHouse;

public class ClickHouseImporter : DataImporterBase
{
	#region 重写方法
	/// <summary>以二进制格式批量写入 ClickHouse。</summary>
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
		var records = await GetRecordsAsync(context, members, cancellation).ConfigureAwait(false);

		if(records == null)
			return;

		await using var lease = independent == null ? await acquire(options.TransactionSuppressed, cancellation).ConfigureAwait(false) : null;
		var connection = (ClickHouseConnection)(independent ?? lease).Connection;
		using var client = new ClickHouseClient(connection.Settings);
		context.Count = (int)await client.InsertBinaryAsync(context.Entity.GetTableName(), context.Members, records, GetOptions(connection), cancellation);
	}
	#endregion

	#region 私有方法
	private static InsertOptions GetOptions(ClickHouseConnection connection) => new()
	{
		Database = connection.Database,
		Compressor = connection.UseCompression ? ZstdCompressor.Default : null,
	};

	private static async ValueTask<List<object[]>> GetRecordsAsync(DataImportContext context, MemberCollection members, CancellationToken cancellation)
	{
		if(members == null || members.Count == 0)
			return null;

		//构建导入的数据记录集
		var records = new List<object[]>();
		var input = GetRecordsAsync(context).GetAsyncEnumerator(cancellation);

		try
		{
			while(await input.MoveNextAsync().ConfigureAwait(false))
			{
				var target = input.Current;
				var record = new object[members.Count];

				for(int i = 0; i < members.Count; i++)
				{
					var prepared = await members[i].GetValueAsync(target, cancellation).ConfigureAwait(false);
					target = prepared.Target;
					record[i] = prepared.Value is null or DBNull ? null : prepared.Value;
				}

				records.Add(record);
			}
		}
		catch(Exception error)
		{
			try { await input.DisposeAsync().ConfigureAwait(false); }
			catch(Exception cleanup) when(!ReferenceEquals(error, cleanup))
			{
				throw new AggregateException(error, cleanup);
			}

			throw;
		}

		await input.DisposeAsync().ConfigureAwait(false);

		return records;
	}
	#endregion
}
