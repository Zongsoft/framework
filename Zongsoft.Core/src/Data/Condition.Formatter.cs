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
using System.Text;

namespace Zongsoft.Data;

partial class Condition
{
	internal static class Formatter
	{
		#region 公共方法
		public static string Format(object value, string format)
		{
			if(string.IsNullOrEmpty(format) || format.Equals("G", StringComparison.OrdinalIgnoreCase))
				return value?.ToString();

			if(!format.Equals("X", StringComparison.OrdinalIgnoreCase))
				throw new FormatException(format);

			if(value is null or ConditionCollection { Count: 0 })
				return string.Empty;

			var text = new StringBuilder();

			if(value is Operand operand)
				WriteOperand(text, operand);
			else if(value is ICondition condition)
				WriteCondition(text, condition);
			else
				throw Utility.Unsupported(value);

			return text.ToString();
		}
		#endregion

		#region 条件格式
		private static void WriteCondition(StringBuilder text, ICondition condition, bool nested = false)
		{
			switch(condition)
			{
				case ConditionCollection group:
					var and = group.Combination == ConditionCombination.And;

					if(group.Count == 0)
						throw Invalid(group.Combination);

					if(group.Count == 1)
					{
						WriteCondition(text.Append(and ? "AND(" : "OR("), group[0]);
						text.Append(')');
						return;
					}

					bool brackets = nested && !and;

					if(brackets)
						text.Append('(');

					for(int i = 0; i < group.Count; i++)
					{
						if(i > 0)
							text.Append(and ? " AND " : " OR ");

						WriteCondition(text, group[i], and);
					}

					if(brackets)
						text.Append(')');

					break;
				case Condition item:
					WriteOperand(text, item.Field);
					var value = Unwrap(item.Value);
					var op = item.Operator;

					if(op == ConditionOperator.Equal && Range.IsRange(value))
						op = ConditionOperator.Between;

					text.Append(' ').Append(Utility.GetSymbol(op) ?? throw Invalid(op));

					switch(op)
					{
						case ConditionOperator.Exists:
						case ConditionOperator.NotExists:
							if(item.Field is not Operand.FieldOperand || value != null && value is not ICondition)
								throw Invalid(op);

							if(value is ICondition filter)
							{
								WriteCondition(text.Append(" ("), filter);
								text.Append(')');
							}

							break;
						case ConditionOperator.In:
						case ConditionOperator.NotIn:
							if(value is not IEnumerable items || value is string)
								throw Invalid(op);

							text.Append(" [");
							bool first = true;

							foreach(var element in items)
							{
								if(element is null or DBNull)
									throw Invalid(op);

								if(!first)
									text.Append(", ");

								Literal.Write(text, element);
								first = false;
							}

							if(first)
								throw Invalid(op);

							text.Append(']');
							break;
						case ConditionOperator.Between:
							if(!Range.IsRange(value, out var minimum, out var maximum))
								throw Invalid(op);

							text.Append(" (");
							if(minimum == null)
								text.Append('?');
							else
								Literal.Write(text, minimum);

							text.Append('~');
							if(maximum == null)
								text.Append('?');
							else
								Literal.Write(text, maximum);

							text.Append(')');
							break;
						default:
							if(value is null or DBNull && !Utility.AcceptsNull(op))
								throw Invalid(op);

							text.Append(' ');

							if(value is Operand right)
								WriteOperand(text, right);
							else
								Literal.Write(text, value);

							break;
					}

					break;
				default:
					throw Utility.Unsupported(condition);
			}
		}
		#endregion

