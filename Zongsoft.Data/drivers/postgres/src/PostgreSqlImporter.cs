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
		await using var lease = await context.Session.AcquireLeaseAsync(context.Options.TransactionSuppressed, cancellation);

		await using var bulker = await GetBulkerAsync(
			context.Entity.GetTableName(),
			members,
			(NpgsqlConnection)lease.Connection,
			cancellation);

		await foreach(var item in GetRecordsAsync(context).WithCancellation(cancellation).ConfigureAwait(false))
		{
			var target = item;
			if(target is null)
				continue;

			await bulker.StartRowAsync(cancellation).ConfigureAwait(false);

			for(int i = 0; i < members.Count; i++)
			{
				if(members[i].Property.IsSimplex(out var simplex))
				{
					var prepared = await members[i].GetValueAsync(target, cancellation).ConfigureAwait(false);
					target = prepared.Target;
					var value = prepared.Value;

					if(value is null or DBNull)
						await bulker.WriteNullAsync(cancellation);
					else
					{
						var pgType = PostgreSqlUtility.GetDataType(simplex.Type);
						await bulker.WriteAsync(ConvertValue(value, pgType), pgType, cancellation);
					}
				}
			}
		}

		context.Count = (int)await bulker.CompleteAsync(cancellation);
	}
	#endregion

	#region 私有方法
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
