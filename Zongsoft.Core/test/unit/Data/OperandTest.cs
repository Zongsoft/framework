using System;
using System.Collections.Generic;

namespace Zongsoft.Data.Tests;

public class OperandTest
{
	[Fact]
	public void AggregateOperand_Equality_IgnoresMemberCaseAndUsesCompatibleHashCode()
	{
		var first = new Operand.AggregateOperand(DataAggregateFunction.Count, "Identifier", distinct: true);
		var second = new Operand.AggregateOperand(DataAggregateFunction.Count, "identifier", distinct: true);
		var operands = new Dictionary<Operand.AggregateOperand, string> { [first] = "aggregate" };

		Assert.Equal(first, second);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
		Assert.Equal("aggregate", operands[second]);
	}

	[Fact]
	public void AggregateOperandHasWildcard()
	{
		Assert.True(Operand.Count().HasWildcard);
		Assert.True(Operand.Count("*").HasWildcard);
		Assert.True(Operand.Count("Details.*").HasWildcard);
		Assert.False(Operand.Count("Id").HasWildcard);
		Assert.False(Operand.Count("Details.Price", distinct: true).HasWildcard);
		Assert.False(Operand.Sum("Details.Price").HasWildcard);
	}

	[Fact]
	public void BinaryOperandEquality()
	{
		var left = Operand.Field("A");
		var right = Operand.Field("B");
		var and = left & right;
		var same = Operand.Field("a") & Operand.Field("B");
		var or = left | right;
		var xor = left ^ right;

		Assert.Equal(and, same);
		Assert.Equal(and.GetHashCode(), same.GetHashCode());
		Assert.NotEqual(and, or);
		Assert.NotEqual(and, xor);
		Assert.NotEqual(and, right & left);
		Assert.NotEqual(left + right, left - right);
		var operands = new HashSet<Operand> { and, same, or, xor };
		Assert.Equal(3, operands.Count);
		Assert.Contains(Operand.Field("A") | Operand.Field("b"), operands);
	}

	[Fact]
	public void CastFunctionEquality()
	{
		var cast = Operand.Cast("Amount", DataType.String, 32);
		var same = Operand.Cast("amount", DataType.String, 32);
		var ordinary = Operand.Function(cast.Name);
		Assert.Equal(cast, same);
		Assert.Equal(cast.GetHashCode(), same.GetHashCode());
		Assert.Equal<Operand>(cast, same);
		Assert.Equal<object>(cast, same);
		Assert.NotEqual(cast, ordinary);
		Assert.NotEqual(ordinary, cast);
		Assert.NotEqual<Operand>(ordinary, cast);
		Assert.NotEqual<object>(cast, ordinary);

		var operands = new HashSet<Operand>
		{
			cast, same, ordinary,
			Operand.Cast("Id", DataType.String, 32),
			Operand.Cast("Amount", DataType.AnsiString, 32),
			Operand.Cast("Amount", DataType.String, 64),
			Operand.Cast("Amount", DataType.String, 32, "style"),
			Operand.Cast("Amount", DataType.Decimal, 18, 2),
			Operand.Cast("Amount", DataType.Decimal, 16, 2),
			Operand.Cast("Amount", DataType.Decimal, 18, 3),
		};

		Assert.Equal(9, operands.Count);
		Assert.Contains(Operand.Cast("Amount", DataType.Decimal, 18, 2), operands);
		Assert.DoesNotContain(Operand.Cast("Id", DataType.String, 64), operands);
	}

	[Fact]
	public void UnaryAndAggregateEquality()
	{
		var a = Operand.Field("Amount");
		var b = Operand.Field("amount");
		Assert.Equal(-a, -b);
		Assert.NotEqual(-a, !b);
		Assert.Equal(Operand.Sum("Amount", filter: Condition.Equal("Id", 1)), Operand.Sum("Amount", filter: Condition.Equal("Id", 1)));
		Assert.NotEqual(Operand.Sum("Amount"), Operand.Sum("Amount", filter: Condition.Equal("Id", 1)));
	}

