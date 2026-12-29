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
using System.Collections.Generic;

namespace Zongsoft.Data.Common.Expressions;

public abstract class ExpressionVisitorBase : IExpressionVisitor
{
	#region 事件定义
	public event EventHandler<ExpressionEventArgs> Unrecognized;
	#endregion

	#region 构造函数
	protected ExpressionVisitorBase() { }
	#endregion

	#region 公共属性
	public abstract IExpressionDialect Dialect { get; }
	#endregion

	#region 访问方法
	public string Visit(IExpression expression) => this.Visit(expression, out _);
	internal string Visit(IExpression expression, out IEnumerable<ParameterExpression> parameters)
	{
		parameters = null;
		if(expression == null)
			return null;

		//构建访问上下文对象
		var context = this.CreateContext();

		//执行具体的访问操作
		this.OnVisit(context, expression);
		parameters = context.PositionalParameters;

		//返回访问的输出内容
		return context.Output.ToString();
	}
	#endregion

	#region 虚拟方法
	protected virtual ExpressionVisitorContext CreateContext() => new(this);

	internal protected virtual void OnVisit(ExpressionVisitorContext context, IExpression expression)
	{
		if(expression == null)
			return;

		try
		{
			context.Stack.Push(expression);

			switch(expression)
			{
				case BlockExpression block:
					this.VisitBlock(context, block);
					break;
				case TableIdentifier table:
					this.VisitTable(context, table);
					break;
				case FieldIdentifier field:
					this.VisitField(context, field);
					break;
				case FieldDefinition field:
					this.VisitField(context, field);
					break;
				case VariableIdentifier variable:
					this.VisitVariable(context, variable);
					break;
				case ParameterExpression parameter:
					this.VisitParameter(context, parameter);
					break;
				case LiteralExpression literal:
					this.VisitLiteral(context, literal);
					break;
				case CommentExpression comment:
					this.VisitComment(context, comment);
					break;
				case ConstantExpression constant:
					this.VisitConstant(context, constant);
					break;
				case UnaryExpression unary:
					this.VisitUnary(context, unary);
					break;
				case BinaryExpression binary:
					this.VisitBinary(context, binary);
					break;
				case RangeExpression range:
					this.VisitRange(context, range);
					break;
				case MethodExpression method:
					this.VisitMethod(context, method);
					break;
				case ConditionExpression condition:
					this.VisitCondition(context, condition);
					break;
				case CommonTableExpression cte:
					this.VisitCommonTableExpression(context, cte);
					break;
				case IEnumerable<IExpression> expressions:
					this.VisitExpressions(context, expressions);
					break;
				case IStatementBase statement:
					this.VisitStatement(context, statement);
					break;
				default:
					this.OnUnrecognized(context);
					break;
			}
		}
		finally
		{
			context.Stack.Pop();
		}
	}

	protected virtual void VisitBlock(ExpressionVisitorContext context, BlockExpression block)
	{
		if(block.Count == 0)
			return;

		int index = 0;

		foreach(var item in block)
		{
			//添加分割符以区隔各块元素
			if(index++ > 0 && block.Delimiter != BlockExpressionDelimiter.None)
				context.Write(this.GetDelimiter(block.Delimiter));

			this.OnVisit(context, item);
		}
	}

	protected virtual void VisitTable(ExpressionVisitorContext context, TableIdentifier table)
	{
		context.Write(this.GetIdentifier(table));

		if(!string.IsNullOrEmpty(table.Alias) && !string.Equals(table.Name, table.Alias))
			context.Write($" AS {table.Alias}");
	}

	protected virtual void VisitField(ExpressionVisitorContext context, FieldIdentifier field)
	{
		var alias = field.Table?.Alias;

		if(field.Table is IStatementBase statement && !string.IsNullOrEmpty(statement.Table.Alias))
			alias = statement.Table.Alias;

		if(field.Table == null || string.IsNullOrEmpty(alias))
			context.Write(this.GetIdentifier(field));
		else
			context.Write(alias + "." + this.GetIdentifier(field));

		if(!string.IsNullOrEmpty(field.Alias) && context.Stack.Skip(1).FirstOrDefault() is not (BinaryExpression or MethodExpression or RangeExpression))
			context.Write(" AS " + this.GetAlias(field.Alias));
	}

