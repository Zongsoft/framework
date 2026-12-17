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

using Zongsoft.Data.Common;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Influx;

public class InfluxExpressionVisitor : ExpressionVisitorBase
{
	#region 构造函数
	public InfluxExpressionVisitor() { }
	#endregion

	#region 公共属性
	public override IExpressionDialect Dialect => InfluxExpressionDialect.Instance;
	#endregion

	#region 重写方法
	/// <summary>生成带美元符号前缀的 InfluxDB 查询参数。</summary>
	/// <param name="context">当前表达式访问上下文。</param>
	/// <param name="parameter">待输出的参数表达式。</param>
	protected override void VisitParameter(ExpressionVisitorContext context, ParameterExpression parameter) =>
		context.Write("$" + InfluxUtility.GetParameterName(parameter.Name));

	protected override void VisitStatement(ExpressionVisitorContext context, IStatementBase statement)
	{
		switch(statement)
		{
			case TableDefinition table:
				InfluxTableDefinitionVisitor.Instance.Visit(context, table);
				break;
			case SelectStatement select:
				InfluxSelectStatementVisitor.Instance.Visit(context, select);
				break;
			case DeleteStatement delete:
				InfluxDeleteStatementVisitor.Instance.Visit(context, delete);
				break;
			case InsertStatement insert:
				InfluxInsertStatementVisitor.Instance.Visit(context, insert);
				break;
			case UpdateStatement:
				throw new NotSupportedException();
			case UpsertStatement:
				throw new NotSupportedException();
			case AggregateStatement aggregate:
				InfluxAggregateStatementVisitor.Instance.Visit(context, aggregate);
				break;
			case ExistStatement exist:
				InfluxExistStatementVisitor.Instance.Visit(context, exist);
				break;
			case ExecutionStatement execution:
				InfluxExecutionStatementVisitor.Instance.Visit(context, execution);
				break;
			default:
				throw new DataException(string.Format(Properties.Resources.ExpressionVisitor_StatementUnsupported_Message, statement));
		}
	}

	protected override void VisitFunction(ExpressionVisitorContext context, MethodExpression expression)
	{
		if(expression is CastFunctionExpression casting)
		{
			context.Write("CONVERT(");
			this.OnVisit(context, casting.Value);
			context.Write(",");
			context.Write(this.Dialect.GetDataType(casting.Type, casting.Length, casting.Precision, casting.Scale));
			context.Write(")");

			return;
		}

		base.VisitFunction(context, expression);
	}
	#endregion

	#region 嵌套子类
	private class InfluxExpressionDialect : IExpressionDialect
	{
		#region 单例字段
		public static readonly InfluxExpressionDialect Instance = new();
		#endregion

		#region 私有构造
		private InfluxExpressionDialect() { }
		#endregion

		#region 公共属性
		public string Name => InfluxDriver.NAME;
		#endregion

		#region 公共方法
		public string GetAlias(string alias) => this.GetIdentifier(alias);
		public string GetSymbol(Operator @operator) => null;
		public string GetIdentifier(string name) => $"\"{name.Replace("\"", "\"\"")}\"";
		public string GetIdentifier(IIdentifier identifier) => this.GetIdentifier(identifier is FieldIdentifier field && field.IsTimestamp() ? "time" : identifier.Name);
		public string GetIdentifier(ReturningKind kind) => throw new NotSupportedException();

		public string GetDataType(DataType type, int length, byte precision, byte scale) => type.DbType switch
		{
			DbType.AnsiString => length > 0 ? $"varchar({length})" : "varchar(16382)",
			DbType.AnsiStringFixedLength => length > 0 ? $"varchar({length})" : "varchar(16382)",
			DbType.String => length > 0 ? $"nchar({length})" : "nchar(4096)",
			DbType.StringFixedLength => length > 0 ? $"nchar({length})" : "nchar(4096)",
			DbType.Binary => length > 0 ? $"varbinary({length})" : "varbinary(16382)",
			DbType.Boolean => "bool",
			DbType.Byte => "unsigned tinyint",
			DbType.SByte => "tinyint",
			DbType.Date => "timestamp",
			DbType.DateTime => "timestamp",
			DbType.DateTime2 => "timestamp",
			DbType.DateTimeOffset => "timestamp",
			DbType.Guid => "binary(16)",
			DbType.Int16 => "smallint",
			DbType.Int32 => "int",
			DbType.Int64 => "bigint",
			DbType.Time => "timestamp",
			DbType.UInt16 => "unsigned smallint",
			DbType.UInt32 => "unsigned int",
			DbType.UInt64 => "unsigned bigint",
			DbType.Currency => "double",
			DbType.Decimal => "double",
			DbType.Double => "double",
			DbType.Single => "float",
			DbType.VarNumeric => "double",
			DbType.Xml => "nchar(4096)",
			DbType.Object => type.ToString(),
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
			DataAggregateFunction.Deviation => "STDEV",
			DataAggregateFunction.DeviationPopulation => "STDEV_POP",
			DataAggregateFunction.Variance => "VARIANCE",
			DataAggregateFunction.VariancePopulation => "VAR_POP",
			_ => throw new NotSupportedException(string.Format(Properties.Resources.ExpressionVisitor_AggregateInvalid_Message, function)),
		};

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
		private static string GetSequenceName(SequenceExpression sequence) => throw new DataException(string.Format(Properties.Resources.ExpressionVisitor_SequenceUnsupported_Message, sequence.Method));
		#endregion
	}

	private class InfluxTableDefinitionVisitor : TableDefinitionVisitor
	{
		#region 单例字段
		public static readonly TableDefinitionVisitor Instance = new();
		#endregion

		#region 私有构造
		private InfluxTableDefinitionVisitor() { }
		#endregion
	}
	#endregion
}
