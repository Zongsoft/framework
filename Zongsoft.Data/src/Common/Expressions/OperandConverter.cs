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

using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.Common.Expressions;

public abstract class OperandConverter<TContext> where TContext : IDataAccessContext, IAliasable
{
	#region 构造函数
	protected OperandConverter() { }
	#endregion

	#region 公共方法
	public IExpression Convert(TContext context, IStatementBase statement, Operand operand) => this.Convert(context, statement, operand, out _);
	#endregion

	#region 私有方法
	private IExpression Convert(TContext context, IStatementBase statement, Operand operand, out DataType type)
	{
		type = DataType.Object;

		switch(operand)
		{
			case null:
				return null;
			case Operand.FieldOperand field:
				var column = this.GetField(context, statement, field.Name);
				type = column is FieldIdentifier { Token.Property: IDataEntitySimplexProperty property } ?
					property.Type : DataType.Get(this.GetOperandType(context, field.Name)) ?? DataType.Object;
				return column;
			case Operand.UnaryOperand unary:
				var argument = this.Convert(context, statement, unary.Operand, out var argumentType);
				return StatementExtension.GetUnaryExpression(unary.Type, argument, argumentType, out type);
			case Operand.BinaryOperand binary:
				var left = this.Convert(context, statement, binary.Left, out var leftType);
				var right = this.Convert(context, statement, binary.Right, out var rightType);
				return StatementExtension.GetBinaryExpression(binary.Type, left, leftType, right, rightType, out type);
			case Operand.FunctionOperand function:
				return StatementExtension.GetFunctionExpression(function, argument => this.Convert(context, statement, argument), out type);
			case Operand.AggregateOperand aggregate:
				return StatementExtension.GetAggregateExpression(statement, this.GetEntity(context), context.Aliaser, aggregate, true);
			case { Type: OperandType.Constant }:
				return this.GetValue(context, statement, StatementExtension.GetConstantValue(operand, out type));
			default:
				throw new DataException(string.Format(Properties.Resources.Operand_TypeUnsupported_Message, operand.GetType().FullName));
		}
	}
	#endregion

	#region 抽象方法
	protected abstract Type GetOperandType(TContext context, string name);
	protected abstract IExpression GetField(TContext context, IStatementBase statement, string name);
	protected abstract IExpression GetValue(TContext context, IStatementBase statement, object value);
	protected abstract IDataEntity GetEntity(TContext context);
	#endregion
}
