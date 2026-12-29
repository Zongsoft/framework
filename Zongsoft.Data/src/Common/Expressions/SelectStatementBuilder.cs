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
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.Common.Expressions;

public class SelectStatementBuilder : IStatementBuilder<DataSelectContext>
{
	#region 构建方法
	public async IAsyncEnumerable<IStatementBase> BuildAsync(DataSelectContext context, [EnumeratorCancellation] CancellationToken cancellation = default)
	{
		var statement = this.CreateStatement(context);

		if(statement.Select != null)
			statement.Select.IsDistinct = context.Options.IsDistinct;

		//集合字段必须在最终分组中计算，先确定各导航的汇总方式。
		HashSet<string> collections = null;
		if(context.Grouping != null)
		{
			foreach(var aggregate in context.Grouping.Aggregates)
			{
				if(!aggregate.HasWildcard && AggregateExpression.GetNavigation(aggregate, context.Entity) is string navigation)
					(collections ??= new(StringComparer.OrdinalIgnoreCase)).Add(navigation);
			}

			if(collections != null)
				GenerateFilteredSource(context.Aliaser, statement, await context.ValidateAsync(cancellation).ConfigureAwait(false));

			GenerateGrouping(context.Aliaser, statement, context.Grouping, collections);
		}

		//生成查询成员
		if(context.Schema != null && !context.Schema.IsEmpty)
		{
			if(context.Grouping == null)
			{
				foreach(var member in context.Schema.Members)
				{
					//生成数据模式对应的子句
					GenerateSchema(context.Aliaser, statement, statement.Table, member);
				}
			}
			else
			{
				foreach(var member in context.Schema.Members)
				{
					if(!member.Ignored && member.Token.Property.IsComplex)
						GenerateSchema(context.Aliaser, statement, statement.Table, member, true);
				}
			}
		}

		//生成条件子句
		if(collections == null)
			statement.Where = statement.Where(await context.ValidateAsync(cancellation).ConfigureAwait(false), context.Aliaser);

		//生成排序子句
		GenerateSortings(context.Aliaser, statement, statement.Table, context.Sortings);

		yield return statement;
	}
	#endregion

	#region 虚拟方法
	protected virtual SelectStatement CreateStatement(DataSelectContext context) => new(context.Entity) { Paging = context.Paging };
	#endregion

	#region 私有方法
	private static void GenerateFilteredSource(Aliaser aliaser, SelectStatement statement, ICondition criteria)
	{
		if(criteria == null)
			return;

		//条件及其导航关联只构建一次，参数始终属于外层语句。
		var rows = new SelectStatement(statement.Table, statement.Table.Alias);
		rows.Select.Members.Add(Expression.Literal(statement.Table.Alias + ".*"));
		rows.Where = statement.Where(criteria, aliaser);

		for(int i = 1; i < statement.From.Count; i++)
			rows.From.Add(statement.From[i]);

		var source = new CommonTableExpression(aliaser.Generate("Filtered"), rows);
		(statement.With ??= new()).Add(source);
		statement.From.Clear();
		statement.From.Add(source);
	}

	private static void GenerateGrouping(Aliaser aliaser, SelectStatement statement, Grouping grouping, HashSet<string> collections)
	{
		if(grouping == null)
			return;

		if(grouping.Keys != null && grouping.Keys.Length > 0)
		{
			//创建分组子句
			statement.GroupBy = new GroupByClause();

			foreach(var key in grouping.Keys)
				GenerateGroupingKey(aliaser, statement, key.Name, key.Alias);

			if(grouping.Filter != null)
			{
				statement.GroupBy.Having = statement.Where(grouping.Filter, aliaser, false);
			}
		}
		else if(grouping.Filter != null)
			throw new DataException(string.Format(Properties.Resources.Operand_Unsupported_Message, nameof(grouping.Filter)));

		foreach(var aggregate in grouping.Aggregates)
		{
			statement.IsAggregate = true;
			var navigation = AggregateExpression.GetNavigation(aggregate, statement.Table.Entity);

			if(navigation != null && collections?.Contains(navigation) == true)
				GenerateNavigationAggregate(aliaser, statement, grouping, navigation, aggregate);
			else if(navigation != null)
			{
				//仅统计关联行时按外键预汇总，再按主表分组累加。
				var join = JoinClause.JoinAggregate(statement, aliaser, navigation, grouped: true);
				var summary = (SelectStatement)join.Target;
				var quantity = summary.Select.Members.OfType<AggregateExpression>().Single();
				var sum = new AggregateExpression(DataAggregateFunction.Sum, false, join.CreateField(quantity.Alias));
				var count = MethodExpression.Function(Functions.Coalesce, sum, Expression.Constant(0));
				count.Alias = AggregateExpression.GetAlias(aggregate);
				statement.Select.Members.Add(count);
			}
			else if(aggregate.HasWildcard)
				statement.Select.Members.Add(new AggregateExpression(aggregate, Expression.Constant(0)));
			else
			{
				var source = statement.From(aggregate.Name, aliaser, null, out var property);

				if(property.IsComplex)
					throw new DataException(string.Format(Properties.Resources.Aggregate_ComplexFieldUnsupported_Message, property.Name));

				statement.Select.Members.Add(
					new AggregateExpression(aggregate, source.CreateField(property)));
			}
		}
	}