	protected virtual void VisitField(ExpressionVisitorContext context, FieldDefinition field)
	{
		context.Write($"{field.Name} {this.Dialect.GetDataType(field.Type, field.Length, field.Precision, field.Scale)}");

		if(field.Nullable)
			context.Write(" NULL");
		else
			context.Write(" NOT NULL");
	}

	protected virtual void VisitVariable(ExpressionVisitorContext context, VariableIdentifier variable)
	{
		if(variable.IsGlobal)
			context.Write($"@@{variable.Name}");
		else
			context.Write($"@{variable.Name}");
	}

	protected virtual void VisitParameter(ExpressionVisitorContext context, ParameterExpression parameter)
	{
		context.Write($"@{parameter.Name}");
	}

	protected virtual void VisitLiteral(ExpressionVisitorContext context, LiteralExpression literal)
	{
		//输出字面量文本
		if(!string.IsNullOrEmpty(literal.Text))
			context.Write(literal.Text);
	}

	protected virtual void VisitComment(ExpressionVisitorContext context, CommentExpression comment)
	{
		//输出注释文本
		if(!string.IsNullOrEmpty(comment.Text))
			context.Write("/* " + comment.Text + " */");
	}

	protected virtual void VisitConstant(ExpressionVisitorContext context, ConstantExpression constant)
	{
		if(constant.Value == null)
		{
			context.Write("NULL");
			return;
		}

		if(constant.ValueType == typeof(bool) || Zongsoft.Common.TypeExtension.IsNumeric(constant.ValueType))
			context.Write(constant.Value.ToString());
		else
			context.Write("'" + constant.Value.ToString() + "'");
	}

	protected virtual void VisitUnary(ExpressionVisitorContext context, UnaryExpression unary)
	{
		switch(unary.Operator)
		{
			case Operator.Not:
			case Operator.BitwiseNot:
			case Operator.Negate:
			case Operator.Exists:
			case Operator.NotExists:
				context.Write(this.GetSymbol(unary.Operator));
				break;
		}

		//只有常量和标记表达式才不需要加小括号
		bool parenthesisRequired = !(unary.Operand is ConstantExpression || unary.Operand is IIdentifier);

		if(parenthesisRequired)
			context.Write("(");

		if(unary.Operator == Operator.Exists || unary.Operator == Operator.NotExists)
			this.VisitExists(context, unary.Operand);
		else
			this.OnVisit(context, unary.Operand);

		if(parenthesisRequired)
			context.Write(")");
	}

	protected virtual void VisitExists(ExpressionVisitorContext context, IExpression expression)
	{
		this.OnVisit(context, expression);
	}

	protected virtual void VisitBinary(ExpressionVisitorContext context, BinaryExpression expression)
	{
		//值表达式(右元)是否需要括号包裹
		var parenthesisRequired = expression.Right is IStatementBase or UnaryExpression;

		switch(expression.Operator)
		{
			case Operator.Equal:
				if(Expression.IsNull(expression.Right))
					expression.Operator = Operator.Is;
				break;
			case Operator.NotEqual:
				if(Expression.IsNull(expression.Right))
					expression.Operator = Operator.NotIs;
				break;

			case Operator.All:
			case Operator.Any:
			case Operator.In:
			case Operator.NotIn:
			case Operator.Exists:
			case Operator.NotExists:
				parenthesisRequired = true;
				break;
		}

		var groupLeft = expression.Left is IStatementBase or UnaryExpression { Operator: Operator.Not or Operator.BitwiseNot } ||
			expression.Left is BinaryExpression left && RequiresGrouping(expression.Operator, left.Operator, false);

		if(groupLeft)
			context.Write("(");

		this.OnVisit(context, expression.Left);

		if(groupLeft)
			context.Write(")");

		context.Write(this.GetSymbol(expression.Operator));

		if(!parenthesisRequired && expression.Right is BinaryExpression right)
			parenthesisRequired = RequiresGrouping(expression.Operator, right.Operator, true);

		if(parenthesisRequired)
			context.Write("(");

		this.OnVisit(context, expression.Right);

		if(parenthesisRequired)
			context.Write(")");

		static bool RequiresGrouping(Operator parent, Operator child, bool right)
		{
			//SQL 中逻辑运算的优先级低于比较运算，各方言的位运算优先级也不相同。
			if(parent != child && (child is Operator.AndAlso or Operator.OrElse || parent is Operator.And or Operator.Or or Operator.Xor))
				return true;

			return child.GetPrecedence() < parent.GetPrecedence() || right && child.GetPrecedence() == parent.GetPrecedence();
		}
	}

