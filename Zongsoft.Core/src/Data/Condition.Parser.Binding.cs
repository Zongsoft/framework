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
using System.Collections;
using System.Collections.Generic;

using Zongsoft.Collections;

namespace Zongsoft.Data;

partial class Condition
{
	private static partial class Parser
	{
		#region 引用描述
		private static void Describe(Node node, string path, List<Expression.Term> terms, ConditionBehaviors behaviors, Func<Expression.Term, ConditionBehaviors> selector)
		{
			if(node is Group group)
			{
				foreach(var item in group.Items)
					Describe(item, path, terms, behaviors, selector);

				return;
			}

			var predicate = (Predicate)node;
			var fields = new List<Expression.Field>();
			var parameters = new List<Expression.Parameter>();
			List<(Node Filter, string Path)> filters = null;

			Visit(predicate.Left, 0);

			if(predicate.Right is Predicate or Group)
				AddFilter(predicate.Right, ((Member)predicate.Left).Name);
			else
				Visit(predicate.Right, 0);

			var term = new Expression.Term(predicate.Operator, behaviors, fields.AsReadOnly(), parameters.AsReadOnly(), predicate.Offset, predicate.Length);

			if(selector != null)
				term = new(predicate.Operator, selector(term), term.Fields, term.Parameters, term.Offset, term.Length);

			predicate.Behaviors = term.Behaviors;
			terms.Add(term);

			if(filters != null)
			{
				foreach(var filter in filters)
					Describe(filter.Filter, filter.Path, terms, behaviors, selector);
			}

			void AddFilter(Node filter, string member)
			{
				var scope = string.IsNullOrEmpty(member) ? path : string.IsNullOrEmpty(path) ? member : path + "." + member;
				(filters ??= []).Add((filter, scope));
			}

			void Visit(Node item, int index = -1)
			{
				switch(item)
				{
					case Member field:
						fields.Add(new(field.Name, path, index >= 0, field.Offset, field.Length));
						break;
					case Parameter parameter:
						parameters.Add(new(parameter.Name, parameter.Kind, index, parameter.Offset, parameter.Length));
						break;
					case Unary unary:
						Visit(unary.Argument);
						break;
					case Binary binary:
						Visit(binary.Left);
						Visit(binary.Right);
						break;
					case Cast cast:
						Visit(cast.Value);
						break;
					case Call call:
						foreach(var argument in call.Arguments)
							Visit(argument);
						break;
					case Aggregate aggregate:
						var name = aggregate.Member?.Name ?? string.Empty;

						if(name.EndsWith(".*", StringComparison.Ordinal))
							fields.Add(new(name[..^2], path, false, aggregate.Member.Offset, aggregate.Member.Length));
						else
							Visit(aggregate.Member);

						if(aggregate.Filter != null)
						{
							int position = name.LastIndexOf('.');
							AddFilter(aggregate.Filter, position > 0 ? name[..position] : null);
						}

						break;
					case Collection collection:
						for(int i = 0; i < collection.Items.Count; i++)
							Visit(collection.Items[i], i);
						break;
					case Interval interval:
						Visit(interval.Minimum, 0);
						Visit(interval.Maximum, 1);
						break;
				}
			}
		}
		#endregion