	private static FieldIdentifier GenerateGroupingKey(Aliaser aliaser, SelectStatement statement, string name, string alias)
	{
		var source = statement.From(name, aliaser, null, out var property);

		if(property.IsComplex)
			throw new DataException(string.Format(Properties.Resources.Grouping_ComplexKeyUnsupported_Message, property.Name));

		var column = source.CreateField(property);
		column.Alias = null;
		statement.GroupBy.Keys.Add(column);

		var field = source.CreateField(property);
		field.Alias = alias ?? field.Alias;
		statement.Select.Members.Add(field);
		return field;
	}

	private static void GenerateNavigationAggregate(Aliaser aliaser, SelectStatement statement, Grouping grouping, string navigation, DataAggregate aggregate)
	{
		var join = GetAggregateJoin(aliaser, statement, grouping, navigation);
		var summary = (SelectStatement)join.Target;

		//每个导航每组只有一行，MAX 取回该值，避免重复计算 AVG 和 DISTINCT。
		var details = JoinClause.JoinAggregate(summary, aliaser, navigation, grouped: false);
		var value = AggregateExpression.Aggregate(aggregate, details, navigation);
		var alias = value.Alias;
		value.Alias = $"Value{summary.Select.Members.Count}";
		summary.Select.Members.Add(value);
		MethodExpression result = new AggregateExpression(DataAggregateFunction.Maximum, false, join.CreateField(value.Alias));

		if(aggregate.Function == DataAggregateFunction.Count)
			result = MethodExpression.Function(Functions.Coalesce, result, Expression.Constant(0));

		result.Alias = alias;
		statement.Select.Members.Add(result);
	}

	private static JoinClause GetAggregateJoin(Aliaser aliaser, SelectStatement statement, Grouping grouping, string navigation)
	{
		var name = JoinClause.GetAggregateName(navigation);
		if(statement.From.TryGetValue(name, out var existing))
			return (JoinClause)existing;

		var summary = new SelectStatement(statement.Table, aliaser.Generate());
		summary.From[0] = statement.From[0];
		var join = new JoinClause(name, summary, JoinType.Left);

		if(statement.GroupBy == null)
			join.Conditions.Add(Expression.Equal(Expression.Constant(1), Expression.Constant(1)));
		else
		{
			summary.GroupBy = new GroupByClause();
			int index = 0;

			foreach(var outer in statement.GroupBy.Keys)
			{
				var projected = GenerateGroupingKey(aliaser, summary, grouping.Keys[index].Name, $"Key{index}");
				var inner = join.CreateField(projected.Alias);
				index++;

				//可选导航会使原本非空的字段也产生空分组。
				join.Conditions.Add(ConditionExpression.Or(
					Expression.Equal(outer, inner),
					ConditionExpression.And(Expression.Equal(outer, null), Expression.Equal(inner, null))));
			}
		}

		statement.From.Add(join);
		return join;
	}

	private static void GenerateSortings(Aliaser aliaser, SelectStatement statement, TableIdentifier origin, Sorting[] sortings)
	{
		if(sortings == null || sortings.Length == 0)
			return;

		statement.OrderBy = new OrderByClause();

		foreach(var sorting in sortings)
		{
			if(string.IsNullOrEmpty(sorting.Name))
				continue;

			var source = statement.From(origin, sorting.Name, aliaser, null, out var property);

			var simplex = property.IsSimplex ?
				(IDataEntitySimplexProperty)property :
				throw new DataException(string.Format(Properties.Resources.Sorting_ComplexPropertyUnsupported_Message, property.Entity.Name, property.Name));

			if(!simplex.IsPrimaryKey && !simplex.Sortable)
				throw new DataException(string.Format(Properties.Resources.Sorting_PropertyDisabled_Message, property.Entity.Name, property.Name));

			var field = source.CreateField(property);
			field.Alias = null;
			statement.OrderBy.Add(field, sorting.Mode);
		}
	}

	internal static void GenerateSchema(Aliaser aliaser, SelectStatement statement, ISource origin, SchemaMember member)
		=> GenerateSchema(aliaser, statement, origin, member, false);

