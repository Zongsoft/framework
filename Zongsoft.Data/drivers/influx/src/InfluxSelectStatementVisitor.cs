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

namespace Zongsoft.Data.Influx;

public class InfluxSelectStatementVisitor : SelectStatementVisitor
{
	#region 单例字段
	public static readonly InfluxSelectStatementVisitor Instance = new();
	#endregion

	#region 私有构造
	private InfluxSelectStatementVisitor() { }
	#endregion

	#region 重写方法
	/// <summary>生成查询列，并为时间戳列保留映射名称。</summary>
	/// <param name="context">当前表达式访问上下文。</param>
	/// <param name="clause">查询的投影子句。</param>
	protected override void VisitSelect(ExpressionVisitorContext context, SelectClause clause)
	{
		//仅在投影中为时间戳列设置别名，避免影响查询条件中共用的字段。
		SelectClause projection = null;

		for(int i = 0; i < clause.Members.Count; i++)
		{
			if(clause.Members[i] is not FieldIdentifier field || !field.IsTimestamp() || !string.IsNullOrEmpty(field.Alias) || field.Name == "time")
				continue;

			if(projection == null)
			{
				projection = new SelectClause(clause.IsDistinct);

				foreach(var member in clause.Members)
					projection.Members.Add(member);
			}

			projection.Members[i] = field.Table == null ?
				new FieldIdentifier("time", field.Name) :
				new FieldIdentifier(field.Table, "time", field.Name);
		}

		base.VisitSelect(context, projection ?? clause);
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
