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

namespace Zongsoft.Data.Common.Expressions;

public class AggregateExpression : MethodExpression
{
	#region 构造函数
	public AggregateExpression(DataAggregateFunction function, bool distinct, params IExpression[] arguments) : base(function.ToString(), MethodType.Function, arguments)
	{
		this.Function = function;
		this.Distinct = distinct;
	}

	public AggregateExpression(DataAggregate aggregate, params IExpression[] arguments) : base(aggregate.Function.ToString(), MethodType.Function, arguments)
	{
		this.Function = aggregate.Function;
		this.Distinct = aggregate.Distinct;
		this.Alias = GetAlias(aggregate);
	}
	#endregion

	#region 公共属性
	public bool Distinct { get; }
	public new DataAggregateFunction Function { get; }
	#endregion

	#region 静态方法
	internal static string GetNavigation(DataAggregate aggregate, Metadata.IDataEntity entity)
	{
		var name = aggregate.Name;
		var index = name?.IndexOf('.') ?? -1;
		if(index < 1)
			return null;

		var navigation = name[..index];
		if(aggregate.HasWildcard)
			return navigation;

		if(!entity.Properties.TryGetValue(navigation, out var property) ||
			property is not Metadata.IDataEntityComplexProperty { Multiplicity: Metadata.DataAssociationMultiplicity.Many })
			return null;

		if(name.IndexOf('.', index + 1) >= 0)
			throw new DataException(string.Format(Properties.Resources.Aggregate_InvalidNavigationDepth_Message, name));

		return navigation;
	}

	internal static string GetAlias(DataAggregate aggregate, bool related = false)
	{
		if(!string.IsNullOrEmpty(aggregate.Alias))
			return aggregate.Alias;

		var name = aggregate.Name;
		if(aggregate.HasWildcard)
			name = name is { Length: > 1 } ? name[..^2] : null;
		else if(related)
			name = name.Replace(".", string.Empty);

		return $"{name}{aggregate.Function}";
	}

	internal static AggregateExpression Aggregate(DataAggregate aggregate, JoinClause join, string navigation)
	{
		if(aggregate.HasWildcard)
			return new AggregateExpression(aggregate, Expression.Literal("*"));

		var member = aggregate.Name[(navigation.Length + 1)..];
		var table = (TableIdentifier)join.Target;
		if(!table.Entity.Properties.TryGetValue(member, out var property))
			throw new DataException(string.Format(Properties.Resources.DataEntity_FieldNotFound_Message, member, table.Entity.Name));

		if(property is not Metadata.IDataEntitySimplexProperty field)
			throw new DataException(string.Format(Properties.Resources.Aggregate_ComplexFieldUnsupported_Message, member));

		return new AggregateExpression(aggregate.Function, aggregate.Distinct, table.CreateField(field)) { Alias = GetAlias(aggregate, true) };
	}

	public static AggregateExpression Aggregate(DataAggregate aggregate, IExpression argument)
	{
		if(argument is FieldIdentifier field)
			field.Alias = null;

		return new AggregateExpression(aggregate, argument == null ? [] : [argument]);
	}
	#endregion
}
