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

namespace Zongsoft.Data;

/// <summary>表示操作元的基类。</summary>
public abstract class Operand : IFormattable
{
	#region 静态字段
	private static readonly (OperandType Type, string Symbol, int Arity, int Precedence)[] _operators =
	[
		(OperandType.Add, "+", 2, 4),
		(OperandType.Subtract, "-", 2, 4),
		(OperandType.Multiply, "*", 2, 5),
		(OperandType.Divide, "/", 2, 5),
		(OperandType.Modulo, "%", 2, 5),
		(OperandType.And, "&", 2, 3),
		(OperandType.Or, "|", 2, 1),
		(OperandType.Xor, "^", 2, 2),
		(OperandType.Negate, "-", 1, 6),
		(OperandType.Not, "!", 1, 6),
		(OperandType.BitwiseNot, "~", 1, 6),
	];
	#endregion

	#region 构造函数
	protected Operand(OperandType type) => this.Type = type;
	#endregion

	#region 公共属性
	public OperandType Type { get; }

	/// <summary>使用 X 格式生成可解析的条件表达式。</summary>
	/// <param name="format">格式说明符。</param>
	/// <returns>格式化后的文本。</returns>
	public string ToString(string format) => this.ToString(format, null);
	public string ToString(string format, IFormatProvider provider) => Condition.Formatter.Format(this, format);
	#endregion

	#region 静态方法
	public static string GetSymbol(OperandType type) => GetOperator(type).Symbol;
	internal static (string Symbol, int Arity, int Precedence) GetOperator(OperandType type)
	{
		foreach(var item in _operators)
		{
			if(item.Type == type)
				return (item.Symbol, item.Arity, item.Precedence);
		}

		return (string.Empty, 0, 0);
	}

	internal static bool TryGetOperator(string symbol, int arity, out OperandType type, out int precedence)
	{
		foreach(var item in _operators)
		{
			if(item.Arity == arity && item.Symbol == symbol)
			{
				type = item.Type;
				precedence = item.Precedence;
				return true;
			}
		}

		type = default;
		precedence = 0;
		return false;
	}

	public static FieldOperand Field(string name) => new(name);
	public static ConstantOperand<T> Constant<T>(T value) => new(value);
	public static FunctionOperand Function(string name, params Operand[] arguments) => new(name, arguments);
	public static AggregateOperand Aggregate(DataAggregateFunction aggregate, string member, bool distinct = false) => new(aggregate, member, null, distinct);
	public static AggregateOperand Aggregate(DataAggregateFunction aggregate, string member, ICondition filter, bool distinct = false) => new(aggregate, member, filter, distinct);
	#endregion

