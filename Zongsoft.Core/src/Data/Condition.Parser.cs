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
using System.Collections.Generic;

using Zongsoft.Expressions;
using Zongsoft.Expressions.Tokenization;

namespace Zongsoft.Data;

partial class Condition
{
	private static partial class Parser
	{
		#region 静态字段
		private static readonly Lexer _lexer;
		private static readonly NumberTokenizer _number = new(true, true);
		#endregion

		#region 静态构造
		static Parser() => _lexer = CreateLexer();
		#endregion

		#region 公共方法
		public static bool TryParse(ReadOnlySpan<char> text, ConditionBehaviors behaviors, Func<Expression.Term, ConditionBehaviors> selector, out Expression result, out Expression.Error error)
		{
			Node root;
			var reader = new Reader(text);

			try
			{
				root = reader.Parse();
			}
			catch(SyntaxException)
			{
				result = null;
				error = reader.Error;
				return false;
			}

			//语法检查全部通过后再调用行为选择器，调用方的异常直接传播。
			var terms = new List<Expression.Term>();
			Describe(root, null, terms, behaviors, selector);
			result = new Expression([.. terms], parameters => Bind(root, parameters));
			error = default;
			return true;
		}
		#endregion

		#region 词法分析
		private static Lexer CreateLexer()
		{
			var lexer = new Lexer();
			lexer.Tokenizers.Insert(0, new KeywordTokenizer(true, Utility.Keywords));
			lexer.Tokenizers.Insert(0, new SymbolTokenizer("@", "#", Operand.GetSymbol(OperandType.BitwiseNot), Operand.GetSymbol(OperandType.And), Operand.GetSymbol(OperandType.Xor), "*="));
			lexer.Tokenizers.Insert(0, new QuotedIdentifier());
			return lexer;
		}

		private sealed class QuotedIdentifier : ITokenizer
		{
			public TokenResult Tokenize(ReadOnlySpan<char> text)
			{
				if(text.IsEmpty || text[0] != '`')
					return default;

				for(int i = 1; i < text.Length; i++)
				{
					if(text[i] != '`')
						continue;

					if(i + 1 < text.Length && text[i + 1] == '`')
					{
						i++;
						continue;
					}

					var name = text[1..i];

					if(name.IsWhiteSpace() || name.Contains('.'))
						break;

					return new TokenResult(i + 1, new Token(TokenType.Identifier, name.ToString().Replace("``", "`")));
				}

				throw new SyntaxException();
			}
		}
		#endregion

		#region 内部结构
		private abstract record Node;
		private sealed record Group(ConditionCombination Combination, List<Node> Items, bool Explicit = false) : Node;
		private sealed record Predicate(ConditionOperator Operator, Node Left, Node Right, int Offset, int Length) : Node
		{
			public ConditionBehaviors Behaviors { get; set; }
		}

		private sealed record Member(string Name, int Offset, int Length) : Node;
		private sealed record Parameter(string Name, int Offset, int Length, Expression.ParameterKind Kind) : Node;
		private sealed record Constant(object Value, bool Integer = false) : Node;
		private sealed record Unary(OperandType Type, Node Argument) : Node;
		private sealed record Binary(OperandType Type, Node Left, Node Right) : Node;
		private sealed record Call(string Name, Node[] Arguments) : Node;
		private sealed record Cast(Node Value, DataType Type, int Length, byte Precision, byte Scale) : Node;
		private sealed record Aggregate(DataAggregateFunction Function, Member Member, bool Distinct, Node Filter) : Node;
		private sealed record Collection(List<Node> Items) : Node;
		private sealed record Interval(Node Minimum, Node Maximum) : Node;
		#endregion

