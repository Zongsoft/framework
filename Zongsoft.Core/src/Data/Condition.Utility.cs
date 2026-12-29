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

using Zongsoft.Expressions.Tokenization;

namespace Zongsoft.Data;

partial class Condition
{
	internal static class Utility
	{
		#region 静态字段
		public static readonly string[] Keywords = ["AND", "OR", "NOT", "LIKE", "IN", "BETWEEN", "EXISTS", "AS", "WHERE", "DISTINCT", "CAST"];

		private static readonly (ConditionOperator Operator, string Symbol, string Alias)[] _operators =
		[
			(ConditionOperator.Equal, "=", "=="),
			(ConditionOperator.NotEqual, "!=", null),
			(ConditionOperator.GreaterThan, ">", null),
			(ConditionOperator.GreaterThanEqual, ">=", null),
			(ConditionOperator.LessThan, "<", null),
			(ConditionOperator.LessThanEqual, "<=", null),
			(ConditionOperator.Like, "LIKE", "*="),
			(ConditionOperator.Between, "BETWEEN", null),
			(ConditionOperator.In, "IN", null),
			(ConditionOperator.NotIn, "NOT IN", null),
			(ConditionOperator.Exists, "EXISTS", null),
			(ConditionOperator.NotExists, "NOT EXISTS", null),
		];
		private static readonly (DataAggregateFunction Function, string Name)[] _aggregates =
		[
			(DataAggregateFunction.Count, "COUNT"),
			(DataAggregateFunction.Sum, "SUM"),
			(DataAggregateFunction.Average, "AVG"),
			(DataAggregateFunction.Median, "MEDIAN"),
			(DataAggregateFunction.Maximum, "MAX"),
			(DataAggregateFunction.Minimum, "MIN"),
			(DataAggregateFunction.Deviation, "STDEV"),
			(DataAggregateFunction.DeviationPopulation, "STDEV_POP"),
			(DataAggregateFunction.Variance, "VAR"),
			(DataAggregateFunction.VariancePopulation, "VAR_POP"),
		];
		#endregion

		#region 表达式规则
		public static NotSupportedException Unsupported(object value) =>
			new(string.Format(Properties.Resources.ConditionExpression_Unsupported_Message, value?.GetType().FullName));

		public static bool IsIdentifier(string name) => IdentifierTokenizer.IsIdentifier(name) && !IsKeyword(name);
		private static bool IsKeyword(string name) => name != null &&
			(name.Equals("null", StringComparison.OrdinalIgnoreCase) || bool.TryParse(name, out _) ||
			 Array.Exists(Keywords, keyword => keyword.Equals(name, StringComparison.OrdinalIgnoreCase)));

		public static string GetSymbol(ConditionOperator @operator)
		{
			foreach(var item in _operators)
			{
				if(item.Operator == @operator)
					return item.Symbol;
			}

			return null;
		}

		public static bool TryGetOperator(string symbol, out ConditionOperator @operator)
		{
			if(!string.IsNullOrEmpty(symbol))
			{
				foreach(var item in _operators)
				{
					if(symbol.Equals(item.Symbol, StringComparison.OrdinalIgnoreCase) || symbol.Equals(item.Alias, StringComparison.OrdinalIgnoreCase))
					{
						@operator = item.Operator;
						return true;
					}
				}
			}

			@operator = default;
			return false;
		}

		public static string GetAggregateName(DataAggregateFunction function)
		{
			foreach(var item in _aggregates)
			{
				if(item.Function == function)
					return item.Name;
			}

			throw Unsupported(function);
		}

		public static bool TryGetAggregateFunction(string name, out DataAggregateFunction function)
		{
			foreach(var item in _aggregates)
			{
				if(item.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
				{
					function = item.Function;
					return true;
				}
			}

			function = default;
			return false;
		}

		public static bool SupportsLength(DataType type) =>
			type.DbType is System.Data.DbType.String or
			System.Data.DbType.AnsiString or
			System.Data.DbType.StringFixedLength or
			System.Data.DbType.AnsiStringFixedLength or
			System.Data.DbType.Binary;
		#endregion

		#region 条件值处理
		public static bool IsIgnored(object value, ConditionBehaviors behaviors) => value switch
		{
			null or DBNull => (behaviors & ConditionBehaviors.IgnoreNull) != 0,
			string text => (behaviors & ConditionBehaviors.IgnoreEmpty) != 0 && string.IsNullOrWhiteSpace(text),
			ICollection items => (behaviors & ConditionBehaviors.IgnoreEmpty) != 0 && items.Count == 0,
			_ => false,
		};

		public static bool IsScalar(object value) => value is null or string or byte[] ||
			value is not (Operand or ICondition or IEnumerable) && !Range.IsRange(value) &&
			(value.GetType().IsValueType || Common.TypeExtension.IsScalarType(value.GetType()));

		public static bool AcceptsNull(ConditionOperator @operator) =>
			@operator is ConditionOperator.Equal or ConditionOperator.NotEqual or ConditionOperator.Like;

		// 模型转换保留无需过滤的原数组和列表。表达式绑定总是生成独立的数组。
		public static object Filter(object value, ConditionBehaviors behaviors, Func<DataArgumentException> invalid, bool preserve = false)
		{
			if(IsIgnored(value, behaviors))
				return null;

			if(value is not IEnumerable items || value is string)
				throw invalid();

			var values = new List<object>();
			bool skipped = false;

			foreach(var item in items)
			{
				if(IsIgnored(item, behaviors))
				{
					skipped = true;
					continue;
				}

				if(item is null or DBNull || !IsScalar(item))
					throw invalid();

				values.Add(item);
			}

			if(values.Count == 0)
				return skipped || (behaviors & ConditionBehaviors.IgnoreEmpty) != 0 ? null : throw invalid();

			return preserve && !skipped && value is IList ? value : ToArray(values);
		}

		public static Array ToArray(List<object> values)
		{
			if(values.Count == 0)
				return null;

			var type = values[0].GetType();

			for(int i = 1; i < values.Count; i++)
			{
				if(values[i].GetType() != type)
					return values.ToArray();
			}

			var result = Array.CreateInstance(type, values.Count);
			for(int i = 0; i < values.Count; i++)
				result.SetValue(values[i], i);

			return result;
		}
		#endregion
	}
}