		#region 参数绑定
		private static ICondition Bind(Node root, Parameters parameters)
		{
			Dictionary<string, List<object>> collections = null;
			return BindCondition(root);

			ICondition BindCondition(Node node)
			{
				if(node is Group group)
				{
					ICondition first = null;
					ConditionCollection conditions = null;

					foreach(var item in group.Items)
					{
						var condition = BindCondition(item);
						if(condition == null)
							continue;

						if(first == null)
							first = condition;
						else
							(conditions ??= new ConditionCollection(group.Combination) { first }).Add(condition);
					}

					if(group.Explicit && first != null)
						return new ConditionCollection(group.Combination) { first };

					return conditions ?? first;
				}

				var predicate = (Predicate)node;
				var behaviors = predicate.Behaviors;
				var op = predicate.Operator;
				Operand left;

				if(predicate.Left is Parameter input)
				{
					var argument = GetValue(input);
					if(Utility.IsIgnored(argument, behaviors))
						left = null;
					else if(argument == null && !Utility.AcceptsNull(op))
						throw Invalid(input);
					else
						left = BindConstant(argument);
				}
				else
					left = BindOperand(predicate.Left);

				var right = predicate.Right;
				object value;

				switch(right)
				{
					case null:
						value = null;
						break;
					case Predicate or Group:
						value = BindCondition(right);
						if(value == null)
							return null;
						break;
					case Collection collection:
						var items = new List<object>(collection.Items.Count);
						foreach(var item in collection.Items)
						{
							var element = GetValue(item);
							if(item is Parameter parameter)
							{
								if(Utility.IsIgnored(element, behaviors))
									continue;

								if(element == null)
									throw Invalid(parameter);
							}

							items.Add(element);
						}

						if(items.Count == 0)
							return null;

						value = Utility.ToArray(items);
						break;
					case Parameter { Kind: Expression.ParameterKind.Collection } parameter:
						var source = GetValue(parameter);
						if(source is IEnumerable enumerable and not (string or IList))
						{
							collections ??= new(StringComparer.OrdinalIgnoreCase);

							if(!collections.TryGetValue(parameter.Name, out var snapshot))
							{
								snapshot = [];
								foreach(var item in enumerable)
									snapshot.Add(item);

								collections.Add(parameter.Name, snapshot);
							}

							source = snapshot;
						}

						value = Utility.Filter(source, behaviors, () => Invalid(parameter));
						if(value == null)
							return null;
						break;
					case Parameter { Kind: Expression.ParameterKind.Range } parameter:
						value = GetValue(parameter);
						if(Utility.IsIgnored(value, behaviors))
							return null;

						if(!Range.IsRange(value))
							throw Invalid(parameter);

						if(!SimplifyRange(ref value, ref op))
							return null;

						break;
					case Interval interval:
						var minimum = GetBound(interval.Minimum, behaviors);
						var maximum = GetBound(interval.Maximum, behaviors);

						if(minimum == null && maximum == null)
							return null;

						if(!TryRange(interval, minimum, maximum, out value))
							throw Invalid((interval.Maximum as Parameter) ?? (Parameter)interval.Minimum);

						if(interval.Minimum is Parameter || interval.Maximum is Parameter)
							SimplifyRange(ref value, ref op);

						break;
					case Parameter parameter:
						value = GetValue(parameter);
						if(Utility.IsIgnored(value, behaviors))
							return null;

						if(value == null && !Utility.AcceptsNull(op))
							throw Invalid(parameter);

						break;
					case Constant:
						value = GetValue(right);
						break;
					default:
						value = BindOperand(right);
						break;
				}

				if(left == null)
					return null;

				//等值比较统一将空值放在右侧，供数据引擎生成 IS NULL 或 IS NOT NULL。
				if(op is ConditionOperator.Equal or ConditionOperator.NotEqual && left is Operand.ConstantOperand<object> { Value: null } && value != null)
					return new Condition(value as Operand ?? BindConstant(value), null, op);

				return new Condition(left, value, op);
			}

			Operand BindOperand(Node node)
			{
				switch(node)
				{
					case Member field:
						return Operand.Field(field.Name);
					case Unary unary:
						return new Operand.UnaryOperand(unary.Type, BindOperand(unary.Argument));
					case Binary binary:
						return new Operand.BinaryOperand(binary.Type, BindOperand(binary.Left), BindOperand(binary.Right));
					case Call call:
						return Operand.Function(call.Name, Array.ConvertAll(call.Arguments, BindOperand));
					case Cast cast:
						return cast.Precision > 0 ?
							Operand.Cast(BindOperand(cast.Value), cast.Type, cast.Precision, cast.Scale) :
							Operand.Cast(BindOperand(cast.Value), cast.Type, cast.Length);
					case Aggregate aggregate:
						return Operand.Aggregate(aggregate.Function, aggregate.Member?.Name, aggregate.Filter == null ? null : BindCondition(aggregate.Filter), aggregate.Distinct);
					default:
						return BindConstant(GetValue(node));
				}
			}

			static Operand BindConstant(object value) =>
				(Operand)Activator.CreateInstance(typeof(Operand.ConstantOperand<>).MakeGenericType(value?.GetType() ?? typeof(object)), [value]);

			object GetBound(Node node, ConditionBehaviors behaviors)
			{
				if(node == null)
					return null;

				var value = GetValue(node);

				if(node is Parameter parameter)
				{
					if(Utility.IsIgnored(value, behaviors))
						return null;

					if(!IsValidBound(value))
						throw Invalid(parameter);
				}

				return value;
			}

			object GetValue(Node node)
			{
				if(node is Constant literal)
					return literal.Value is byte[] bytes ? bytes.Clone() : literal.Value;

				var parameter = (Parameter)node;
				if(parameters == null || !parameters.TryGetValue(parameter.Name, out object value) ||
				   parameter.Kind == Expression.ParameterKind.Scalar && !Utility.IsScalar(value))
					throw Invalid(parameter);

				return value is DBNull ? null : value;
			}

			static DataArgumentException Invalid(Parameter parameter) =>
				new(parameter.Name, string.Format(Properties.Resources.ConditionExpression_Parameter_Message, parameter.Name, parameter.Offset, parameter.Kind));
		}
		#endregion

		#region 范围处理
		private static bool IsValidBound(object value) => value is IComparable && value.GetType().IsValueType;

		private static bool SimplifyRange(ref object value, ref ConditionOperator op)
		{
			if(!Range.IsRange(value, out var minimum, out var maximum))
				return false;

			if(minimum == null || maximum == null || Equals(minimum, maximum))
			{
				op = minimum == null ? ConditionOperator.LessThanEqual : maximum == null ? ConditionOperator.GreaterThanEqual : ConditionOperator.Equal;
				value = minimum ?? maximum;
			}

			return true;
		}

		private static bool TryRange(Interval interval, object minimum, object maximum, out object result)
		{
			result = null;

			if(minimum != null && maximum != null && minimum.GetType() != maximum.GetType())
			{
				if(interval.Minimum is Constant { Integer: true } && Adapt(minimum, maximum.GetType(), out var min))
					minimum = min;
				else if(interval.Maximum is Constant { Integer: true } && Adapt(maximum, minimum.GetType(), out var max))
					maximum = max;
				else
					return false;
			}

			result = Range.Create((minimum ?? maximum).GetType(), minimum, maximum);
			return true;

			static bool Adapt(object value, Type type, out object number)
			{
				number = null;
				if(type.IsEnum || Type.GetTypeCode(type) is < TypeCode.SByte or > TypeCode.Decimal)
					return false;

				try
				{
					number = Convert.ChangeType(value, type, System.Globalization.CultureInfo.InvariantCulture);
					return Convert.ToInt64(value) == Convert.ToInt64(number);
				}
				catch(OverflowException)
				{
					return false;
				}
			}
		}
		#endregion
	}
}