		#region 语法分析
		private ref struct Reader(ReadOnlySpan<char> text)
		{
			#region 成员字段
			private readonly ReadOnlySpan<char> _text = text;
			private TokenScanner _scanner = _lexer.GetScanner(text);
			private Token _token;
			private int _start, _length, _end, _depth;
			#endregion

			#region 公共成员
			public Expression.Error Error { get; private set; }

			public Node Parse()
			{
				this.Next();
				var result = this.ReadCondition();

				if(_token != null)
					throw this.Fail();

				return result;
			}
			#endregion

			#region 词素读取
			private readonly string Symbol => _token?.Type is TokenType.Symbol or TokenType.Keyword ? (string)_token.Value : null;

			private void Next(bool signed = true)
			{
				_end = _start + _length;

				try
				{
					_token = _scanner.Scan(out _start, out _length, signed ? _number : null);
				}
				catch(Exception ex) when(ex is SyntaxException or OverflowException or FormatException)
				{
					var span = _text[_start..];
					int length = 1;

					if(span[0] is '\'' or '"' or '`')
						length = span.Length;
					else if(char.IsAsciiDigit(span[0]) || span[0] == '-')
					{
						while(length < span.Length && (char.IsAsciiLetterOrDigit(span[length]) || span[length] == '.'))
							length++;
					}

					throw this.Fail("InvalidToken", _start, length);
				}
			}

			private SyntaxException Fail(string code = "UnexpectedToken", int offset = -1, int length = -1)
			{
				if(offset < 0)
					offset = _start;

				this.Error = new(code, offset, length < 0 ? _length : length,
					string.Format(Properties.Resources.ConditionExpression_Syntax_Message, offset, code));
				return new SyntaxException(this.Error.Message);
			}

			private bool Take(string symbol)
			{
				if(this.Symbol != symbol)
					return false;

				this.Next(symbol != ")" && symbol != "]");
				return true;
			}

			private void Require(string symbol)
			{
				if(!this.Take(symbol))
					throw this.Fail("Expected" + symbol, _start, 0);
			}

			private void Enter()
			{
				if(++_depth > 128)
					throw this.Fail("TooDeep");
			}
			#endregion

			#region 条件解析
			private Node ReadCondition()
			{
				var node = this.ReadGroup(ConditionCombination.Or);
				return node is Predicate or Group ? node : throw this.Fail("MissingOperator");
			}

			private Node ReadGroup(ConditionCombination combination)
			{
				var and = combination == ConditionCombination.And;
				var node = and ? this.ReadPredicate() : this.ReadGroup(ConditionCombination.And);
				var symbol = and ? "AND" : "OR";

				if(this.Symbol != symbol)
					return node;

				var items = new List<Node>();

				while(true)
				{
					if(node is not (Predicate or Group))
						throw this.Fail("MissingOperator");

					items.Add(node);

					if(!this.Take(symbol))
						return new Group(combination, items);

					node = and ? this.ReadPredicate() : this.ReadGroup(ConditionCombination.And);
				}
			}

			private Node ReadPredicate()
			{
				if(this.Symbol is "AND" or "OR")
				{
					var combination = this.Symbol == "AND" ? ConditionCombination.And : ConditionCombination.Or;
					this.Next();
					this.Require("(");
					this.Enter();
					var item = this.ReadCondition();
					this.Require(")");
					_depth--;
					return new Group(combination, [item], true);
				}

				int start = _start;
				var left = this.ReadOperand();

				if(left is Predicate or Group)
					return left;

				bool negative = this.Take("NOT");

				if(!Utility.TryGetOperator(negative ? "NOT " + this.Symbol : this.Symbol, out var op))
				{
					if(negative)
						throw this.Fail();

					return left;
				}

				if(left is Constant { Value: null } && !Utility.AcceptsNull(op))
					throw this.Fail("InvalidOperand", start, _end - start);

				this.Next();
				int position = _start;
				Node right;

				switch(op)
				{
					case ConditionOperator.In:
					case ConditionOperator.NotIn:
						right = this.ReadCollection();
						break;
					case ConditionOperator.Between:
						right = this.ReadRange();
						break;
					case ConditionOperator.Exists:
					case ConditionOperator.NotExists:
						if(left is not Member)
							throw this.Fail("InvalidNavigation", start, position - start);

						right = null;

						if(this.Take("("))
						{
							this.Enter();
							right = this.ReadCondition();
							this.Require(")");
							_depth--;
						}

						break;
					default:
						right = this.ReadOperand();

						if(right is Group or Predicate || right is Constant { Value: null } &&
						   !Utility.AcceptsNull(op))
							throw this.Fail("InvalidOperand", position, _end - position);

						break;
				}

				return new Predicate(op, left, right, start, _end - start);
			}

			private Node ReadCollection()
			{
				if(this.Symbol == "@")
					return this.ReadParameter(Expression.ParameterKind.Collection);

				this.Require("[");
				var items = new List<Node>();

				do
				{
					items.Add(this.ReadScalar());
				}
				while(this.Take(","));

				this.Require("]");
				return new Collection(items);
			}

			private Node ReadRange()
			{
				if(this.Symbol == "@")
					return this.ReadParameter(Expression.ParameterKind.Range);

				int start = _start;
				this.Require("(");
				var minimum = this.Take("?") ? null : this.ReadScalar();
				this.Require("~");
				var maximum = this.Take("?") ? null : this.ReadScalar();
				this.Require(")");

				var range = new Interval(minimum, maximum);

				if(!ValidBound(minimum) || !ValidBound(maximum) || minimum == null && maximum == null ||
				   minimum is Constant min && maximum is Constant max && !TryRange(range, min.Value, max.Value, out _))
					throw this.Fail("InvalidRange", start, _end - start);

				return range;

				static bool ValidBound(Node node) => node is not Constant literal || IsValidBound(literal.Value);
			}

			private Node ReadScalar()
			{
				var start = _start;
				var node = this.ReadPrimary();

				if(node is Parameter or Constant { Value: not null })
					return node;

				throw this.Fail("InvalidScalar", start, _end - start);
			}
			#endregion

			#region 符元解析
			private Node ReadOperand(int minimum = 1)
			{
				this.Enter();
				var left = this.ReadPrimary();
				var count = 0;

				while(left is not (Predicate or Group) && Operand.TryGetOperator(this.Symbol, arity: 2, out var type, out var precedence))
				{
					if(precedence < minimum)
						break;

					if(++count > 128)
						throw this.Fail("TooDeep");

					this.Next();
					left = new Binary(type, left, this.ReadArgument(precedence + 1));
				}

				_depth--;
				return left;
			}

			private Node ReadArgument(int minimum = 1)
			{
				var node = this.ReadOperand(minimum);
				return node is Predicate or Group ? throw this.Fail("InvalidOperand") : node;
			}

			private Node ReadPrimary()
			{
				if(this.Take("("))
				{
					var node = this.ReadGroup(ConditionCombination.Or);
					this.Require(")");
					return node;
				}

				if(Operand.TryGetOperator(this.Symbol, arity: 1, out var type, out var precedence))
				{
					this.Next();
					return new Unary(type, this.ReadArgument(precedence));
				}

				if(this.Symbol == "@")
					return this.ReadParameter(Expression.ParameterKind.Scalar);

				if(this.Take("#"))
					return this.ReadAggregate();

				if(this.Take("CAST"))
					return this.ReadCast();

				int start = _start;

				if(_token?.Type == TokenType.Constant)
				{
					var value = _token.Value;
					bool integer = value is int or long && char.IsAsciiDigit(_text[_start + _length - 1]);
					this.Next(false);
					return new Constant(value, integer);
				}

				bool quoted = _start < _text.Length && _text[_start] == '`';
				var name = this.ReadName();

				if(!quoted && _start == _end && _token?.Value is string literal && _token.Type == TokenType.Constant)
				{
					object value;

					try
					{
						value = Literal.Parse(name, literal);
					}
					catch(Exception ex) when(ex is ArgumentException or OverflowException or FormatException)
					{
						throw this.Fail("InvalidLiteral", start, _start + _length - start);
					}

					this.Next(false);
					return new Constant(value);
				}

				if(!quoted && this.Take("("))
				{
					var arguments = new List<Node>();

					if(this.Symbol != ")")
					{
						do
						{
							arguments.Add(this.ReadArgument());
						}
						while(this.Take(","));
					}

					this.Require(")");
					return new Call(name, arguments.ToArray());
				}

				return this.ReadMember(start, name);
			}

			private string ReadName()
			{
				if(_token?.Type != TokenType.Identifier)
					throw this.Fail("ExpectedIdentifier");

				var name = (string)_token.Value;
				this.Next(false);
				return name;
			}

			private Member ReadMember(int start, string name)
			{
				while(this.Take("."))
					name += "." + this.ReadName();

				return new Member(name, start, _end - start);
			}

			private Parameter ReadParameter(Expression.ParameterKind kind)
			{
				var start = _start;
				this.Next(false);
				var name = _text.Slice(_start, _length);

				if(_start != start + 1 || !IdentifierTokenizer.IsIdentifier(name))
					throw this.Fail("InvalidParameter");

				this.Next(false);
				return new Parameter(name.ToString(), start, _end - start, kind);
			}

			private Aggregate ReadAggregate()
			{
				if(_token?.Type != TokenType.Identifier || !Utility.TryGetAggregateFunction((string)_token.Value, out var function))
					throw this.Fail("InvalidAggregate");

				this.Next();
				this.Require("(");
				var distinct = this.Take("DISTINCT");
				var member = this.ReadAggregateMember(function == DataAggregateFunction.Count);
				var filter = this.Take("WHERE") ? this.ReadCondition() : null;
				this.Require(")");
				return new Aggregate(function, member, distinct, filter);
			}

			private Member ReadAggregateMember(bool wildcard)
			{
				if(wildcard && this.Take("*"))
					return null;

				int start = _start;
				string name = null;

				while(true)
				{
					if(_token?.Value is "*")
						throw this.Fail("InvalidAggregate");

					var part = this.ReadName();
					name = name == null ? part : name + "." + part;
					int length = _end - start;

					if(!this.Take("."))
						return new Member(name, start, length);

					//通配符参与绑定，字段引用只覆盖导航路径。
					if(wildcard && this.Take("*"))
						return new Member(name + ".*", start, length);
				}
			}

			private Cast ReadCast()
			{
				this.Require("(");
				var value = this.ReadArgument();
				this.Require("AS");

				if(_token?.Type != TokenType.Identifier || !DataType.TryGetScalar((string)_token.Value, out var type))
					throw this.Fail("InvalidType");

				this.Next();
				var length = 0;
				byte precision = 0, scale = 0;

				if(this.Take("("))
				{
					if(type == DataType.Decimal)
					{
						precision = (byte)this.ReadSize(1, byte.MaxValue);
						this.Require(",");
						scale = (byte)this.ReadSize(0, precision);
					}
					else if(Utility.SupportsLength(type))
						length = this.ReadSize(1, int.MaxValue);
					else
						throw this.Fail("InvalidType");

					this.Require(")");
				}

				this.Require(")");
				return new Cast(value, type, length, precision, scale);
			}

			private int ReadSize(int minimum, int maximum)
			{
				if(_token?.Value is not int value || value < minimum || value > maximum)
					throw this.Fail("InvalidSize");

				this.Next();
				return value;
			}
			#endregion
		}
		#endregion
	}
}
