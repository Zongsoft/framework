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
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using System.Collections;
using System.Collections.Generic;

using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.Common.Expressions;

public static class StatementExtension
{
	#region 静态方法
	public static ValueTask BindAsync(this IStatementBase statement, IDataMutateContextBase context, DbCommand command, CancellationToken cancellation)
	{
		return GetBinder(context).BindAsync(context, statement, command, cancellation);
		static IStatementBinder GetBinder(IDataMutateContextBase context) => context is IDataAccessContext accessor ? accessor.Source.Driver?.Binder ?? StatementBinder.Default : StatementBinder.Default;
	}

	public static ISource From(this IStatement statement, string memberPath, Aliaser aliaser, Func<ISource, IDataEntityComplexProperty, ISource> subqueryFactory, out IDataEntityProperty property)
	{
		return From(statement, statement.Table, memberPath, aliaser, subqueryFactory, out property);
	}

	public static ISource From(this IStatement statement, TableIdentifier origin, string memberPath, Aliaser aliaser, Func<ISource, IDataEntityComplexProperty, ISource> subqueryFactory, out IDataEntityProperty property)
	{
		var found = origin.Reduce(memberPath, ctx =>
		{
			var source = ctx.Source;

			if(ctx.Ancestors != null)
			{
				foreach(var ancestor in ctx.Ancestors)
				{
					source = statement.Join(aliaser, source, ancestor, ctx.Path);
				}
			}

			if(ctx.Property.IsComplex)
			{
				var complex = (IDataEntityComplexProperty)ctx.Property;

				if(complex.Multiplicity == DataAssociationMultiplicity.Many)
				{
					if(subqueryFactory != null)
						return subqueryFactory(source, complex);

					//如果不允许一对多的子查询则抛出异常
					throw new DataException(string.Format(Properties.Resources.Sorting_OneToManyMemberUnsupported_Message, ctx.FullPath));
				}

				source = statement.Join(aliaser, source, complex, ctx.FullPath);
			}

			return source;
		});

		if(found.IsFailed)
			throw new DataException(string.Format(Properties.Resources.DataEntity_InheritedMemberNotFound_Message, memberPath, origin.Entity?.Name));

		//输出找到的属性元素
		property = found.Property;

		//返回找到的源
		return found.Source;
	}

	public static IExpression Where(this IStatement statement, ICondition criteria, Aliaser aliaser, bool fieldExpending = true)
	{
		if(criteria == null)
			return null;

		if(criteria is Condition c)
			return GetConditionExpression(statement, aliaser, c, fieldExpending);

		if(criteria is ConditionCollection cc)
			return GetConditionExpression(statement, aliaser, cc, fieldExpending);

		throw new NotSupportedException(string.Format(Properties.Resources.Condition_TypeUnsupported_Message, criteria.GetType().FullName));
	}
	#endregion

	#region 内部方法
	internal static object GetConstantValue(Operand operand, out DataType type)
	{
		var value = GetConstantValue(operand);
		type = DataType.Get(value?.GetType() ?? operand.GetType().GenericTypeArguments.FirstOrDefault()) ?? DataType.Object;
		return value;
	}

	internal static UnaryExpression GetUnaryExpression(OperandType operation, IExpression argument, DataType argumentType, out DataType type)
	{
		type = operation == OperandType.Not ? DataType.Boolean : argumentType;
		return new UnaryExpression(operation.GetOperator(argumentType.DbType.AsType()), argument);
	}