	#region 聚合运元
	public static AggregateOperand Count(ICondition filter = null, bool distinct = false) => new(DataAggregateFunction.Count, null, filter, distinct);
	public static AggregateOperand Count(string member, bool distinct = false) => new(DataAggregateFunction.Count, member, null, distinct);
	public static AggregateOperand Count(string member, ICondition filter, bool distinct = false) => new(DataAggregateFunction.Count, member, filter, distinct);
	public static AggregateOperand Sum(string member, bool distinct = false) => new(DataAggregateFunction.Sum, member, null, distinct);
	public static AggregateOperand Sum(string member, ICondition filter, bool distinct = false) => new(DataAggregateFunction.Sum, member, filter, distinct);
	public static FunctionOperand Sum<T>(string member, T defaultValue, bool distinct = false) => IsNull(new AggregateOperand(DataAggregateFunction.Sum, member, null, distinct), Constant(defaultValue));
	public static FunctionOperand Sum<T>(string member, T defaultValue, ICondition filter, bool distinct = false) => IsNull(new AggregateOperand(DataAggregateFunction.Sum, member, filter, distinct), Constant(defaultValue));
	public static AggregateOperand Average(string member, bool distinct = false) => new(DataAggregateFunction.Average, member, null, distinct);
	public static AggregateOperand Average(string member, ICondition filter, bool distinct = false) => new(DataAggregateFunction.Average, member, filter, distinct);
	public static FunctionOperand Average<T>(string member, T defaultValue, bool distinct = false) => IsNull(new AggregateOperand(DataAggregateFunction.Average, member, null, distinct), Constant(defaultValue));
	public static FunctionOperand Average<T>(string member, T defaultValue, ICondition filter, bool distinct = false) => IsNull(new AggregateOperand(DataAggregateFunction.Average, member, filter, distinct), Constant(defaultValue));
	public static AggregateOperand Median(string member, bool distinct = false) => new(DataAggregateFunction.Median, member, null, distinct);
	public static AggregateOperand Median(string member, ICondition filter, bool distinct = false) => new(DataAggregateFunction.Median, member, filter, distinct);
	public static FunctionOperand Median<T>(string member, T defaultValue, bool distinct = false) => IsNull(new AggregateOperand(DataAggregateFunction.Median, member, null, distinct), Constant(defaultValue));
	public static FunctionOperand Median<T>(string member, T defaultValue, ICondition filter, bool distinct = false) => IsNull(new AggregateOperand(DataAggregateFunction.Median, member, filter, distinct), Constant(defaultValue));
	public static AggregateOperand Maximum(string member, bool distinct = false) => new(DataAggregateFunction.Maximum, member, null, distinct);
	public static AggregateOperand Maximum(string member, ICondition filter, bool distinct = false) => new(DataAggregateFunction.Maximum, member, filter, distinct);
	public static FunctionOperand Maximum<T>(string member, T defaultValue, bool distinct = false) => IsNull(new AggregateOperand(DataAggregateFunction.Maximum, member, null, distinct), Constant(defaultValue));
	public static FunctionOperand Maximum<T>(string member, T defaultValue, ICondition filter, bool distinct = false) => IsNull(new AggregateOperand(DataAggregateFunction.Maximum, member, filter, distinct), Constant(defaultValue));
	public static AggregateOperand Minimum(string member, bool distinct = false) => new(DataAggregateFunction.Minimum, member, null, distinct);
	public static AggregateOperand Minimum(string member, ICondition filter, bool distinct = false) => new(DataAggregateFunction.Minimum, member, filter, distinct);
	public static FunctionOperand Minimum<T>(string member, T defaultValue, bool distinct = false) => IsNull(new AggregateOperand(DataAggregateFunction.Minimum, member, null, distinct), Constant(defaultValue));
	public static FunctionOperand Minimum<T>(string member, T defaultValue, ICondition filter, bool distinct = false) => IsNull(new AggregateOperand(DataAggregateFunction.Minimum, member, filter, distinct), Constant(defaultValue));
	public static AggregateOperand Deviation(string member, bool distinct = false) => new(DataAggregateFunction.Deviation, member, null, distinct);
	public static AggregateOperand Deviation(string member, ICondition filter, bool distinct = false) => new(DataAggregateFunction.Deviation, member, filter, distinct);
	public static FunctionOperand Deviation<T>(string member, T defaultValue, bool distinct = false) => IsNull(new AggregateOperand(DataAggregateFunction.Deviation, member, null, distinct), Constant(defaultValue));
	public static FunctionOperand Deviation<T>(string member, T defaultValue, ICondition filter, bool distinct = false) => IsNull(new AggregateOperand(DataAggregateFunction.Deviation, member, filter, distinct), Constant(defaultValue));
	public static AggregateOperand DeviationPopulation(string member, bool distinct = false) => new(DataAggregateFunction.DeviationPopulation, member, null, distinct);
	public static AggregateOperand DeviationPopulation(string member, ICondition filter, bool distinct = false) => new(DataAggregateFunction.DeviationPopulation, member, filter, distinct);
	public static FunctionOperand DeviationPopulation<T>(string member, T defaultValue, bool distinct = false) => IsNull(new AggregateOperand(DataAggregateFunction.DeviationPopulation, member, null, distinct), Constant(defaultValue));
	public static FunctionOperand DeviationPopulation<T>(string member, T defaultValue, ICondition filter, bool distinct = false) => IsNull(new AggregateOperand(DataAggregateFunction.DeviationPopulation, member, filter, distinct), Constant(defaultValue));
	public static AggregateOperand Variance(string member, bool distinct = false) => new(DataAggregateFunction.Variance, member, null, distinct);
	public static AggregateOperand Variance(string member, ICondition filter, bool distinct = false) => new(DataAggregateFunction.Variance, member, filter, distinct);
	public static FunctionOperand Variance<T>(string member, T defaultValue, bool distinct = false) => IsNull(new AggregateOperand(DataAggregateFunction.Variance, member, null, distinct), Constant(defaultValue));
	public static FunctionOperand Variance<T>(string member, T defaultValue, ICondition filter, bool distinct = false) => IsNull(new AggregateOperand(DataAggregateFunction.Variance, member, filter, distinct), Constant(defaultValue));
	public static AggregateOperand VariancePopulation(string member, bool distinct = false) => new(DataAggregateFunction.VariancePopulation, member, null, distinct);
	public static AggregateOperand VariancePopulation(string member, ICondition filter, bool distinct = false) => new(DataAggregateFunction.VariancePopulation, member, filter, distinct);
	public static FunctionOperand VariancePopulation<T>(string member, T defaultValue, bool distinct = false) => IsNull(new AggregateOperand(DataAggregateFunction.VariancePopulation, member, null, distinct), Constant(defaultValue));
	public static FunctionOperand VariancePopulation<T>(string member, T defaultValue, ICondition filter, bool distinct = false) => IsNull(new AggregateOperand(DataAggregateFunction.VariancePopulation, member, filter, distinct), Constant(defaultValue));
	#endregion

