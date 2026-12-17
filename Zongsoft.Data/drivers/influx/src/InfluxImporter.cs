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
using System.Threading.Tasks;
using System.Collections.Generic;

using InfluxDB3.Client.Write;

using Zongsoft.Data.Common;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.Influx;

public class InfluxImporter : DataImporterBase
{
	#region 重写方法
	/// <summary>将记录转换为数据点并批量写入 InfluxDB。</summary>
	/// <param name="context">当前导入上下文。</param>
	/// <param name="members">按导入顺序排列的成员集合。</param>
	/// <param name="cancellation">用于取消导入操作的令牌。</param>
	/// <returns>表示异步导入操作的任务。</returns>
	protected override async ValueTask OnImportAsync(DataImportContext context, MemberCollection members, CancellationToken cancellation = default)
	{
		await using var connection = (Common.InfluxConnection)await context.Session.Connector.ConnectAsync(cancellation);
		var points = await GetPointsAsync(context, members, cancellation).ConfigureAwait(false);
		await connection.Client.WritePointsAsync(points, null, null, null, cancellation).ConfigureAwait(false);
		context.Count = points.Count;
	}
	#endregion

	#region 私有方法
	private static async ValueTask<List<PointData>> GetPointsAsync(DataImportContext context, MemberCollection members, CancellationToken cancellation)
	{
		var points = new List<PointData>();

		await foreach(var item in GetRecordsAsync(context).WithCancellation(cancellation).ConfigureAwait(false))
		{
			var target = item;
			var record = PointDataValues.Measurement(context.Entity.GetTableName());

			foreach(var member in members)
			{
				var prepared = await member.GetValueAsync(target, cancellation).ConfigureAwait(false);
				target = prepared.Target;
				InfluxUtility.SetValue(record, member.Property, prepared.Value);
			}

			points.Add(InfluxUtility.GetPoint(record));
		}

		return points;
	}
	#endregion
}
