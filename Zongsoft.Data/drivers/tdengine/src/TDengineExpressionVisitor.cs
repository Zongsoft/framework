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
using System.Globalization;

using Zongsoft.Data.Common;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.TDengine;

public class TDengineExpressionVisitor : ExpressionVisitorBase
{
	#region 构造函数
	public TDengineExpressionVisitor() { }
	#endregion

	#region 公共属性
	public override IExpressionDialect Dialect => TDengineExpressionDialect.Instance;
	#endregion

	#region 重写方法
	protected override void VisitParameter(ExpressionVisitorContext context, ParameterExpression parameter)
	{
		if(context.Find<DeleteStatement>() != null)
		{
			WriteDeleteValue(context, parameter);
			return;
		}

		//查询保留原名以便按锚点回填。
		if(context.Find<IStatementBase>(-1) is ISelectStatementBase)
		{
			WritePositionalParameter(context, parameter);
			return;
		}

		//写入以 $ 和 @ 区分标签与数据。
		var prefix = parameter.Field.IsTagField() ? '$' : '@';
		parameter.Name = prefix + parameter.Name.TrimStart('$', '@');
		context.Write('?');
	}

	protected override void VisitUnary(ExpressionVisitorContext context, UnaryExpression unary)
	{
		//逻辑非仅用于谓词。
		if(unary.Operator == Operator.Not && !IsPredicate(unary.Operand))
			throw new NotSupportedException(string.Format(Properties.Resources.ExpressionVisitor_OperatorUnsupported_Message, unary.Operator));

		base.VisitUnary(context, unary);
	}

	protected override void VisitBinary(ExpressionVisitorContext context, BinaryExpression expression)
	{
		if(expression.Operator is Operator.AndAlso or Operator.OrElse && !IsPredicate(expression))
			throw new NotSupportedException(string.Format(Properties.Resources.ExpressionVisitor_OperatorUnsupported_Message, expression.Operator));

		base.VisitBinary(context, expression);
	}

	protected override void VisitStatement(ExpressionVisitorContext context, IStatementBase statement)
	{
		switch(statement)
		{
			case TableDefinition table:
				TDengineTableDefinitionVisitor.Instance.Visit(context, table);
				break;
			case SelectStatement select:
				TDengineSelectStatementVisitor.Instance.Visit(context, select);
				break;
			case DeleteStatement delete:
				TDengineDeleteStatementVisitor.Instance.Visit(context, delete);
				break;
			case InsertStatement insert:
				TDengineInsertStatementVisitor.Instance.Visit(context, insert);
				break;
			case UpdateStatement:
				throw new NotSupportedException(Properties.Resources.Statement_UpdateUnsupported_Message);
			case UpsertStatement upsert:
				TDengineUpsertStatementVisitor.Instance.Visit(context, upsert);
				break;
			case AggregateStatement aggregate:
				TDengineAggregateStatementVisitor.Instance.Visit(context, aggregate);
				break;
			case ExistStatement exist:
				TDengineExistStatementVisitor.Instance.Visit(context, exist);
				break;
			case ExecutionStatement execution:
				TDengineExecutionStatementVisitor.Instance.Visit(context, execution);
				break;
			default:
				throw new DataException(string.Format(Properties.Resources.ExpressionVisitor_StatementUnsupported_Message, statement));
		}
	}

	protected override void VisitFunction(ExpressionVisitorContext context, MethodExpression expression)
	{
		if(expression is AggregateExpression { Function: DataAggregateFunction.Median } median)
		{
			if(median.Distinct)
				throw new NotSupportedException(string.Format(Properties.Resources.ExpressionVisitor_AggregateInvalid_Message, median.Function));

			var percentile = MethodExpression.Function(this.Dialect.GetMethodName(median), median.Arguments[0], Expression.Constant(50));
			percentile.Alias = median.Alias;
			base.VisitFunction(context, percentile);
			return;
		}

		base.VisitFunction(context, expression);
	}
	#endregion