	#region 函数运元
	public static FunctionOperand Cast(string field, DataType type, string style = null) => Cast(Field(field), type, style);
	public static FunctionOperand Cast(string field, DataType type, int length, string style = null) => Cast(Field(field), type, length, style);
	public static FunctionOperand Cast(string field, DataType type, byte precision, byte scale, string style = null) => Cast(Field(field), type, precision, scale, style);
	public static FunctionOperand Cast(Operand operand, DataType type, string style = null) => new FunctionOperand.CastFunction(operand, type, 0, style);
	public static FunctionOperand Cast(Operand operand, DataType type, int length, string style = null) => new FunctionOperand.CastFunction(operand, type, length, style);
	public static FunctionOperand Cast(Operand operand, DataType type, byte precision, byte scale, string style = null) => new FunctionOperand.CastFunction(operand, type, precision, scale, style);

	public static FunctionOperand IsNull(string field, Operand replacement = null) => IsNull(Field(field), replacement);
	public static FunctionOperand IsNull(Operand operand, Operand replacement = null) => replacement == null ?
		new FunctionOperand(Functions.IsNull, operand) :
		new FunctionOperand(Functions.IsNull, operand, replacement);

	public static FunctionOperand IsDate(string field) => IsDate(Field(field));
	public static FunctionOperand IsDate(Operand operand) => new(Functions.IsDate, operand);

	public static FunctionOperand IsNumeric(string field) => IsNumeric(Field(field));
	public static FunctionOperand IsNumeric(Operand operand) => new(Functions.IsNumeric, operand);

	public static FunctionOperand Choose(int index, params Operand[] values) => Choose((Operand)Constant(index), values);
	public static FunctionOperand Choose(string field, params Operand[] values) => Choose(Field(field), values);
	public static FunctionOperand Choose(Operand operand, params Operand[] values) => values == null || values.Length == 0 ?
		new FunctionOperand(Functions.Choose, operand) :
		new FunctionOperand(Functions.Choose, [.. values.Prepend(operand)]);

	public static FunctionOperand Coalesce(string field, params Operand[] values) => Coalesce(Field(field), values);
	public static FunctionOperand Coalesce(Operand operand, params Operand[] values) => values == null || values.Length == 0 ?
		new FunctionOperand(Functions.Coalesce, operand) :
		new FunctionOperand(Functions.Coalesce, [.. values.Prepend(operand)]);