	internal static IExpression GetBinaryExpression(OperandType operation, IExpression left, DataType leftType, IExpression right, DataType rightType, out DataType type)
	{
		if(operation == OperandType.Add && (leftType.DbType.AsType() == typeof(string) || rightType.DbType.AsType() == typeof(string)))
		{
			type = DataType.String;
			return MethodExpression.Function(Functions.Concat, left, right);
		}

		type = leftType.DbType == DbType.Object ? rightType : leftType;

		if(operation is OperandType.And or OperandType.Or or OperandType.Xor)
		{
			if(!IsCompatible(leftType, type) || !IsCompatible(rightType, type))
				throw new DataException(string.Format(Properties.Resources.Operator_InvalidOperandConversion_Message, operation));
		}

		return new BinaryExpression(operation.GetOperator(type.DbType.AsType()), left, right);

		static bool IsCompatible(DataType operand, DataType result) => !operand.IsArray &&
			(operand.DbType == DbType.Object || (result.DbType == DbType.Boolean ? operand.DbType == DbType.Boolean : operand.DbType.IsInteger()));
	}

	internal static IExpression GetFunctionExpression(Operand.FunctionOperand function, Func<Operand, IExpression> convert, out DataType type)
	{
		type = DataType.Object;

		if(function is Operand.FunctionOperand.CastFunction cast)
		{
			type = cast.ConversionType;
			var value = convert(cast.Value);
			return cast.ConversionType.DbType.IsFloating() ?
				new CastFunctionExpression(value, cast.ConversionType, cast.Precision, cast.Scale, cast.Style) :
				new CastFunctionExpression(value, cast.ConversionType, cast.Length, cast.Style);
		}

		return MethodExpression.Function(function.Name, Array.ConvertAll(function.Arguments, operand => convert(operand)));
	}

	internal static IExpression GetAggregateExpression(IStatementBase host, IDataEntity entity, Aliaser aliaser, Operand.AggregateOperand aggregate, bool fieldExpending)
	{
		var parts = aggregate.Member.Split('.');

		if(parts.Length > 2 || !fieldExpending && parts.Length > 1)
			throw new DataException(string.Format(Properties.Resources.Aggregate_InvalidNavigationDepth_Message, aggregate.Member));

		// HAVING 在当前分组中计算，不能转换为脱离该分组的子查询。
		if(!fieldExpending)
		{
			if(aggregate.Filter != null)
				throw new DataException(string.Format(Properties.Resources.Operand_Unsupported_Message, aggregate.Function));

			return CreateAggregate((IStatement)host, parts[0]);
		}

		ISelectStatementBase query;

		if(parts.Length == 1)
		{
			query = host.Subquery(new TableIdentifier(entity, aliaser.Generate()));

			if(aggregate.Filter != null)
				query.Where = query.Where(aggregate.Filter, aliaser);
		}
		else
		{
			if(!entity.Properties.TryGetValue(parts[0], out var property))
				throw new DataException(string.Format(Properties.Resources.DataEntity_FieldNotFound_Message, parts[0], entity.Name));

			if(property is not IDataEntityComplexProperty complex)
				throw new DataException(string.Format(Properties.Resources.DataEntity_SimplePropertyNavigation_Message, parts[0]));

			query = CreateSubquery(host, aliaser, host.Table, complex, aggregate.Filter, false);
		}

		query.Select.Members.Add(CreateAggregate(query, parts[^1]));
		return query;

		AggregateExpression CreateAggregate(IStatement statement, string member)
		{
			if(aggregate.HasWildcard)
				return new AggregateExpression(DataAggregateFunction.Count, false, Expression.Literal("*"));

			var source = statement.From(member, aliaser, null, out var property);

			if(property.IsComplex)
				throw new DataException(string.Format(Properties.Resources.Aggregate_ComplexFieldUnsupported_Message, member));

			return new AggregateExpression(aggregate.Function, aggregate.Distinct, source.CreateField(property));
		}
	}
	#endregion

	#region 私有方法
	private static object GetConstantValue(Operand operand) => Reflection.Reflector.GetValue(ref operand, nameof(Operand.ConstantOperand<object>.Value));