	private static void GenerateSchema(Aliaser aliaser, SelectStatement statement, ISource origin, SchemaMember member, bool grouped)
	{
		if(member.Ignored)
			return;

		if(member.Ancestors != null)
		{
			foreach(var ancestor in member.Ancestors)
			{
				origin = statement.Join(aliaser, origin, ancestor, member.Path);
			}
		}

		if(member.Token.Property.IsComplex)
		{
			var complex = (IDataEntityComplexProperty)member.Token.Property;

			//一对多的导航属性对应一个新语句（新语句别名即为该导航属性的全称）
			if(complex.Multiplicity == DataAssociationMultiplicity.Many)
			{
				var slave = new SelectStatement(complex.Foreign, member.FullPath) { Paging = member.Limit > 0 ? Paging.Limit(member.Limit) : null };
				ISource target = slave.Table;

				if(complex.ForeignProperty != null)
				{
					if(complex.ForeignProperty.IsSimplex)
						slave.Select.Members.Add(slave.Table.CreateField(complex.ForeignProperty));
					else
						target = slave.Join(aliaser, slave.Table, (IDataEntityComplexProperty)complex.ForeignProperty);
				}

				statement.Slaves.Add(slave);

				//为一对多的导航属性增加必须的链接字段及对应的条件参数
				foreach(var link in complex.Links)
				{
					var anchorSource = origin;
					foreach(var anchor in link.GetAnchors())
					{
						if(anchor.IsComplex)
						{
							anchorSource = statement.Join(aliaser, anchorSource, (IDataEntityComplexProperty)anchor);
						}
						else
						{
							var parameter = slave.Parameters.Add(GetAnchorName(slave, complex, anchor.Name), link.ForeignKey.Type);
							var principalField = anchorSource.CreateField(anchor);
							principalField.Alias = "$" + member.FullPath + ":" + parameter.Name;
							statement.Select.Members.Add(principalField);

							var foreignField = slave.Table.CreateField(link.ForeignKey);
							foreignField.Alias = null;

							var condition = Expression.Equal(foreignField, parameter);
							slave.Where = slave.Where == null ? condition : Expression.AndAlso(slave.Where, condition);
						}
					}
				}

				//为导航属性增加约束过滤条件
				if(complex.HasConstraints())
				{
					foreach(var constraint in complex.Constraints)
					{
						var actor = constraint.Actor switch
						{
							DataAssociationConstraintActor.Principal => statement.Table,
							DataAssociationConstraintActor.Foreign => slave.Table,
							_ => throw new DataException(string.Format(Properties.Resources.Constraint_InvalidActor_Message, constraint.Actor))
						};

						slave.Where = Expression.AndAlso(slave.Where,
							Expression.Equal(
								actor.CreateField(constraint.Name),
								complex.GetConstraintValue(constraint)));
					}
				}

				if(member.Sortings != null)
					GenerateSortings(aliaser, slave, target is JoinClause join ? (TableIdentifier)join.Target : slave.Table, member.Sortings);

				if(member.HasChildren)
				{
					foreach(var child in member.Children)
					{
						GenerateSchema(aliaser, slave, target, child);
					}
				}

				return;
			}

			//对于一对一的导航属性，创建其关联子句即可
			origin = statement.Join(aliaser, origin, complex, member.FullPath);
		}
		else
			GenerateField(statement, origin, member.Token.Property, member.Path);

		if(member.HasChildren)
		{
			foreach(var child in member.Children)
			{
				GenerateSchema(aliaser, statement, origin, child, grouped);
			}

			//普通查询补齐导航主键，以区分空关联与字段均为空的实体；聚合投影不引入逐行标识。
			if(!grouped && member.Token.Property is IDataEntityComplexProperty complex)
			{
				foreach(var key in complex.GetTarget().Key)
				{
					if(!member.Children.Contains(key.Name))
						GenerateField(statement, origin, key, member.FullPath);
				}
			}
		}
	}

	private static string GetAnchorName(SelectStatement slave, IDataEntityComplexProperty complex, string name)
	{
		if(!slave.Parameters.Contains(name))
			return name;

		//同名锚点分开传值，避免占用后续锚点的原名。
		int index = slave.Parameters.Count;
		do
		{
			name = $"link{index++}";
		}
		while(slave.Parameters.Contains(name) || Array.Exists(complex.Links, link =>
			link.Anchor.AsSpan(link.Anchor.LastIndexOf('.') + 1).Equals(name, StringComparison.OrdinalIgnoreCase)));

		return name;
	}

	private static void GenerateField(SelectStatement statement, ISource origin, IDataEntityProperty property, string path)
	{
		var field = origin.CreateField(property);

		//导航字段使用相对于当前语句的完整路径，不修改调用方的数据模式。
		if(!string.IsNullOrEmpty(path) && !string.Equals(path, statement.Alias, StringComparison.OrdinalIgnoreCase))
		{
			var fullPath = path + "." + property.Name;
			field.Alias = string.IsNullOrEmpty(statement.Alias) ? fullPath :
				Zongsoft.Common.StringExtension.TrimStart(fullPath, statement.Alias + ".", StringComparison.OrdinalIgnoreCase);
		}

		if(!statement.Select.Members.Contains(field))
			statement.Select.Members.Add(field);
	}
	#endregion
}