	public static FunctionOperand Greatest(params Operand[] arguments) => arguments == null || arguments.Length == 0 ? throw new ArgumentNullException(nameof(arguments)) : new FunctionOperand(Functions.Greatest, arguments);
	public static FunctionOperand Least(params Operand[] arguments) => arguments == null || arguments.Length == 0 ? throw new ArgumentNullException(nameof(arguments)) : new FunctionOperand(Functions.Least, arguments);
	#endregion

	#region 符号重写
	public static Operand operator !(Operand operand) => new UnaryOperand(OperandType.Not, operand);
	public static Operand operator ~(Operand operand) => new UnaryOperand(OperandType.BitwiseNot, operand);
	public static Operand operator -(Operand operand) => new UnaryOperand(OperandType.Negate, operand);

	public static Operand operator +(Operand a, Operand b) => new BinaryOperand(OperandType.Add, a, b);
	public static Operand operator -(Operand a, Operand b) => new BinaryOperand(OperandType.Subtract, a, b);
	public static Operand operator *(Operand a, Operand b) => new BinaryOperand(OperandType.Multiply, a, b);
	public static Operand operator /(Operand a, Operand b) => new BinaryOperand(OperandType.Divide, a, b);
	public static Operand operator %(Operand a, Operand b) => new BinaryOperand(OperandType.Modulo, a, b);
	public static Operand operator &(Operand a, Operand b) => new BinaryOperand(OperandType.And, a, b);
	public static Operand operator |(Operand a, Operand b) => new BinaryOperand(OperandType.Or, a, b);
	public static Operand operator ^(Operand a, Operand b) => new BinaryOperand(OperandType.Xor, a, b);
	#endregion

	#region 类型转化
	public static implicit operator Operand(byte value) => Constant(value);
	public static implicit operator Operand(sbyte value) => Constant(value);
	public static implicit operator Operand(short value) => Constant(value);
	public static implicit operator Operand(ushort value) => Constant(value);
	public static implicit operator Operand(int value) => Constant(value);
	public static implicit operator Operand(uint value) => Constant(value);
	public static implicit operator Operand(long value) => Constant(value);
	public static implicit operator Operand(ulong value) => Constant(value);
	public static implicit operator Operand(float value) => Constant(value);
	public static implicit operator Operand(double value) => Constant(value);
	public static implicit operator Operand(decimal value) => Constant(value);
	public static implicit operator Operand(bool value) => Constant(value);
	public static implicit operator Operand(char value) => Constant(value);
	public static implicit operator Operand(string value) => Constant(value);
	public static implicit operator Operand(DateTime value) => Constant(value);
	public static implicit operator Operand(DateTimeOffset value) => Constant(value);
	public static implicit operator Operand(Guid value) => Constant(value);
	#endregion

	#region 嵌套子类
	public class BinaryOperand : Operand, IEquatable<Operand>, IEquatable<BinaryOperand>
	{
		#region 构造函数
		public BinaryOperand(OperandType type, Operand left, Operand right) : base(type)
		{
			this.Left = left;
			this.Right = right;
		}
		#endregion

		#region 公共属性
		public Operand Left { get; }
		public Operand Right { get; }
		#endregion

		#region 重写方法
		public bool Equals(BinaryOperand other) => other is not null && this.Type == other.Type &&
			object.Equals(this.Left, other.Left) && object.Equals(this.Right, other.Right);

		public bool Equals(Operand other) => other is BinaryOperand binary && this.Equals(binary);
		public override bool Equals(object obj) => obj is BinaryOperand other && this.Equals(other);
		public override int GetHashCode() => HashCode.Combine(this.Type, this.Left, this.Right);
		public override string ToString() => $"{this.Left} {GetSymbol(this.Type)} {this.Right}";
		#endregion
	}