	private static ConditionExpression GetConditionExpression(IStatement statement, Aliaser aliaser, ConditionCollection conditions, bool fieldExpending)
	{
		if(conditions == null)
			throw new ArgumentNullException(nameof(conditions));

		ConditionExpression expressions = new ConditionExpression(conditions.Combination);

		foreach(var condition in conditions)
		{
			switch(condition)
			{
				case Condition c:
					var item = GetConditionExpression(statement, aliaser, c, fieldExpending);

					if(item != null)
						expressions.Add(item);

					break;
				case ConditionCollection cc:
					var items = GetConditionExpression(statement, aliaser, cc, fieldExpending);

					if(items != null && items.Count > 0)
						expressions.Add(items);

					break;
			}
		}

		return expressions.Count > 0 ? expressions : null;
	}

	private static IExpression GetConditionExpression(IStatement statement, Aliaser aliaser, Condition condition, bool fieldExpending)
	{
		if(condition == null)
			throw new ArgumentNullException(nameof(condition));

		if(condition.Operator == ConditionOperator.Exists || condition.Operator == ConditionOperator.NotExists)
		{
			if(condition.Field.Type == OperandType.Field)
			{
				var subquery = statement.GetSubquery(condition.Name, aliaser, condition.Value as ICondition);

				//设置子查询的返回记录数限定为1，以提升查询性能
				if(subquery is SelectStatement select)
					select.Paging = Paging.Limit(1);

				return condition.Operator == ConditionOperator.Exists ?
					Expression.Exists((IExpression)subquery) :
					Expression.NotExists((IExpression)subquery);
			}

			throw new DataException(string.Format(Properties.Resources.Subquery_BuildFailed_Message, condition.Name, condition.Operator));
		}

		var field = statement.GetOperandExpression(aliaser, condition.Field, fieldExpending, out var dbType);

		if(field == null)
			return null;

		var argument = condition.Value;
		if(argument is Operand { Type: OperandType.Constant } constant)
			argument = GetConstantValue(constant);

		var op = condition.Operator == ConditionOperator.Equal && Range.IsRange(argument) ? ConditionOperator.Between : condition.Operator;

		if(argument is null or DBNull)
		{
			return op switch
			{
				ConditionOperator.Like => Expression.Equal(field, null),
				ConditionOperator.Equal => Expression.Equal(field, null),
				ConditionOperator.NotEqual => Expression.NotEqual(field, null),
				_ => throw new DataException(string.Format(Properties.Resources.Condition_NullParameterValue_Message, condition.Name, op)),
			};
		}

		switch(op)
		{
			case ConditionOperator.Between:
				if(Range.IsRange(argument, out var minimum, out var maximum))
				{
					if(object.Equals(minimum, maximum))
						return Expression.Equal(field, statement.Parameters.AddParameter(minimum));

					if(minimum == null)
						return maximum == null ? null : Expression.LessThanOrEqual(field, statement.Parameters.AddParameter(maximum));

					return maximum == null ?
						   Expression.GreaterThanOrEqual(field, statement.Parameters.AddParameter(minimum)) :
						   Expression.Between(field, statement.Parameters.AddParameter(minimum), statement.Parameters.AddParameter(maximum));
				}

				throw new DataException(Properties.Resources.Condition_InvalidRangeValue_Message);
			case ConditionOperator.Like:
				return Expression.Like(field, GetConditionValue(statement, aliaser, op, argument, dbType, fieldExpending));
			case ConditionOperator.In:
				var value = GetConditionValue(statement, aliaser, op, argument, dbType, fieldExpending);
				var count = GetCollectionCount(value);

				if(count == 0)
					return null;

				if(count == 1 && value is IEnumerable<IExpression> es1)
					return Expression.Equal(field, es1.FirstOrDefault());

				return Expression.In(field, value);
			case ConditionOperator.NotIn:
				value = GetConditionValue(statement, aliaser, op, argument, dbType, fieldExpending);
				count = GetCollectionCount(value);

				if(count == 0)
					return null;

				if(count == 1 && value is IEnumerable<IExpression> es2)
					return Expression.NotEqual(field, es2.FirstOrDefault());

				return Expression.NotIn(field, value);
			case ConditionOperator.Equal:
				return Expression.Equal(field, GetConditionValue(statement, aliaser, op, argument, dbType, fieldExpending));
			case ConditionOperator.NotEqual:
				return Expression.NotEqual(field, GetConditionValue(statement, aliaser, op, argument, dbType, fieldExpending));
			case ConditionOperator.GreaterThan:
				return Expression.GreaterThan(field, GetConditionValue(statement, aliaser, op, argument, dbType, fieldExpending));
			case ConditionOperator.GreaterThanEqual:
				return Expression.GreaterThanOrEqual(field, GetConditionValue(statement, aliaser, op, argument, dbType, fieldExpending));
			case ConditionOperator.LessThan:
				return Expression.LessThan(field, GetConditionValue(statement, aliaser, op, argument, dbType, fieldExpending));
			case ConditionOperator.LessThanEqual:
				return Expression.LessThanOrEqual(field, GetConditionValue(statement, aliaser, op, argument, dbType, fieldExpending));
			default:
				throw new NotSupportedException(string.Format(Properties.Resources.Condition_OperatorUnsupported_Message, op));
		}

		static int GetCollectionCount(object value)
		{
			if(value == null)
				return 0;

			if(value is ICollection<IExpression> genericCollection)
				return genericCollection.Count;

			if(value is ICollection classicCollection)
				return classicCollection.Count;

			return 1;
		}
	}

