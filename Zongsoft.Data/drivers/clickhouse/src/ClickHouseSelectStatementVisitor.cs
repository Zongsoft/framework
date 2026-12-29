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

using Zongsoft.Data.Common;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.ClickHouse;

public class ClickHouseSelectStatementVisitor : SelectStatementVisitor
{
	#region 单例字段
	public static readonly ClickHouseSelectStatementVisitor Instance = new();
	#endregion

	#region 构造函数
	private ClickHouseSelectStatementVisitor() { }
	#endregion

	#region 重写方法
	protected override void OnVisiting(ExpressionVisitorContext context, SelectStatement statement)
	{
		//ClickHouse 驱动一次只执行一条语句，不能附加通用分页的计数查询。
		if(!string.IsNullOrEmpty(statement.Alias))
			context.WriteLine($"/* {statement.Alias} */");
	}

	protected override void OnVisit(ExpressionVisitorContext context, SelectStatement statement)
	{
		//调用基类同名方法
		base.OnVisit(context, statement);

		if(statement.Paging != null)
		{
			if(statement.Paging.IsPaged(out var index, out var size))
				this.VisitPage(context, index, size);
			if(statement.Paging.IsLimited(out var count, out var offset))
				this.VisitLimit(context, count, offset);
		}

		VisitSettings(context, statement);
	}
	#endregion

	#region 内部方法
	internal static void VisitSettings(ExpressionVisitorContext context, SelectStatementBase statement)
	{
		if(context.Depth != 0)
			return;

		//分页总数查询在派生表内执行分组，设置只在最外层输出一次。
		if(statement.From is [SelectStatement rows])
			statement = rows;

		if(!statement.From.Any(source => source is JoinClause { Type: JoinType.Left }))
			return;

		//可选关联的空分组键必须与零值分开，未匹配的汇总列也应保留空值。
		if(statement is SelectStatement { GroupBy: not null } ||
			statement.Select.Members.Any(member => member is AggregateExpression or MethodExpression { Name: Functions.Coalesce, Arguments: [AggregateExpression, _] }))
			context.Write(" SETTINGS join_use_nulls = 1");
	}
	#endregion

	#region 虚拟方法
	protected virtual void VisitPage(ExpressionVisitorContext context, int index, int size)
	{
		if(context.Output.Length > 0)
			context.WriteLine();

		context.Write($"LIMIT {size}");

		if(index > 1)
			context.Write($" OFFSET {(index - 1) * size}");
	}

	protected virtual void VisitLimit(ExpressionVisitorContext context, int count, long offset)
	{
		if(context.Output.Length > 0)
			context.WriteLine();

		context.Write($"LIMIT {count}");

		if(offset > 0)
			context.Write($" OFFSET {offset}");
	}
	#endregion
}