	public class UnaryOperand : Operand, IEquatable<Operand>, IEquatable<UnaryOperand>
	{
		#region 构造函数
		public UnaryOperand(OperandType type, Operand operand) : base(type)
		{
			this.Operand = operand;
		}
		#endregion

		#region 公共属性
		public Operand Operand { get; }
		#endregion

		#region 重写方法
		public bool Equals(UnaryOperand other) => other is not null && this.Type == other.Type && object.Equals(this.Operand, other.Operand);
		public bool Equals(Operand other) => other is UnaryOperand unary && this.Equals(unary);
		public override bool Equals(object obj) => obj is UnaryOperand other && this.Equals(other);
		public override int GetHashCode() => HashCode.Combine(this.Type, this.Operand);
		public override string ToString() => $"{GetSymbol(this.Type)}{this.Operand}";
		#endregion
	}

	public class FunctionOperand : Operand, IEquatable<Operand>, IEquatable<FunctionOperand>
	{
		#region 构造函数
		public FunctionOperand(string name, params Operand[] arguments) : base(OperandType.Function)
		{
			if(string.IsNullOrWhiteSpace(name))
				throw new ArgumentNullException(nameof(name));

			this.Name = name.ToUpperInvariant();
			this.Arguments = arguments ?? Array.Empty<Operand>();
		}
		#endregion

		#region 公共属性
		public string Name { get; }
		public Operand[] Arguments { get; }
		#endregion

		#region 重写方法
		public bool Equals(FunctionOperand other)
		{
			if(object.ReferenceEquals(this, other))
				return true;

			if(this is CastFunction || other is CastFunction)
				return this is CastFunction first && other is CastFunction second &&
					object.Equals(first.Value, second.Value) && object.Equals(first.ConversionType, second.ConversionType) &&
					first.Length == second.Length &&
					first.Precision == second.Precision &&
					first.Scale == second.Scale &&
					first.Style == second.Style;

			if(other != null && string.Equals(this.Name, other.Name))
			{
				if(this.Arguments.Length != other.Arguments.Length)
					return false;

				for(int i = 0; i < this.Arguments.Length; i++)
				{
					var a = this.Arguments[i];
					var b = other.Arguments[i];

					if(a is null)
					{
						if(b is null)
							continue;
						else
							return false;
					}
					else
					{
						if(b is null || a.GetType() != b.GetType())
							return false;
						if(!a.Equals(b))
							return false;
					}
				}

				return true;
			}

			return false;
		}

		public bool Equals(Operand operand) => operand is FunctionOperand other && this.Equals(other);
		public override bool Equals(object obj) => obj is FunctionOperand other && this.Equals(other);
		public override int GetHashCode()
		{
			if(this.Arguments.Length == 0)
				return HashCode.Combine(this.Name);

			int code = 0;
			for(int i = 0; i < this.Arguments.Length; i++)
				code = HashCode.Combine(code, this.Arguments[i]);

			return HashCode.Combine(this.Name, code);
		}
		public override string ToString() => this.Arguments.Length == 0 ? $"{this.Name}()" : $"{this.Name}(...)";
		#endregion

		#region 嵌套子类
		public sealed class CastFunction : FunctionOperand
		{
			internal CastFunction(Operand value, DataType conversionType, int length = 0, string style = null) : base(Functions.Cast)
			{
				this.Value = value;
				this.ConversionType = conversionType;
				this.Length = length;
				this.Style = style;
			}

			internal CastFunction(Operand value, DataType conversionType, byte precision, byte scale, string style = null) : base(Functions.Cast)
			{
				this.Value = value;
				this.ConversionType = conversionType;
				this.Precision = precision;
				this.Scale = scale;
				this.Style = style;
			}

			public Operand Value { get; }
			public DataType ConversionType { get; }
			public int Length { get; }
			public byte Precision { get; }
			public byte Scale { get; }
			public string Style { get; }

			public override int GetHashCode() => HashCode.Combine(this.Value, this.ConversionType, this.Length, this.Precision, this.Scale, this.Style);
		}
		#endregion
	}