	[Fact]
	public void Test1()
	{
		var a = Operand.Constant(1);
		var b = (Operand)2;
		var c = (Operand)3;
		var d = (Operand)4;
		var e = (Operand)5;

		var expression = (a + b) * (c - d) / e;

		Assert.IsType<Operand.BinaryOperand>(expression);
		Assert.Equal(OperandType.Divide, expression.Type);

		var binary = (Operand.BinaryOperand)expression;
		Assert.Equal(OperandType.Constant, binary.Right.Type);
		Assert.Equal(5, ((Operand.ConstantOperand<int>)binary.Right).Value);

		Assert.IsType<Operand.BinaryOperand>(binary.Left);
		binary = (Operand.BinaryOperand)binary.Left;
		Assert.Equal(OperandType.Multiply, binary.Type);

		Assert.IsType<Operand.BinaryOperand>(binary.Left);
		var addition = (Operand.BinaryOperand)binary.Left;
		Assert.Equal(OperandType.Add, addition.Type);
		Assert.Equal(OperandType.Constant, addition.Left.Type);
		Assert.Equal(OperandType.Constant, addition.Right.Type);
		Assert.Equal(1, ((Operand.ConstantOperand<int>)addition.Left).Value);
		Assert.Equal(2, ((Operand.ConstantOperand<int>)addition.Right).Value);

		Assert.IsType<Operand.BinaryOperand>(binary.Right);
		var subtraction = (Operand.BinaryOperand)binary.Right;
		Assert.Equal(OperandType.Subtract, subtraction.Type);
		Assert.Equal(OperandType.Constant, subtraction.Left.Type);
		Assert.Equal(OperandType.Constant, subtraction.Right.Type);
		Assert.Equal(3, ((Operand.ConstantOperand<int>)subtraction.Left).Value);
		Assert.Equal(4, ((Operand.ConstantOperand<int>)subtraction.Right).Value);
	}

	[Fact]
	public void Test2()
	{
		/* 提示：算术运算符的不同优先级 */

		var a = Operand.Constant(1);
		var b = (Operand)2;
		var c = (Operand)3;
		var d = (Operand)4;
		var e = (Operand)5;

		var expression = a + b * c - d / e;

		Assert.IsType<Operand.BinaryOperand>(expression);
		Assert.Equal(OperandType.Subtract, expression.Type);
		var binary = (Operand.BinaryOperand)expression;

		Assert.IsType<Operand.BinaryOperand>(binary.Left);
		var addition = (Operand.BinaryOperand)binary.Left;
		Assert.Equal(OperandType.Constant, addition.Left.Type);
		Assert.Equal(1, ((Operand.ConstantOperand<int>)addition.Left).Value);

		Assert.IsType<Operand.BinaryOperand>(addition.Right);
		var multiply = (Operand.BinaryOperand)addition.Right;
		Assert.Equal(OperandType.Multiply, multiply.Type);
		Assert.Equal(OperandType.Constant, multiply.Left.Type);
		Assert.Equal(OperandType.Constant, multiply.Right.Type);
		Assert.Equal(2, ((Operand.ConstantOperand<int>)multiply.Left).Value);
		Assert.Equal(3, ((Operand.ConstantOperand<int>)multiply.Right).Value);

		Assert.IsType<Operand.BinaryOperand>(binary.Right);
		var divide = (Operand.BinaryOperand)binary.Right;
		Assert.Equal(OperandType.Divide, divide.Type);
		Assert.Equal(OperandType.Constant, divide.Left.Type);
		Assert.Equal(OperandType.Constant, divide.Right.Type);
		Assert.Equal(4, ((Operand.ConstantOperand<int>)divide.Left).Value);
		Assert.Equal(5, ((Operand.ConstantOperand<int>)divide.Right).Value);
	}
}
