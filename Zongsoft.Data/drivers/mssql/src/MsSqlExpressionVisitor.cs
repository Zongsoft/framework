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

using Zongsoft.Data.Common;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.MsSql;

public class MsSqlExpressionVisitor : ExpressionVisitorBase
{
	#region 构造函数
	public MsSqlExpressionVisitor() { }
	#endregion

	#region 公共属性
	public override IExpressionDialect Dialect => MsSqlExpressionDialect.Instance;
	#endregion

	#region 重写方法
	protected override void VisitStatement(ExpressionVisitorContext context, IStatementBase statement)
	{
		switch(statement)
		{
			case TableDefinition table:
				MsSqlTableDefinitionVisitor.Instance.Visit(context, table);
				break;
			case SelectStatement select:
				MsSqlSelectStatementVisitor.Instance.Visit(context, select);
				break;
			case DeleteStatement delete:
				MsSqlDeleteStatementVisitor.Instance.Visit(context, delete);
				break;
			case InsertStatement insert:
				MsSqlInsertStatementVisitor.Instance.Visit(context, insert);
				break;
			case UpdateStatement update:
				MsSqlUpdateStatementVisitor.Instance.Visit(context, update);
				break;
			case UpsertStatement upsert:
				MsSqlUpsertStatementVisitor.Instance.Visit(context, upsert);
				break;
			case AggregateStatement aggregate:
				MsSqlAggregateStatementVisitor.Instance.Visit(context, aggregate);
				break;
			case ExistStatement exist:
				MsSqlExistStatementVisitor.Instance.Visit(context, exist);
				break;
			case ExecutionStatement execution:
				MsSqlExecutionStatementVisitor.Instance.Visit(context, execution);
				break;
			default:
				throw new DataException(string.Format(Properties.Resources.ExpressionVisitor_StatementUnsupported_Message, statement));
		}
	}

	protected override void VisitConstant(ExpressionVisitorContext context, ConstantExpression constant)
	{
		if(constant.Value is bool value)
			context.Write(value ? "1" : "0");
		else
			base.VisitConstant(context, constant);
	}

	protected override void VisitUnary(ExpressionVisitorContext context, UnaryExpression unary)
	{
		//T-SQL 的 NOT 作用于谓词。标量先转换为 bit，再取反，保留 NULL。
		if(unary.Operator == Operator.Not && IsScalar(unary.Operand))
		{
			context.Write("CONVERT(bit,1-CONVERT(bit,");
			this.OnVisit(context, unary.Operand);
			context.Write("))");
		}
		else if(unary.Operator == Operator.Not && !IsPredicate(unary.Operand) && RequiresValue(context))
			this.WriteBoolean(context, unary);
		else
			base.VisitUnary(context, unary);
	}

	//SQL Server 的逻辑表达式只能用于判断。作为列值时必须区分真、假和未知。
	protected override void VisitBinary(ExpressionVisitorContext context, BinaryExpression expression)
	{
		if(expression.Operator is not (Operator.AndAlso or Operator.OrElse) || IsPredicate(expression))
		{
			base.VisitBinary(context, expression);
			return;
		}

		//混合条件以谓词组合，作为比较或赋值的操作元时才转换为可空 bit。
		if(IsScalar(expression) || RequiresValue(context))
			this.WriteBoolean(context, expression);
		else
			this.WritePredicate(context, expression);
	}

