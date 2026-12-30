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

using Zongsoft.Data.Common;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.ClickHouse;

public class ClickHouseSelectStatementBuilder : SelectStatementBuilder
{
	#region 构造函数
	public ClickHouseSelectStatementBuilder() { }
	#endregion

	#region 重写方法
	protected override SelectStatement CreateStatement(DataSelectContext context)
	{
		var paging = context.Paging;
		return new SelectStatement(context.Entity)
		{
			Paging = paging != null && paging.IsPaged(out var index, out var size) ?
				Paging.Limit(size, (long)(index - 1) * size) : paging?.ToLimited(),
		};
	}
	#endregion
}
