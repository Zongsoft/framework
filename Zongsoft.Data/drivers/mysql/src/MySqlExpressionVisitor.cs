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
using System.Text;

using Zongsoft.Data.Common;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.MySql;

public class MySqlExpressionVisitor : ExpressionVisitorBase
{
	#region 构造函数
	public MySqlExpressionVisitor() { }
	#endregion

	#region 公共属性
	public override IExpressionDialect Dialect => MySqlExpressionDialect.Instance;
	#endregion

	#region 重写方法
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

		/*
		 * 注意：由于 MySQL 不支持在 Update/Delete 等写语句中的 Exists/NotExists 子句中包含上层表别名
		 * 解决该缺陷的小窍门是对其内部的子查询语句再包裹一个查询语句，可参考：
		 * https://dev.mysql.com/doc/mysql-errors/8.0/en/server-error-reference.html
		 * https://stackoverflow.com/questions/5816840/delete-i-cant-specify-target-table
		 * https://www.codeproject.com/Tips/831164/MySQL-can-t-specify-target-table-for-update-in-FRO
		 */

		context.Write("SELECT * FROM (");
		base.VisitExists(context, expression);
		context.WriteLine(") AS t_" + Zongsoft.Common.Randomizer.GenerateString());
	}

	protected override void VisitStatement(ExpressionVisitorContext context, IStatementBase statement)
	{
		switch(statement)
		{
			case TableDefinition table:
				MySqlTableDefinitionVisitor.Instance.Visit(context, table);
				break;
			case SelectStatement select:
				MySqlSelectStatementVisitor.Instance.Visit(context, select);
				break;
			case DeleteStatement delete:
				MySqlDeleteStatementVisitor.Instance.Visit(context, delete);
				break;
			case InsertStatement insert:
				MySqlInsertStatementVisitor.Instance.Visit(context, insert);
				break;
			case UpdateStatement update:
				MySqlUpdateStatementVisitor.Instance.Visit(context, update);
				break;
			case UpsertStatement upsert:
				MySqlUpsertStatementVisitor.Instance.Visit(context, upsert);
				break;
			case AggregateStatement aggregate:
				MySqlAggregateStatementVisitor.Instance.Visit(context, aggregate);
				break;
			case ExistStatement exist:
				MySqlExistStatementVisitor.Instance.Visit(context, exist);
				break;
			case ExecutionStatement execution:
				MySqlExecutionStatementVisitor.Instance.Visit(context, execution);
				break;
			default:
				throw new DataException(string.Format(Properties.Resources.ExpressionVisitor_StatementUnsupported_Message, statement));
		}
	}

	protected override void VisitFunction(ExpressionVisitorContext context, MethodExpression expression)
	{
		if(expression is CastFunctionExpression casting)
		{
			var type = casting.Type.DbType switch
			{
				DbType.SByte or DbType.Int16 or DbType.Int32 or DbType.Int64 => "signed",
				DbType.Boolean or DbType.Byte or DbType.UInt16 or DbType.UInt32 or DbType.UInt64 => "unsigned",
				DbType.AnsiString or DbType.AnsiStringFixedLength or DbType.String or DbType.StringFixedLength => casting.Length > 0 ? $"char({casting.Length})" : "char",
				DbType.Binary => casting.Length > 0 ? $"binary({casting.Length})" : "binary",
				DbType.Decimal or DbType.VarNumeric => casting.Precision > 0 ? $"decimal({casting.Precision},{casting.Scale})" : "decimal",
				DbType.Double => "double",
				DbType.Single => "float",
				_ => this.Dialect.GetDataType(casting.Type, casting.Length, casting.Precision, casting.Scale),
			};

			context.Write("CAST(");
			VisitArgument(context, casting.Value);
			context.Write($" AS {type})");

			if(!string.IsNullOrEmpty(casting.Alias))
				context.Write(" AS " + this.Dialect.GetAlias(casting.Alias));

			return;
		}

		base.VisitFunction(context, expression);
	}

	/// <summary>生成 MySQL 参数占位符，必要时为条件参数指定排序规则。</summary>
	/// <param name="context">当前表达式访问上下文。</param>
	/// <param name="parameter">待输出的参数表达式。</param>
	protected override void VisitParameter(ExpressionVisitorContext context, ParameterExpression parameter)
	{
		base.VisitParameter(context, parameter);

		//条件中的 ANSI 字符串参数含非 ASCII 字符时，指定兼容的排序规则。
		if((parameter.Type.DbType is DbType.AnsiString or DbType.AnsiStringFixedLength) &&
			parameter.Value is string text && !Ascii.IsValid(text) && context.Find<ConditionExpression>() != null)
			context.Write(" COLLATE utf8mb4_0900_ai_ci");
	}
	#endregion

	#region 嵌套子类
	private class MySqlExpressionDialect : IExpressionDialect
	{
		#region 单例字段
		public static readonly MySqlExpressionDialect Instance = new();
		#endregion

		#region 私有构造
		private MySqlExpressionDialect() { }
		#endregion

		#region 公共属性
		public string Name => MySqlDriver.NAME;
		#endregion

		#region 公共方法
		public string GetAlias(string alias) => $"'{alias}'";
		public string GetSymbol(Operator @operator) => null;
		public string GetIdentifier(string name) => $"`{name}`";
		public string GetIdentifier(IIdentifier identifier) => this.GetIdentifier(identifier.Name);
		public string GetIdentifier(ReturningKind kind) => throw new NotSupportedException();

		public string GetDataType(DataType type, int length, byte precision, byte scale) => type.DbType switch
		{
			DbType.AnsiString => length > 0 ? $"varchar({length})" : "text",
			DbType.AnsiStringFixedLength => length > 0 ? $"char({length})" : "text",
			DbType.String => length > 0 ? $"nvarchar({length})" : "text",
			DbType.StringFixedLength => length > 0 ? $"nchar({length})" : "text",
			DbType.Binary => length > 0 ? $"varbinary({length})" : "blob",
			DbType.Boolean => "tinyint(1)",
			DbType.Byte => "unsigned tinyint",
			DbType.SByte => "tinyint",
			DbType.Date => "date",
			DbType.DateTime => "datetime",
			DbType.DateTime2 => "datetime",
			DbType.DateTimeOffset => "datetime",
			DbType.Guid => "binary(16)",
			DbType.Int16 => "smallint",
			DbType.Int32 => "int",
			DbType.Int64 => "bigint",
			DbType.Time => "time",
			DbType.UInt16 => "unsigned smallint",
			DbType.UInt32 => "unsigned int",
			DbType.UInt64 => "unsigned bigint",
			DbType.Currency => precision > 0 ? $"decimal({precision},{scale})" : "decimal(12,2)",
			DbType.Decimal => $"decimal({precision},{scale})",
			DbType.Double => $"double({precision},{scale})",
			DbType.Single => $"float({precision},{scale})",
			DbType.VarNumeric => $"numeric({precision},{scale})",
			DbType.Xml => "text",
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
			DataAggregateFunction.Deviation => "STDDEV_SAMP",
			DataAggregateFunction.DeviationPopulation => "STDDEV_POP",
			DataAggregateFunction.Variance => "VAR_SAMP",
			DataAggregateFunction.VariancePopulation => "VAR_POP",
			_ => throw new NotSupportedException(string.Format(Properties.Resources.ExpressionVisitor_AggregateInvalid_Message, function)),
		};

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
		private static string GetSequenceName(SequenceExpression sequence)
		{
			if(sequence.Method != SequenceMethod.Current)
				throw new DataException(string.Format(Properties.Resources.ExpressionVisitor_SequenceUnsupported_Message, MySqlDriver.NAME, sequence.Method));

			return "LAST_INSERT_ID";
		}
		#endregion
	}

	private class MySqlTableDefinitionVisitor : TableDefinitionVisitor
	{
		#region 单例字段
		public static readonly MySqlTableDefinitionVisitor Instance = new();
		#endregion

		#region 私有构造
		private MySqlTableDefinitionVisitor() { }
		#endregion
	}
	#endregion
}
