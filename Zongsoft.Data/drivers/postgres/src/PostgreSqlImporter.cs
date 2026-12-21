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
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Npgsql;
using NpgsqlTypes;

using Zongsoft.Data.Common;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.PostgreSql;

public class PostgreSqlImporter : DataImporterBase
{
	#region 重写方法
	/// <summary>使用二进制复制协议批量导入 PostgreSQL 数据。</summary>
	/// <param name="context">当前导入上下文。</param>
	/// <param name="members">按导入顺序排列的成员集合。</param>
	/// <param name="cancellation">用于取消导入操作的令牌。</param>
	/// <returns>表示异步导入操作的任务。</returns>
	protected override async ValueTask OnImportAsync(DataImportContext context, MemberCollection members, CancellationToken cancellation = default)
	{
		var options = context.GetFeature<DataImportOptions>() ?? throw new InvalidOperationException();
		var acquire = context.GetFeature<Func<bool, CancellationToken, ValueTask<DataSession.ConnectionLease>>>() ?? throw new InvalidOperationException();
		await using var lease = await acquire(options.TransactionSuppressed, cancellation);

		var bulker = await GetBulkerAsync(
			context.Entity.GetTableName(),
			members,
			(NpgsqlConnection)lease.Connection,
			cancellation);

		try
		{
			await WriteAsync(context, members, bulker, cancellation).ConfigureAwait(false);
			context.Count = (int)await bulker.CompleteAsync(cancellation).ConfigureAwait(false);
		}
		catch(Exception error)
		{
			await DisposeAsync(bulker, error).ConfigureAwait(false);
			throw;
		}

		await bulker.DisposeAsync().ConfigureAwait(false);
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

	private static async ValueTask WriteAsync(DataImportContext context, MemberCollection members, NpgsqlBinaryImporter bulker, CancellationToken cancellation)
	{
		var input = GetRecordsAsync(context).GetAsyncEnumerator(cancellation);

		try
		{
			while(await input.MoveNextAsync().ConfigureAwait(false))
			{
				var target = input.Current;
				if(target is null)
					continue;

				await bulker.StartRowAsync(cancellation).ConfigureAwait(false);

				for(int i = 0; i < members.Count; i++)
				{
					if(!members[i].Property.IsSimplex(out var simplex))
						continue;

					var prepared = await members[i].GetValueAsync(target, cancellation).ConfigureAwait(false);
					target = prepared.Target;

					if(prepared.Value is null or DBNull)
						await bulker.WriteNullAsync(cancellation).ConfigureAwait(false);
					else
					{
						var pgType = PostgreSqlUtility.GetDataType(simplex.Type);
						await bulker.WriteAsync(ConvertValue(prepared.Value, pgType), pgType, cancellation).ConfigureAwait(false);
					}
				}
			}
		}
		catch(Exception error)
		{
			await DisposeAsync(input, error).ConfigureAwait(false);
			throw;
		}

		await input.DisposeAsync().ConfigureAwait(false);
	}

	private static object ConvertValue(object value, NpgsqlDbType type) => type switch
	{
		NpgsqlDbType.Date => DbType.Date.ConvertValue(value),
		NpgsqlDbType.Time => DbType.Time.ConvertValue(value),
		NpgsqlDbType.Timestamp or NpgsqlDbType.TimestampTz => PostgreSqlUtility.GetTimestamp(value, type == NpgsqlDbType.TimestampTz),
		_ => Zongsoft.Common.Convert.ConvertValue(value, type.AsType()),
	};

	private static async Task<NpgsqlBinaryImporter> GetBulkerAsync(string name, MemberCollection members, NpgsqlConnection connection, CancellationToken cancellation)
	{
		var fields = string.Join(',', members.Select(member => $"\"{member.Name}\""));

		return await connection.BeginBinaryImportAsync($"COPY \"{name}\" ({fields}) FROM STDIN (FORMAT Binary)", cancellation);
	}
	#endregion
}