	protected override void VisitFunction(ExpressionVisitorContext context, MethodExpression expression)
	{
		switch(expression)
		{
			case AggregateExpression { Function: DataAggregateFunction.Average, Arguments: [FieldIdentifier field] } average
				when field.Token.Property is Metadata.IDataEntitySimplexProperty property && property.Type.DbType.IsInteger():
				//SQL Server 的整数 AVG 会截去小数，先提升参数精度再由数据库聚合。
				var argument = new CastFunctionExpression(field, DataType.Decimal, 38, 10);
				base.VisitFunction(context, new AggregateExpression(average.Function, average.Distinct, argument) { Alias = average.Alias });
				return;
			case CastFunctionExpression casting:
				context.Write("CONVERT(");
				context.Write(this.Dialect.GetDataType(casting.Type, casting.Length, casting.Precision, casting.Scale));
				context.Write(",");
				VisitArgument(context, casting.Value);

				if(!string.IsNullOrWhiteSpace(casting.Style))
					context.Write("," + casting.Style);

				context.Write(")");

				if(!string.IsNullOrEmpty(casting.Alias))
					context.Write(" AS " + this.Dialect.GetAlias(casting.Alias));

				return;
			case SequenceExpression sequence:
				if(string.IsNullOrEmpty(sequence.Name))
				{
					if(sequence.Method == SequenceMethod.Current)
						context.Write("SCOPE_IDENTITY()");
					else
						throw new DataException(string.Format(Properties.Resources.ExpressionVisitor_SequenceWithoutNameUnsupported_Message, sequence.Method));

					return;
				}

				var text = sequence.Method switch
				{
					SequenceMethod.Next => "NEXT VALUE FOR " + sequence.Name,
					_ => throw new DataException(string.Format(Properties.Resources.ExpressionVisitor_SequenceWithNameUnsupported_Message, sequence.Method)),
				};

				context.Write(text);

				if(!string.IsNullOrEmpty(expression.Alias))
					context.Write(" AS " + this.Dialect.GetAlias(expression.Alias));

				return;
		}

		base.VisitFunction(context, expression);
	}
	#endregion

	#region 私有方法
	private static bool IsScalar(IExpression expression) => expression switch
	{
		UnaryExpression { Operator: Operator.Not } nested => IsScalar(nested.Operand),
		BinaryExpression { Operator: Operator.AndAlso or Operator.OrElse } logical => IsScalar(logical.Left) && IsScalar(logical.Right),
		_ => !IsPredicate(expression),
	};

	private static bool RequiresValue(ExpressionVisitorContext context) => context.Stack.Skip(1).FirstOrDefault() is BinaryExpression or MethodExpression;

	private void WriteBoolean(ExpressionVisitorContext context, IExpression expression)
	{
		context.Write("CONVERT(bit,CASE WHEN ");
		int start = context.Output.Length;
		this.WritePredicate(context, expression);
		var predicate = context.Output.ToString(start, context.Output.Length - start);
		context.Write(" THEN 1 WHEN NOT (").Write(predicate).Write(") THEN 0 END)");
	}

	private void WritePredicate(ExpressionVisitorContext context, IExpression expression)
	{
		if(expression is BinaryExpression { Operator: Operator.AndAlso or Operator.OrElse } binary)
		{
			context.Write("(");
			this.WritePredicate(context, binary.Left);
			context.Write(binary.Operator == Operator.AndAlso ? " AND " : " OR ");
			this.WritePredicate(context, binary.Right);
			context.Write(")");
		}
		else if(expression is UnaryExpression { Operator: Operator.Not } unary)
		{
			context.Write("NOT (");
			this.WritePredicate(context, unary.Operand);
			context.Write(")");
		}
		else
		{
			this.OnVisit(context, expression);
			if(!IsPredicate(expression))
				context.Write("=1");
		}
	}
	#endregion

	#region 嵌套子类
	private class MsSqlExpressionDialect : IExpressionDialect
	{
		#region 单例字段
		public static readonly MsSqlExpressionDialect Instance = new();
		#endregion

		#region 私有构造
		private MsSqlExpressionDialect() { }
		#endregion

		#region 公共属性
		public string Name => MsSqlDriver.NAME;
		#endregion

		#region 公共方法
		public string GetAlias(string alias) => $"'{alias}'";
		public string GetSymbol(Operator @operator) => null;
		public string GetIdentifier(string name) => $"[{name}]";
		public string GetIdentifier(IIdentifier identifier)
		{
			if(identifier is TableDefinition tableDefinition && tableDefinition.IsTemporary)
				return "##" + tableDefinition.Name;
			if(identifier is TableIdentifier tableIdentifier && tableIdentifier.IsTemporary)
				return "##" + tableIdentifier.Name;

			return this.GetIdentifier(identifier.Name);
		}
		public string GetIdentifier(ReturningKind kind) => kind switch
		{
			ReturningKind.Newer => "INSERTED",
			ReturningKind.Older => "DELETED",
			_ => null,
		};

