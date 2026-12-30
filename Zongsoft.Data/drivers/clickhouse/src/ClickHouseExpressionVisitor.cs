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
using System.Data;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;

using Zongsoft.Data.Common;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.ClickHouse;

public class ClickHouseExpressionVisitor : ExpressionVisitorBase
{
	#region 构造函数
	public ClickHouseExpressionVisitor() { }
	#endregion

	#region 公共属性
	public override IExpressionDialect Dialect => ClickHouseExpressionDialect.Instance;
	#endregion

	#region 重写方法
	protected override ExpressionVisitorContext CreateContext() => new QueryContext(this);

	/// <summary>生成 ClickHouse 参数占位符，按字段或参数类型标注数据类型。</summary>
	/// <param name="context">当前表达式访问上下文。</param>
	/// <param name="parameter">待输出的参数表达式。</param>
	protected override void VisitParameter(ExpressionVisitorContext context, ParameterExpression parameter)
	{
		if(context.Find<InsertStatement>() != null)
		{
			//新增语句按目标字段类型在外层包装参数占位符。
			context.Write(parameter.Name);
			return;
		}

		context.Write('{').Write(parameter.Name).Write(':').Write(ClickHouseUtility.GetParameterType(parameter)).Write('}');
	}

	protected override void VisitFunction(ExpressionVisitorContext context, MethodExpression expression)
	{
		if(expression is CastFunctionExpression && context is QueryContext query)
			query.HasCast = true;

		var arguments = expression.Arguments;

		if(expression is AggregateExpression { Function: DataAggregateFunction.Deviation or DataAggregateFunction.Variance } sample)
		{
			// 样本量不足时 ClickHouse 返回 NaN，数据引擎以空值表示无统计结果。
			context.Write("ifNotFinite(");
			base.VisitFunction(context, new AggregateExpression(sample.Function, sample.Distinct, [.. arguments]));
			context.Write(",NULL)");
		}
		else if(expression.Name.Equals(Functions.Choose, StringComparison.OrdinalIgnoreCase) && expression.HasArguments)
		{
			if(arguments.Count == 1)
				context.Write("NULL");
			else
			{
				context.Write("CASE ");
				VisitArgument(context, arguments[0]);

				for(int i = 1; i < arguments.Count; i++)
				{
					context.Write($" WHEN {i} THEN ");
					VisitArgument(context, arguments[i]);
				}

				context.Write(" ELSE NULL END");
			}
		}
		else
		{
			MethodExpression function = null;
			if(arguments is [var value] && (expression.Name.Equals(Functions.IsDate, StringComparison.OrdinalIgnoreCase) ||
				expression.Name.Equals(Functions.IsNumeric, StringComparison.OrdinalIgnoreCase)))
			{
				var parse = expression.Name.Equals(Functions.IsDate, StringComparison.OrdinalIgnoreCase) ?
					"parseDateTimeBestEffortOrNull" : "toFloat64OrNull";
				function = MethodExpression.Function("isNotNull", MethodExpression.Function(parse, MethodExpression.Function("toString", value)));
			}
			else if(arguments is [var text, var start, var length, var replacement] && expression.Name.Equals(Functions.Stuff, StringComparison.OrdinalIgnoreCase))
				function = MethodExpression.Function("overlayUTF8", text, replacement, start, length);
			else if(!expression.HasArguments && expression.Name.Equals(Functions.Date, StringComparison.OrdinalIgnoreCase))
				function = MethodExpression.Function("today");
			else if(!expression.HasArguments && expression.Name.Equals(Functions.Time, StringComparison.OrdinalIgnoreCase))
				function = MethodExpression.Function("toTime", MethodExpression.Function("now"));

			if(function != null)
				function.Alias = expression.Alias;

			base.VisitFunction(context, function ?? expression);
			return;
		}

		if(!string.IsNullOrEmpty(expression.Alias))
			context.Write(" AS ").Write(this.Dialect.GetAlias(expression.Alias));
	}

	protected override void VisitConstant(ExpressionVisitorContext context, ConstantExpression constant)
	{
		var value = constant.Value;
		if(value is null or DBNull)
			context.Write("NULL");
		else if(value is bool boolean)
			context.Write(boolean ? "true" : "false");
		else if(value is not char && Zongsoft.Common.TypeExtension.IsNumeric(value.GetType()))
			context.Write(Convert.ToString(value, CultureInfo.InvariantCulture));
		else
		{
			var text = value switch
			{
				DateOnly day => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
				TimeOnly time => time.ToString("HH:mm:ss.fffffff", CultureInfo.InvariantCulture),
				DateTime date => date.ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture),
				DateTimeOffset instant => instant.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture),
				_ => Convert.ToString(value, CultureInfo.InvariantCulture),
			};