	public class AggregateOperand : Operand, IEquatable<Operand>, IEquatable<AggregateOperand>
	{
		#region 构造函数
		public AggregateOperand(DataAggregateFunction function, string member, ICondition filter = null, bool distinct = false) : base(OperandType.Function)
		{
			if(function == DataAggregateFunction.Count && (string.IsNullOrEmpty(member) || member == "*"))
				member = string.Empty;
			else if(string.IsNullOrWhiteSpace(member))
				throw new ArgumentNullException(nameof(member));
			else if(member.Contains('*'))
			{
				var parts = member.Split('.');
				int index = Array.IndexOf(parts, "*");

				if(index >= 0 && (function != DataAggregateFunction.Count || index != parts.Length - 1 || Array.Exists(parts, string.IsNullOrWhiteSpace)))
					throw new ArgumentException(null, nameof(member));
			}

			this.Function = function;
			this.Member = member;
			this.Distinct = distinct && !this.HasWildcard;
			this.Filter = filter;
		}
		#endregion

		#region 公共属性
		public new DataAggregateFunction Function { get; }
		public string Member { get; }
		public bool Distinct { get; }
		public ICondition Filter { get; set; }

		/// <summary>获取一个值，指示当前聚合是否使用通配符统计当前实体或关联实体的行数。</summary>
		public bool HasWildcard => this.Member.Length == 0 || this.Member.EndsWith(".*", StringComparison.Ordinal);
		#endregion

		#region 重写方法
		public bool Equals(AggregateOperand other)
		{
			if(object.ReferenceEquals(this, other))
				return true;

			return other != null &&
				this.Function == other.Function &&
				this.Distinct == other.Distinct &&
				(
					(string.IsNullOrEmpty(this.Member) && string.IsNullOrEmpty(other.Member)) ||
					string.Equals(this.Member, other.Member, StringComparison.OrdinalIgnoreCase)
				) &&
				object.Equals(this.Filter, other.Filter);
		}

		public bool Equals(Operand operand) => operand is AggregateOperand aggregate && this.Equals(aggregate);
		public override bool Equals(object obj) => obj is AggregateOperand aggregate && this.Equals(aggregate);
		public override string ToString() => $"{this.Function}({this.Member})";
		public override int GetHashCode()
		{
			var hash = new HashCode();
			hash.Add(this.Function);
			hash.Add(this.Member, StringComparer.OrdinalIgnoreCase);
			hash.Add(this.Distinct);
			hash.Add(this.Filter);
			return hash.ToHashCode();
		}
		#endregion
	}

	public class FieldOperand : Operand, IEquatable<Operand>, IEquatable<FieldOperand>
	{
		#region 构造函数
		public FieldOperand(string name) : base(OperandType.Field)
		{
			if(string.IsNullOrWhiteSpace(name))
				throw new ArgumentNullException(nameof(name));

			this.Name = name.Trim();
		}
		#endregion

		#region 公共属性
		public string Name { get; }
		#endregion

		#region 重写方法
		public bool Equals(FieldOperand other) => object.ReferenceEquals(this, other) ? true : other is not null && string.Equals(this.Name, other.Name, StringComparison.OrdinalIgnoreCase);
		public bool Equals(Operand other) => other is FieldOperand field && this.Equals(field);
		public override bool Equals(object obj) => obj is FieldOperand operand && this.Equals(operand);
		public override int GetHashCode() => this.Name.ToLowerInvariant().GetHashCode();
		public override string ToString() => this.Name;
		#endregion
	}

	public class ConstantOperand<T> : Operand, IConvertible, IEquatable<Operand>, IEquatable<ConstantOperand<T>>
	{
		#region 构造函数
		public ConstantOperand(T value) : base(OperandType.Constant)
		{
			this.Value = value;
		}
		#endregion

		#region 公共属性
		public T Value { get; }
		#endregion

		#region 重写方法
		public override bool Equals(object obj) => obj switch
		{
			T value => this.Equals(value),
			ConstantOperand<T> operand => this.Equals(operand),
			_ => false,
		};