	private static IExpression GetConditionValue(IStatement statement, Aliaser aliaser, ConditionOperator @operator, object value, DataType type, bool fieldExpending)
	{
		if(value == null)
			return null;

		if(value is IExpression expression)
			return expression;

		if(value is Operand operand)
			return statement.GetOperandExpression(aliaser, operand, fieldExpending, out _);

		if((@operator == ConditionOperator.In || @operator == ConditionOperator.NotIn) && (value.GetType().IsArray || (value.GetType() != typeof(string) && value is IEnumerable)))
		{
			var collection = new ExpressionCollection();

			foreach(var item in (IEnumerable)value)
				collection.Add(statement.Parameters.AddParameter(item, type));

			return collection;
		}

		return statement.Parameters.AddParameter(value, type);
	}

	private static IExpression GetOperandExpression(this IStatement statement, Aliaser aliaser, Operand operand, bool fieldExpending, out DataType type)
	{
		type = DataType.Object;

		if(operand == null)
			return null;

		switch(operand)
		{
			case Operand.FieldOperand field:
				if(fieldExpending)
					return GetField(statement, field.Name, aliaser, out type);

				//HAVING 中的分组别名还原为原字段，分页计数无需投影该别名。
				if(statement is SelectStatement select && select.GroupBy != null)
				{
					foreach(var member in select.Select.Members)
					{
						if(member is FieldIdentifier column && string.Equals(column.Alias ?? column.Name, field.Name, StringComparison.OrdinalIgnoreCase) &&
							column.Token.Property is IDataEntitySimplexProperty property)
						{
							type = property.Type;
							return new FieldIdentifier(column.Table, column.Name) { Token = column.Token };
						}
					}
				}

				if(statement.Table?.Entity?.Properties.TryGetValue(field.Name, out var memberProperty) == true && memberProperty is IDataEntitySimplexProperty simplex)
					type = simplex.Type;

				return new FieldIdentifier(field.Name);
			case { Type: OperandType.Constant }:
				var value = GetConstantValue(operand, out type);

				if(value == null || Convert.IsDBNull(value))
					return Expression.Constant(null);

				if(value is not byte[] && Zongsoft.Common.TypeExtension.IsCollection(value.GetType()))
				{
					var collection = new ExpressionCollection();

					foreach(var item in (ICollection)value)
						collection.Add(statement.Parameters.AddParameter(item));

					return collection;
				}

				return statement.Parameters.AddParameter(value);
			case Operand.AggregateOperand aggregate:
				return GetAggregateExpression(statement, statement.Table.Entity, aliaser, aggregate, fieldExpending);
			case Operand.FunctionOperand function:
				return GetFunctionExpression(function, argument => statement.GetOperandExpression(aliaser, argument, fieldExpending, out _), out type);
			case Operand.UnaryOperand unary:
				var argument = statement.GetOperandExpression(aliaser, unary.Operand, fieldExpending, out var argumentType);
				return GetUnaryExpression(unary.Type, argument, argumentType, out type);
			case Operand.BinaryOperand binary:
				var left = statement.GetOperandExpression(aliaser, binary.Left, fieldExpending, out var leftType);
				var right = statement.GetOperandExpression(aliaser, binary.Right, fieldExpending, out var rightType);
				return GetBinaryExpression(binary.Type, left, leftType, right, rightType, out type);
			default:
				throw new DataException(string.Format(Properties.Resources.Operand_Unsupported_Message, operand.Type));
		}
	}