	#region 私有方法
	private static void WriteDeleteValue(ExpressionVisitorContext context, ParameterExpression parameter)
	{
		if(!parameter.IsChanged)
			throw new DataException(string.Format(Properties.Resources.DeleteStatement_ParameterValueMissing_Message, parameter.Name));

		switch(TDengineUtility.Convert(parameter.Value))
		{
			case null:
				context.Write("NULL");
				break;
			case DateTime datetime:
				context.Write($"'{datetime.ToUniversalTime():yyyy-MM-ddTHH:mm:ss.fffZ}'");
				break;
			case DateTimeOffset datetime:
				context.Write($"'{datetime.UtcDateTime:yyyy-MM-ddTHH:mm:ss.fffZ}'");
				break;
			case string text:
				context.Write($"'{text.Replace("'", "''")}'");
				break;
			case bool boolean:
				context.Write(boolean ? "TRUE" : "FALSE");
				break;
			case IFormattable formattable:
				context.Write(formattable.ToString(null, CultureInfo.InvariantCulture));
				break;
			default:
				context.Write($"'{parameter.Value.ToString().Replace("'", "''")}'");
				break;
		}
	}
	#endregion

	#region 嵌套子类
	private class TDengineExpressionDialect : IExpressionDialect
	{
		#region 单例字段
		public static readonly TDengineExpressionDialect Instance = new();
		#endregion

		#region 私有构造
		private TDengineExpressionDialect() { }
		#endregion

		#region 公共属性
		public string Name => TDengineDriver.NAME;
		#endregion

		#region 公共方法
		public string GetAlias(string alias) => $"`{alias}`";
		public string GetSymbol(Operator @operator) => null;
		public string GetIdentifier(string name) => $"`{name}`";
		public string GetIdentifier(IIdentifier identifier) => this.GetIdentifier(identifier.Name);
		public string GetIdentifier(ReturningKind kind) => throw new NotSupportedException();

		public string GetDataType(DataType type, int length, byte precision, byte scale) => type.DbType switch
		{
			DbType.AnsiString => length > 0 ? $"varchar({length})" : "varchar(16382)",
			DbType.AnsiStringFixedLength => length > 0 ? $"varchar({length})" : "varchar(16382)",
			DbType.String => length > 0 ? $"nchar({length})" : "nchar(4096)",
			DbType.StringFixedLength => length > 0 ? $"nchar({length})" : "nchar(4096)",
			DbType.Binary => length > 0 ? $"varbinary({length})" : "varbinary(16382)",
			DbType.Boolean => "bool",
			DbType.Byte => "tinyint unsigned",
			DbType.SByte => "tinyint",
			DbType.Date => "timestamp",
			DbType.DateTime => "timestamp",
			DbType.DateTime2 => "timestamp",
			DbType.DateTimeOffset => "timestamp",
			DbType.Guid => "binary(16)",
			DbType.Int16 => "smallint",
			DbType.Int32 => "int",
			DbType.Int64 => "bigint",
			DbType.Object => "json",
			DbType.Time => "timestamp",
			DbType.UInt16 => "smallint unsigned",
			DbType.UInt32 => "int unsigned",
			DbType.UInt64 => "bigint unsigned",
			DbType.Currency => "double",
			DbType.Decimal => "double",
			DbType.Double => "double",
			DbType.Single => "float",
			DbType.VarNumeric => "double",
			DbType.Xml => "nchar(4096)",
			_ => throw new DataException(string.Format(Properties.Resources.ExpressionVisitor_DataTypeUnsupported_Message, type)),
		};

		public string GetMethodName(MethodExpression method)
		{
			if(method.Name.Equals(Functions.IsNull, StringComparison.OrdinalIgnoreCase))
				return "IFNULL";
			if(method.Name.Equals(Functions.Stuff, StringComparison.OrdinalIgnoreCase))
				return "INSERT";
			if(method.Name.Equals(Functions.Replicate, StringComparison.OrdinalIgnoreCase))
				return "REPEAT";
			if(method.Name.Equals(Functions.Substring, StringComparison.OrdinalIgnoreCase))
				return "SUBSTR";
			if(method.Name.Equals(Functions.TrimEnd, StringComparison.OrdinalIgnoreCase))
				return "RTRIM";
			if(method.Name.Equals(Functions.TrimStart, StringComparison.OrdinalIgnoreCase))
				return "LTRIM";
			if(method.Name.Equals(Functions.Random, StringComparison.OrdinalIgnoreCase))
				return "RAND";
			if(method.Name.Equals(Functions.Guid, StringComparison.OrdinalIgnoreCase))
				return "UUID";

			return method switch
			{
				AggregateExpression aggregate => GetAggregateName(aggregate.Function),
				SequenceExpression sequence => GetSequenceName(sequence),
				_ => method.Name,
			};
		}
		#endregion

		#region 私有方法
		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
		private static string GetAggregateName(DataAggregateFunction function) => function switch
		{
			DataAggregateFunction.Count => "COUNT",
			DataAggregateFunction.Sum => "SUM",
			DataAggregateFunction.Average => "AVG",
			DataAggregateFunction.Maximum => "MAX",
			DataAggregateFunction.Minimum => "MIN",
			DataAggregateFunction.Median => "PERCENTILE",
			DataAggregateFunction.Deviation => "STDDEV_SAMP",
			DataAggregateFunction.DeviationPopulation => "STDDEV_POP",
			DataAggregateFunction.Variance => "VAR_SAMP",
			DataAggregateFunction.VariancePopulation => "VAR_POP",
			_ => throw new NotSupportedException(string.Format(Properties.Resources.ExpressionVisitor_AggregateInvalid_Message, function)),
		};

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
		private static string GetSequenceName(SequenceExpression sequence) => throw new DataException(string.Format(Properties.Resources.ExpressionVisitor_SequenceUnsupported_Message, sequence.Method));
		#endregion
	}

	private class TDengineTableDefinitionVisitor : TableDefinitionVisitor
	{
		#region 单例字段
		public static readonly TDengineTableDefinitionVisitor Instance = new();
		#endregion

		#region 私有构造
		private TDengineTableDefinitionVisitor() { }
		#endregion
	}
	#endregion
}