	protected virtual void VisitRange(ExpressionVisitorContext context, RangeExpression expression)
	{
		this.OnVisit(context, expression.Minimum);
		context.Write(" AND ");
		this.OnVisit(context, expression.Maximum);
	}

	protected virtual void VisitMethod(ExpressionVisitorContext context, MethodExpression expression)
	{
		switch(expression.MethodType)
		{
			case MethodType.Function:
				this.VisitFunction(context, expression);
				break;
			case MethodType.Procedure:
				this.VisitProcedure(context, expression);
				break;
		}
	}

	protected virtual void VisitFunction(ExpressionVisitorContext context, MethodExpression expression)
	{
		if(expression is CastFunctionExpression casting)
		{
			context.Write("CAST(");
			VisitArgument(context, casting.Value);
			context.Write(" AS ");
			context.Write(this.Dialect.GetDataType(casting.Type, casting.Length, casting.Precision, casting.Scale));
		}
		else
		{
			context.Write(this.Dialect.GetMethodName(expression));
			context.Write("(");

			if(expression.HasArguments)
			{
				if(expression is AggregateExpression { Distinct: true })
					context.Write("DISTINCT ");

				for(int i = 0; i < expression.Arguments.Count; i++)
				{
					if(i > 0)
						context.Write(",");

					VisitArgument(context, expression.Arguments[i]);
				}
			}
		}

		context.Write(")");

		if(!string.IsNullOrEmpty(expression.Alias))
			context.Write(" AS " + this.GetAlias(expression.Alias));
	}

	protected virtual void VisitProcedure(ExpressionVisitorContext context, MethodExpression expression)
	{
		context.Write("CALL ");
		context.Write(expression.Name);
		context.Write("(");

		if(expression.Arguments != null)
		{
			var index = 0;

			foreach(var argument in expression.Arguments)
			{
				if(index++ > 0)
					context.Write(",");

				var parenthesized = argument != null && typeof(IStatementBase).IsAssignableFrom(argument.GetType());

				if(parenthesized)
					context.Write("(");

				this.OnVisit(context, argument);

				if(parenthesized)
					context.Write(")");
			}
		}

		context.Write(")");
	}

	protected virtual void VisitCondition(ExpressionVisitorContext context, ConditionExpression condition)
	{
		if(condition == null || condition.Count == 0)
			return;

		int index = 0;
		var combination = condition.Combination == ConditionCombination.And ? Operator.AndAlso : Operator.OrElse;

		if(condition.Count > 1 && context.Counter.Indent())
			context.Write("(");

		foreach(var item in condition)
		{
			if(index++ > 0)
				context.Write(this.GetSymbol(combination));

			this.OnVisit(context, item);
		}

		if(condition.Count > 1 && context.Counter.Dedent())
			context.Write(")");
	}

	protected virtual void VisitExpressions(ExpressionVisitorContext context, IEnumerable<IExpression> expressions)
	{
		int index = 0;

		foreach(var expression in expressions)
		{
			if(index++ > 0)
				context.Write(",");

			this.OnVisit(context, expression);
		}
	}

