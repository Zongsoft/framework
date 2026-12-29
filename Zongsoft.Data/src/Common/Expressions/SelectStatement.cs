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

using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.Common.Expressions;

/// <summary>表示查询语句的类。</summary>
public class SelectStatement : SelectStatementBase
{
	#region 构造函数
	public SelectStatement(string alias = null) : base(alias) { }
	public SelectStatement(ISource source, string alias = null) : base(source, alias) { }
	public SelectStatement(IDataEntity entity, string alias = null) : base(entity, alias) { }
	protected SelectStatement(ISource source, string alias, ParameterExpressionCollection parameters) : base(source, alias, parameters) { }
	#endregion

	#region 内部属性
	internal bool IsAggregate { get; set; }
	#endregion

	#region 内部方法
	//总数查询与取页查询共享已验证的筛选范围。
	internal SelectStatement CreateCount()
	{
		var count = new SelectStatement { With = this.With };
		var rows = this.GroupBy == null && !this.IsAggregate && !this.Select.IsDistinct ? count : new SelectStatement("__groups__") { GroupBy = this.GroupBy };
		rows.Where = this.Where;

		foreach(var source in this.From)
			rows.From.Add(source);

		foreach(var parameter in this.Parameters)
			count.Parameters.Add(parameter);

		if(rows != count)
		{
			if(this.Select.IsDistinct)
			{
				//按完整投影去重，保留多列组合和空值。
				rows.Select.IsDistinct = true;
				foreach(var member in this.Select.Members)
					rows.Select.Members.Add(member);
			}
			else
			{
				//无键汇总始终返回一行，包括主查询未命中任何记录的情形。
				rows.Select.Members.Add(this.GroupBy == null ?
					new AggregateExpression(DataAggregateFunction.Count, false, Expression.Literal("*")) { Alias = "RowMarker" } :
					Expression.Literal("1 AS RowMarker"));
			}

			count.From.Add(rows);
		}

		count.Select.Members.Add(new AggregateExpression(DataAggregateFunction.Count, false, Expression.Literal("*")));
		return count;
	}
	#endregion

	#region 公共属性
	/// <summary>获取或设置查询语句的输出表标识。</summary>
	/// <remarks>在一对多关系（即含有从属查询语句）中，通常需要通过主查询语句的输出表标识来进行关联数据过滤。</remarks>
	public IIdentifier Into { get; set; }

	/// <summary>获取或设置查询语句的分组子句。</summary>
	public GroupByClause GroupBy { get; set; }

	/// <summary>获取或设置查询语句的排序子句。</summary>
	public OrderByClause OrderBy { get; set; }

	/// <summary>获取或设置查询语句的分页信息。</summary>
	public Paging Paging { get; set; }
	#endregion
}