			context.Write('\'').Write(text.Replace("\\", "\\\\").Replace("'", "\\'")).Write('\'');
		}
	}

	protected override void VisitUnary(ExpressionVisitorContext context, UnaryExpression unary)
	{
		if(unary.Operator == Operator.BitwiseNot)
			this.VisitFunction(context, MethodExpression.Function("bitNot", unary.Operand));
		else
			base.VisitUnary(context, unary);
	}

	protected override void VisitCondition(ExpressionVisitorContext context, ConditionExpression condition)
	{
		// 分组回连的等值或双空条件必须表达为单个可识别的连接键。
		if(condition is { Combination: ConditionCombination.Or, Count: 2 } &&
			condition.First() is BinaryExpression { Operator: Operator.Equal, Left: FieldIdentifier left, Right: FieldIdentifier right } &&
			right.Table is JoinClause { Target: SelectStatement } join && context.Depth > 0 && ReferenceEquals(context.Stack.Take(1), join.Conditions) &&
			condition.Last() is ConditionExpression { Combination: ConditionCombination.And, Count: 2 } both &&
			IsNull(both.First(), left) && IsNull(both.Last(), right))
		{
			this.VisitFunction(context, MethodExpression.Function("isNotDistinctFrom", left, right));
			return;
		}

		base.VisitCondition(context, condition);

		static bool IsNull(IExpression expression, FieldIdentifier field) =>
			expression is BinaryExpression { Operator: Operator.Equal or Operator.Is } binary &&
			ReferenceEquals(binary.Left, field) && Expression.IsNull(binary.Right);
	}

	protected override void VisitBinary(ExpressionVisitorContext context, BinaryExpression expression)
	{
		var function = expression.Operator switch
		{
			Operator.And => "bitAnd",
			Operator.Or => "bitOr",
			Operator.Xor => "bitXor",
			_ => null,
		};

		if(function == null)
			base.VisitBinary(context, expression);
		else
			this.VisitFunction(context, MethodExpression.Function(function, expression.Left, expression.Right));
	}

	protected override void VisitExists(ExpressionVisitorContext context, IExpression expression)
	{
		//查找当前表达式所属的语句
		var statement = context.Find<IStatement>();

		//如果当前 Exists/NotExists 表达式位于查询语句，则不需要添加额外的包裹层
		if(statement is SelectStatementBase)
		{
			base.VisitExists(context, expression);
			return;
		}

		context.Write("SELECT * FROM (");
		base.VisitExists(context, expression);
		context.WriteLine(") AS t_" + Zongsoft.Common.Randomizer.GenerateString());
	}

	protected override void VisitStatement(ExpressionVisitorContext context, IStatementBase statement)
	{
		if(context is QueryContext query && statement is SelectStatementBase selection)
			query.HasOuterJoin |= selection.From.Any(source => source is JoinClause { Type: JoinType.Left or JoinType.Right or JoinType.Full });

		switch(statement)
		{
			case TableDefinition table:
				ClickHouseTableDefinitionVisitor.Instance.Visit(context, table);
				break;
			case SelectStatement select:
				// ClickHouse 对没有匹配行的关联标量子查询返回 NULL，计数必须先补零再参与外层运算。
				var count = context.Depth > 0 && context.Stack.Take(1) is BinaryExpression or MethodExpression &&
					select.GroupBy == null && select.Select.Members is [AggregateExpression { Function: DataAggregateFunction.Count }];

				if(count)
					context.Write("coalesce((");

				ClickHouseSelectStatementVisitor.Instance.Visit(context, select);

				if(count)
					context.Write("),0)");
				break;
			case DeleteStatement delete:
				ClickHouseDeleteStatementVisitor.Instance.Visit(context, delete);
				break;
			case InsertStatement insert:
				ClickHouseInsertStatementVisitor.Instance.Visit(context, insert);
				break;
			case UpdateStatement update:
				ClickHouseUpdateStatementVisitor.Instance.Visit(context, update);
				break;
			case UpsertStatement upsert:
				ClickHouseUpsertStatementVisitor.Instance.Visit(context, upsert);
				break;
			case AggregateStatement aggregate:
				ClickHouseAggregateStatementVisitor.Instance.Visit(context, aggregate);
				break;
			case ExistStatement exist:
				ClickHouseExistStatementVisitor.Instance.Visit(context, exist);
				break;
			case ExecutionStatement execution:
				ClickHouseExecutionStatementVisitor.Instance.Visit(context, execution);
				break;
			default:
				throw new DataException(string.Format(Properties.Resources.ExpressionVisitor_StatementUnsupported_Message, statement));
		}
	}
	#endregion

	#region 内部方法
	internal static void VisitSettings(ExpressionVisitorContext context)
	{
		if(context is not QueryContext { Depth: 0 } query)
			return;

		if(query.HasOuterJoin)
			context.Write(" SETTINGS join_use_nulls = 1");

		if(query.HasCast)
			context.Write(query.HasOuterJoin ? ", cast_keep_nullable = 1" : " SETTINGS cast_keep_nullable = 1");
	}
	#endregion

	#region 嵌套子类
	private sealed class QueryContext(ClickHouseExpressionVisitor visitor) : ExpressionVisitorContext(visitor)
	{
		public bool HasCast;
		public bool HasOuterJoin;
	}

	private class ClickHouseExpressionDialect : IExpressionDialect
	{
		#region 单例字段
		public static readonly ClickHouseExpressionDialect Instance = new();
		#endregion

		#region 静态字段
		private static readonly Dictionary<string, string> _functions = new(StringComparer.OrdinalIgnoreCase)
		{
			[Functions.Coalesce] = "coalesce",
			[Functions.Greatest] = "greatest",
			[Functions.Least] = "least",
			[Functions.Abs] = "abs",
			[Functions.Floor] = "floor",
			[Functions.Ceiling] = "ceil",
			[Functions.Power] = "pow",
			[Functions.Sqrt] = "sqrt",
			[Functions.Round] = "round",
			[Functions.Random] = "rand",
			[Functions.Sin] = "sin",
			[Functions.Cos] = "cos",
			[Functions.Tan] = "tan",
			[Functions.Asin] = "asin",
			[Functions.Acos] = "acos",
			[Functions.Atan] = "atan",
			[Functions.Guid] = "generateUUIDv4",
			[Functions.Date] = "toDate",
			[Functions.Time] = "toTime",
			[Functions.Now] = "now",
			[Functions.Day] = "toDayOfMonth",
			[Functions.Month] = "toMonth",
			[Functions.Year] = "toYear",
			[Functions.Week] = "toWeek",
			[Functions.Hour] = "toHour",
			[Functions.Minute] = "toMinute",
			[Functions.Second] = "toSecond",
			[Functions.Concat] = "concat",
			[Functions.Format] = "format",
			[Functions.Length] = "lengthUTF8",
			[Functions.Trim] = "trim",
			[Functions.TrimEnd] = "trimRight",
			[Functions.TrimStart] = "trimLeft",
			[Functions.Substring] = "substringUTF8",
			[Functions.Stuff] = "overlayUTF8",
			[Functions.Reverse] = "reverseUTF8",
			[Functions.Replace] = "replaceAll",
			[Functions.Replicate] = "repeat",
			[Functions.Lower] = "lowerUTF8",
			[Functions.Upper] = "upperUTF8",
		};
		#endregion

		#region 私有构造
		private ClickHouseExpressionDialect() { }
		#endregion

		#region 公共属性
		public string Name => ClickHouseDriver.NAME;
		#endregion

		#region 公共方法
		public string GetAlias(string alias) => QuoteIdentifier(alias);
		public string GetSymbol(Operator @operator) => null;
		public string GetIdentifier(string name) => QuoteIdentifier(name);
		public string GetIdentifier(IIdentifier identifier) =>
			identifier is TableIdentifier table && table.Name.Contains('.') ?
				string.Join('.', table.Name.Split('.').Select(QuoteIdentifier)) : this.GetIdentifier(identifier.Name);
		public string GetIdentifier(ReturningKind kind) => throw new NotSupportedException();

		public string GetDataType(DataType type, int length, byte precision, byte scale)
		{
			var name = type.DbType == DbType.Object ? type.Name :
				ClickHouseUtility.GetDataType(type.DbType, length, precision, scale, false);
			return type.IsArray ? $"Array({name})" : name;
		}

		public string GetMethodName(MethodExpression method)
		{
			if(method.Name.Equals(Functions.IsNull, StringComparison.OrdinalIgnoreCase))
				return method.Arguments?.Count == 1 ? "isNull" : "ifNull";

			return method switch
			{
				AggregateExpression aggregate => GetAggregateName(aggregate.Function),
				SequenceExpression sequence => throw new DataException(string.Format(Properties.Resources.ExpressionVisitor_SequenceUnsupported_Message, sequence.Method)),
				_ => _functions.TryGetValue(method.Name, out var name) ? name : method.Name,
			};
		}
		#endregion

		#region 私有方法
		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
		private static string QuoteIdentifier(string name) => $"`{(name ?? string.Empty).Replace("\\", "\\\\").Replace("`", "\\`")}`";

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
		private static string GetAggregateName(DataAggregateFunction function) => function switch
		{
			DataAggregateFunction.Count => "COUNT",
			DataAggregateFunction.Sum => "sumOrNull",
			DataAggregateFunction.Average => "avgOrNull",
			DataAggregateFunction.Maximum => "maxOrNull",
			DataAggregateFunction.Minimum => "minOrNull",
			DataAggregateFunction.Median => "quantileExactInclusiveOrNull(0.5)",
			DataAggregateFunction.Deviation => "stddevSampOrNull",
			DataAggregateFunction.DeviationPopulation => "stddevPopOrNull",
			DataAggregateFunction.Variance => "varSampOrNull",
			DataAggregateFunction.VariancePopulation => "varPopOrNull",
			_ => throw new NotSupportedException(string.Format(Properties.Resources.ExpressionVisitor_AggregateInvalid_Message, function)),
		};
		#endregion
	}

	private class ClickHouseTableDefinitionVisitor : TableDefinitionVisitor
	{
		#region 单例字段
		public static readonly ClickHouseTableDefinitionVisitor Instance = new();
		#endregion

		#region 私有构造
		private ClickHouseTableDefinitionVisitor() { }
		#endregion
	}
	#endregion
}