	protected virtual void VisitCommonTableExpression(ExpressionVisitorContext context, CommonTableExpression expression)
	{
		context.Write(expression.Name);

		if(expression.Recursive)
			context.Write(" RECURSIVE");

		if(expression.Columns.Count > 0)
		{
			context.Write(" (");

			int index = 0;
			foreach(var column in expression.Columns)
			{
				if(index++ > 0)
					context.Write(',');

				context.Write(column);
			}

			context.Write(')');
		}

		context.WriteLine(" AS (");
		this.OnVisit(context, expression.Statement);
		context.WriteLine(")");
	}

	protected abstract void VisitStatement(ExpressionVisitorContext context, IStatementBase statement);

	protected virtual string GetDelimiter(BlockExpressionDelimiter delimiter)
	{
		return delimiter switch
		{
			BlockExpressionDelimiter.Space => " ",
			BlockExpressionDelimiter.Break => "\n",
			BlockExpressionDelimiter.Terminator => ";",
			_ => string.Empty,
		};
	}
	#endregion

	#region 辅助方法
	/// <summary>访问函数参数，标量子查询使用括号包裹。</summary>
	/// <param name="context">指定的表达式访问上下文。</param>
	/// <param name="argument">待访问的函数参数。</param>
	protected static void VisitArgument(ExpressionVisitorContext context, IExpression argument)
	{
		if(argument is IStatementBase)
			context.Write('(');

		context.Visit(argument);

		if(argument is IStatementBase)
			context.Write(')');
	}

	/// <summary>判断指定的表达式是否为谓词，逻辑组合要求两侧均为谓词。</summary>
	/// <param name="expression">待判断的表达式。</param>
	/// <returns>如果指定的表达式是谓词则返回真，否则返回假。</returns>
	protected static bool IsPredicate(IExpression expression) => expression switch
	{
		ConditionExpression => true,
		UnaryExpression { Operator: Operator.Not } nested => IsPredicate(nested.Operand),
		UnaryExpression unary => unary.Operator is Operator.Exists or Operator.NotExists,
		BinaryExpression { Operator: Operator.AndAlso or Operator.OrElse } logical => IsPredicate(logical.Left) && IsPredicate(logical.Right),
		BinaryExpression binary => binary.Operator is Operator.Between or
			Operator.In or Operator.NotIn or Operator.Like or Operator.Is or Operator.NotIs or Operator.Equal or Operator.NotEqual or
			Operator.LessThan or Operator.LessThanOrEqual or Operator.GreaterThan or Operator.GreaterThanOrEqual,
		_ => false,
	};

	/// <summary>写入位置参数占位符，并按出现顺序登记对应的参数。</summary>
	/// <param name="context">指定的表达式访问上下文。</param>
	/// <param name="parameter">指定的参数表达式，每次引用均单独登记。</param>
	protected static void WritePositionalParameter(ExpressionVisitorContext context, ParameterExpression parameter)
	{
		(context.PositionalParameters ??= new()).Add(parameter);
		context.Write('?');
	}
	#endregion

	#region 事件激发
	protected virtual void OnUnrecognized(ExpressionVisitorContext context)
	{
		var unrecognized = this.Unrecognized;

		if(unrecognized == null)
			return;

		var args = new ExpressionEventArgs(context.Output, context.Expression);
		unrecognized(this, args);
	}
	#endregion