		public string GetDataType(DataType type, int length, byte precision, byte scale) => type.DbType switch
		{
			DbType.AnsiString => length > 0 ? $"varchar({length})" : "varchar(MAX)",
			DbType.AnsiStringFixedLength => length > 0 ? $"char({length})" : "char(50)",
			DbType.String => length > 0 ? $"nvarchar({length})" : "nvarchar(MAX)",
			DbType.StringFixedLength => length > 0 ? $"nchar({length})" : "nchar(50)",
			DbType.Binary => length > 0 ? $"varbinary({length})" : "varbinary(MAX)",
			DbType.Boolean => "bit",
			DbType.Byte => "tinyint",
			DbType.SByte => "smallint",
			DbType.Date => "date",
			DbType.Time => "time",
			DbType.DateTime => "datetime",
			DbType.DateTime2 => "datetime2",
			DbType.DateTimeOffset => "datetimeoffset",
			DbType.Guid => "uniqueidentifier",
			DbType.Int16 => "smallint",
			DbType.Int32 => "int",
			DbType.Int64 => "bigint",
			DbType.UInt16 => "int",
			DbType.UInt32 => "bigint",
			DbType.UInt64 => "bigint",
			DbType.Currency => "money",
			DbType.Decimal => precision > 0 ? $"decimal({precision},{scale})" : "decimal",
			DbType.Double => "float",
			DbType.Single => "real",
			DbType.VarNumeric => precision > 0 ? $"numeric({precision},{scale})" : "numeric",
			DbType.Xml => "xml",
			DbType.Object when type.Name.Equals("text", StringComparison.OrdinalIgnoreCase) => "nvarchar(MAX)",
			DbType.Object => "sql_variant",
			_ => throw new DataException(string.Format(Properties.Resources.ExpressionVisitor_DataTypeUnsupported_Message, type)),
		};

		public string GetMethodName(MethodExpression method)
		{
			if(method.Name.Equals(Functions.TrimEnd, StringComparison.OrdinalIgnoreCase))
				return "RTRIM";
			if(method.Name.Equals(Functions.TrimStart, StringComparison.OrdinalIgnoreCase))
				return "LTRIM";
			if(method.Name.Equals(Functions.Random, StringComparison.OrdinalIgnoreCase))
				return "RAND";
			if(method.Name.Equals(Functions.Guid, StringComparison.OrdinalIgnoreCase))
				return "NEWID";

			return method switch
			{
				AggregateExpression aggregate => GetAggregateName(aggregate.Function),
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
			DataAggregateFunction.DeviationPopulation => "STDEVP",
			DataAggregateFunction.Variance => "VAR",
			DataAggregateFunction.VariancePopulation => "VARP",
			_ => throw new NotSupportedException(string.Format(Properties.Resources.ExpressionVisitor_AggregateInvalid_Message, function)),
		};
		#endregion
	}

	private class MsSqlTableDefinitionVisitor : TableDefinitionVisitor
	{
		#region 单例字段
		public static readonly MsSqlTableDefinitionVisitor Instance = new();
		#endregion

		#region 私有构造
		private MsSqlTableDefinitionVisitor() { }
		#endregion

		#region 重写方法
		protected override void OnVisit(ExpressionVisitorContext context, TableDefinition statement)
		{
			if(statement.IsTemporary)
				context.WriteLine($"CREATE TABLE ##{statement.Name} (");
			else
				context.WriteLine($"CREATE TABLE {statement.Name} (");

			int index = 0;

			foreach(var field in statement.Fields)
			{
				if(index++ > 0)
					context.WriteLine(",");

				context.Visit(field);
			}

			context.WriteLine(");");
		}
		#endregion
	}
	#endregion
}