	private static FieldIdentifier GetField(IStatement host, string name, Aliaser aliaser, out DataType type)
	{
		var source = From(host, name, aliaser, (src, complex) => CreateSubquery(host, aliaser, src, complex, null), out var property);

		if(property.IsSimplex)
		{
			type = ((IDataEntitySimplexProperty)property).Type;
			return source.CreateField(property);
		}

		throw new DataException(string.Format(Properties.Resources.Field_ComplexOperationUnsupported_Message, name));
	}

	private static ISource GetSubquery(this IStatement statement, string name, Aliaser aliaser, ICondition filter)
	{
		var subquery = From(statement, name, aliaser, (src, complex) => CreateSubquery(statement, aliaser, src, complex, filter), out var property);

		if(property.IsComplex && ((IDataEntityComplexProperty)property).Multiplicity == DataAssociationMultiplicity.Many)
			return subquery;

		throw new DataException(string.Format(Properties.Resources.Field_SubqueryUnsupported_Message, name));
	}

	private static ISelectStatementBase CreateSubquery(IStatementBase host, Aliaser aliaser, ISource source, IDataEntityComplexProperty complex, ICondition criteria, bool selectKeys = true)
	{
		var subquery = host.Subquery(new TableIdentifier(complex.Foreign, aliaser.Generate()));
		var where = ConditionExpression.And();

		foreach(var link in complex.Links)
		{
			if(selectKeys)
				subquery.Select.Members.Add(subquery.Table.CreateField(link.ForeignKey));

			var anchorSource = source;

			foreach(var anchor in link.GetAnchors())
			{
				if(anchor.IsComplex)
				{
					if(host is not IStatement statement)
						throw new DataException(string.Format(Properties.Resources.Aggregate_InvalidNavigationDepth_Message, complex.Name));

					anchorSource = statement.Join(aliaser, anchorSource, (IDataEntityComplexProperty)anchor);
				}
				else
				{
					where.Add(Expression.Equal(
						subquery.Table.CreateField(link.ForeignKey),
						anchorSource.CreateField(anchor)
					));
				}
			}
		}

		if(complex.HasConstraints())
		{
			foreach(var constraint in complex.Constraints)
			{
				where.Add(Expression.Equal(
					constraint.Actor == DataAssociationConstraintActor.Principal ?
						source.CreateField(complex.Entity.Properties[constraint.Name]) :
						subquery.Table.CreateField(complex.Foreign.Properties[constraint.Name]),
					complex.GetConstraintValue(constraint)
				));
			}
		}

		if(criteria != null)
			where.Add(Where(subquery, criteria, aliaser));

		subquery.Where = where;
		return subquery;
	}

	private static ParameterExpression AddParameter(this ParameterExpressionCollection parameters, object value, DataType type = null)
	{
		var parameter = type != null && type != DataType.Object ? Expression.Parameter(type, value) : Expression.Parameter(value);
		parameters.Add(parameter);
		return parameter;
	}
	#endregion
}