	#region 私有方法
	[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
	private string GetSymbol(Operator @operator)
	{
		var space = " ";

		switch(@operator)
		{
			case Operator.Assign:
			case Operator.BitwiseNot:
			case Operator.Negate:
			case Operator.Plus:
			case Operator.Add:
			case Operator.Subtract:
			case Operator.Multiply:
			case Operator.Divide:
			case Operator.Modulo:
			case Operator.Equal:
			case Operator.NotEqual:
			case Operator.GreaterThan:
			case Operator.GreaterThanOrEqual:
			case Operator.LessThan:
			case Operator.LessThanOrEqual:
				space = string.Empty;
				break;
		}

		return space + (this.Dialect.GetSymbol(@operator) ?? NormalDialect.Instance.GetSymbol(@operator)) + space;
	}

	[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
	private string GetIdentifier(IIdentifier identifier) => this.Dialect.GetIdentifier(identifier);

	[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
	private string GetAlias(string alias) => this.Dialect.GetAlias(alias);
	#endregion

	#region 嵌套子类
	private class NormalDialect : IExpressionDialect
	{
		#region 单例字段
		public static readonly NormalDialect Instance = new();
		#endregion

		#region 私有构造
		private NormalDialect() { }
		#endregion

		#region 公共属性
		public string Name => string.Empty;
		#endregion

		#region 公共方法
		public string GetDataType(DataType type, int length, byte precision, byte scale) => type.DbType switch
		{
			DbType.AnsiString => length > 0 ? $"varchar({length})" : "text",
			DbType.AnsiStringFixedLength => length > 0 ? $"char({length})" : "char(MAX)",
			DbType.String => length > 0 ? $"nvarchar({length})" : "text",
			DbType.StringFixedLength => length > 0 ? $"nchar({length})" : "nchar(MAX)",
			DbType.Binary => length > 0 ? $"varbinary({length})" : "blob",
			DbType.Boolean => "bool",
			DbType.Byte => "unsigned tinyint",
			DbType.SByte => "tinyint",
			DbType.Date => "date",
			DbType.DateTime => "datetime",
			DbType.DateTime2 => "datetime2",
			DbType.DateTimeOffset => "datetime",
			DbType.Guid => "guid",
			DbType.Int16 => "smallint",
			DbType.Int32 => "int",
			DbType.Int64 => "bigint",
			DbType.Time => "time",
			DbType.UInt16 => "unsigned smallint",
			DbType.UInt32 => "unsigned int",
			DbType.UInt64 => "unsigned bigint",
			DbType.Currency => "currency",
			DbType.Decimal => $"decimal({precision},{scale})",
			DbType.Double => $"double({precision},{scale})",
			DbType.Single => $"float({precision},{scale})",
			DbType.VarNumeric => $"numeric({precision},{scale})",
			DbType.Xml => "xml",
			DbType.Object => type.ToString(),
			_ => throw new DataException(string.Format(Properties.Resources.DataType_Unsupported_Message, type)),
		};

		public string GetSymbol(Operator @operator) => @operator switch
		{
			Operator.Plus => "+",
			Operator.Negate => "-",
			Operator.BitwiseNot => "~",
			Operator.Add => "+",
			Operator.Subtract => "-",
			Operator.Multiply => "*",
			Operator.Divide => "/",
			Operator.Modulo => "%",
			Operator.Assign => "=",
			Operator.And => "&",
			Operator.Or => "|",
			Operator.Xor => "^",
			Operator.Not => "NOT",
			Operator.AndAlso => "AND",
			Operator.OrElse => "OR",
			Operator.All => "ALL",
			Operator.Any => "ANY",
			Operator.Between => "BETWEEN",
			Operator.Exists => "EXISTS",
			Operator.NotExists => "NOT EXISTS",
			Operator.In => "IN",
			Operator.NotIn => "NOT IN",
			Operator.Like => "LIKE",
			Operator.Is => "IS",
			Operator.NotIs => "IS NOT",
			Operator.Equal => "=",
			Operator.NotEqual => "!=",
			Operator.LessThan => "<",
			Operator.LessThanOrEqual => "<=",
			Operator.GreaterThan => ">",
			Operator.GreaterThanOrEqual => ">=",
			_ => throw new DataException(string.Format(Properties.Resources.Operator_Unsupported_Message, @operator)),
		};

		public string GetAlias(string alias) => $"'{alias}'";
		public string GetIdentifier(string name) => name;
		public string GetIdentifier(IIdentifier identifier) => this.GetIdentifier(identifier.Name);
		public string GetIdentifier(ReturningKind kind) => kind switch
		{
			ReturningKind.Newer => "new",
			ReturningKind.Older => "old",
			_ => null,
		};

		public string GetMethodName(MethodExpression method) => method switch
		{
			AggregateExpression aggregate => aggregate.Function.ToString(),
			SequenceExpression sequence => sequence.Method.ToString(),
			_ => method.Name,
		};
		#endregion
	}
	#endregion
}