		#region 操作元格式
		private static void WriteOperand(StringBuilder text, Operand operand, int minimum = 0)
		{
			switch(operand)
			{
				case Operand.FieldOperand field:
					WriteField(text, field.Name);
					break;
				case Operand.UnaryOperand unary:
					var prefix = Operand.GetOperator(unary.Type);
					if(prefix.Arity != 1)
						throw Utility.Unsupported(unary);

					text.Append(prefix.Symbol);
					if(unary.Type == OperandType.Negate && Unwrap(unary.Operand) is var number and (uint or ulong))
					{
						Literal.Write(text.Append('('), number);
						text.Append(')');
					}
					else
						WriteOperand(text, unary.Operand, prefix.Precedence);

					break;
				case Operand.BinaryOperand binary:
					var infix = Operand.GetOperator(binary.Type);
					if(infix.Arity != 2)
						throw Invalid(binary.Type);

					if(infix.Precedence < minimum)
						text.Append('(');

					WriteOperand(text, binary.Left, infix.Precedence);
					text.Append(' ').Append(infix.Symbol).Append(' ');
					WriteOperand(text, binary.Right, infix.Precedence + 1);

					if(infix.Precedence < minimum)
						text.Append(')');

					break;
				case Operand.FunctionOperand.CastFunction cast:
					if(!string.IsNullOrEmpty(cast.Style) || cast.ConversionType == null ||
					   !DataType.TryGetScalar(cast.ConversionType.Name, out var type) || type != cast.ConversionType)
						throw Utility.Unsupported(cast);

					if(cast.Length < 0 || cast.Scale > cast.Precision || cast.Precision > 0 && type != DataType.Decimal ||
					   cast.Length > 0 && !Utility.SupportsLength(type))
						throw Invalid(cast.ConversionType);

					WriteOperand(text.Append("CAST("), cast.Value);
					text.Append(" AS ").Append(type.DbType);

					if(cast.Length > 0)
						text.Append('(').Append(cast.Length).Append(')');
					else if(cast.Precision > 0)
						text.Append('(').Append(cast.Precision).Append(", ").Append(cast.Scale).Append(')');

					text.Append(')');
					break;
				case Operand.FunctionOperand call:
					if(!Utility.IsIdentifier(call.Name))
						throw Utility.Unsupported(call);

					text.Append(call.Name).Append('(');
					for(int i = 0; i < call.Arguments.Length; i++)
					{
						if(i > 0)
							text.Append(", ");

						WriteOperand(text, call.Arguments[i]);
					}

					text.Append(')');
					break;
				case Operand.AggregateOperand aggregate:
					text.Append('#').Append(Utility.GetAggregateName(aggregate.Function)).Append('(');
					if(aggregate.Distinct)
						text.Append("DISTINCT ");

					if(!aggregate.HasWildcard)
						WriteField(text, aggregate.Member);
					else if(aggregate.Member.Length == 0)
						text.Append('*');
					else
					{
						WriteField(text, aggregate.Member[..^2]);
						text.Append(".*");
					}

					if(aggregate.Filter != null)
						WriteCondition(text.Append(" WHERE "), aggregate.Filter);

					text.Append(')');
					break;
				case { Type: OperandType.Constant }:
					Literal.Write(text, Unwrap(operand));
					break;
				default:
					throw Utility.Unsupported(operand);
			}
		}

		private static void WriteField(StringBuilder text, string name)
		{
			bool first = true;

			foreach(var part in name.Split('.'))
			{
				if(string.IsNullOrWhiteSpace(part))
					throw Invalid(name);

				if(!first)
					text.Append('.');

				if(Utility.IsIdentifier(part))
					text.Append(part);
				else
					text.Append('`').Append(part.Replace("`", "``")).Append('`');

				first = false;
			}
		}

		private static object Unwrap(object value)
		{
			if(value is not Operand { Type: OperandType.Constant })
				return value;

			return Reflection.Reflector.TryGetValue(ref value, nameof(Operand.ConstantOperand<object>.Value), out var constant) ?
				constant : throw Utility.Unsupported(value);
		}

		private static InvalidOperationException Invalid(object value) => new(string.Format(Properties.Resources.ConditionExpression_Invalid_Message, value));
		#endregion
	}
}