		public bool Equals(T other) => object.Equals(other, this.Value);
		public bool Equals(Operand other) => object.ReferenceEquals(this, other) ? true : other is ConstantOperand<T> constant && this.Equals(constant);
		public bool Equals(ConstantOperand<T> other) => other is not null && object.Equals(this.Value, other.Value);
		public override int GetHashCode() => HashCode.Combine(this.Value);
		public override string ToString() => this.Value == null ? "<NULL>" : this.Value.ToString();
		#endregion

		#region 符号重写
		public static implicit operator T(ConstantOperand<T> operand) => operand.Value;
		public static implicit operator ConstantOperand<T>(T value) => new ConstantOperand<T>(value);

		public static bool operator ==(ConstantOperand<T> a, ConstantOperand<T> b)
		{
			if(a is null || a.Value is null)
				return b is null || b.Value is null;
			else
				return b is not null && object.Equals(a.Value, b.Value);
		}

		public static bool operator !=(ConstantOperand<T> a, ConstantOperand<T> b) => !(a == b);
		#endregion

		#region 类型转换
		public char ToChar(IFormatProvider provider) => this.Value == null ? '\0' : (char)Convert.ChangeType(this.Value, TypeCode.Char, provider);
		public bool ToBoolean(IFormatProvider provider) => this.Value != null && (bool)Convert.ChangeType(this.Value, TypeCode.Boolean, provider);
		public byte ToByte(IFormatProvider provider) => this.Value == null ? (byte)0 : (byte)Convert.ChangeType(this.Value, TypeCode.Byte, provider);
		public sbyte ToSByte(IFormatProvider provider) => this.Value == null ? (sbyte)0 : (sbyte)Convert.ChangeType(this.Value, TypeCode.SByte, provider);
		public short ToInt16(IFormatProvider provider) => this.Value == null ? (short)0 : (short)Convert.ChangeType(this.Value, TypeCode.Int16, provider);
		public int ToInt32(IFormatProvider provider) => this.Value == null ? 0 : (int)Convert.ChangeType(this.Value, TypeCode.Int32, provider);
		public long ToInt64(IFormatProvider provider) => this.Value == null ? 0L : (long)Convert.ChangeType(this.Value, TypeCode.Int64, provider);
		public ushort ToUInt16(IFormatProvider provider) => this.Value == null ? (ushort)0 : (ushort)Convert.ChangeType(this.Value, TypeCode.UInt16, provider);
		public uint ToUInt32(IFormatProvider provider) => this.Value == null ? 0u : (uint)Convert.ChangeType(this.Value, TypeCode.UInt32, provider);
		public ulong ToUInt64(IFormatProvider provider) => this.Value == null ? 0 : (ulong)Convert.ChangeType(this.Value, TypeCode.UInt64, provider);
		public decimal ToDecimal(IFormatProvider provider) => this.Value == null ? 0m : (decimal)Convert.ChangeType(this.Value, TypeCode.Decimal, provider);
		public double ToDouble(IFormatProvider provider) => this.Value == null ? 0d : (double)Convert.ChangeType(this.Value, TypeCode.Double, provider);
		public float ToSingle(IFormatProvider provider) => this.Value == null ? 0f : (float)Convert.ChangeType(this.Value, TypeCode.Single, provider);
		public DateTime ToDateTime(IFormatProvider provider) => this.Value == null ? DateTime.MinValue : (DateTime)Convert.ChangeType(this.Value, TypeCode.DateTime, provider);
		public string ToString(IFormatProvider provider) => this.Value == null ? null : (string)Convert.ChangeType(this.Value, TypeCode.String, provider);
		public object ToObject() => this.Value;
		public TypeCode GetTypeCode() => this.Value == null ? TypeCode.Object : System.Type.GetTypeCode(this.Value.GetType());
		public object ToType(Type conversionType, IFormatProvider provider) => Convert.ChangeType(this.Value, conversionType, provider);
		#endregion
	}
	#endregion
}
