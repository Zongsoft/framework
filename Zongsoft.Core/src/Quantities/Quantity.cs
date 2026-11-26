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
using System.Numerics;
using System.Globalization;

namespace Zongsoft.Quantities;

/// <summary>表示保留数值类型的量及其单位。</summary>
public readonly partial struct Quantity : IEquatable<Quantity>, IEqualityOperators<Quantity, Quantity, bool>, ISpanParsable<Quantity>
{
	#region 构造函数
	/// <summary>使用指定数值和单位创建数量。</summary>
	/// <param name="value">受支持的整数、有限浮点数或十进制数值。</param>
	/// <param name="unit">数值的单位。</param>
	public Quantity(object value, IUnit unit)
	{
		ArgumentNullException.ThrowIfNull(unit);
		ArgumentNullException.ThrowIfNull(value);

		if(value is float single && !float.IsFinite(single) || value is double number && !double.IsFinite(number))
			throw new OverflowException(Properties.Resources.InvalidFormat_Message);

		if(value is not (sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal))
			throw new ArgumentException(Properties.Resources.InvalidFormat_Message, nameof(value));

		this.Value = value;
		this.Unit = unit;
	}
	#endregion

	#region 公共属性
	/// <summary>获取带有原始类型的数值。</summary>
	public object Value { get; }
	/// <summary>获取该数值所用的单位。</summary>
	public IUnit Unit { get; }
	#endregion

	#region 创建方法
	/// <summary>使用 8 位有符号整数创建数量。</summary>
	/// <param name="value">8 位有符号整数。</param>
	/// <param name="unit">数值的单位。</param>
	/// <returns>保留 8 位有符号整数的数量。</returns>
	public static Quantity Create(sbyte value, IUnit unit) => new(value, unit);

	/// <summary>使用 8 位无符号整数创建数量。</summary>
	/// <param name="value">8 位无符号整数。</param>
	/// <param name="unit">数值的单位。</param>
	/// <returns>保留 8 位无符号整数的数量。</returns>
	public static Quantity Create(byte value, IUnit unit) => new(value, unit);

	/// <summary>使用16 位有符号整数创建数量。</summary>
	/// <param name="value">16 位有符号整数。</param>
	/// <param name="unit">数值的单位。</param>
	/// <returns>保留16 位有符号整数的数量。</returns>
	public static Quantity Create(short value, IUnit unit) => new(value, unit);

	/// <summary>使用16 位无符号整数创建数量。</summary>
	/// <param name="value">16 位无符号整数。</param>
	/// <param name="unit">数值的单位。</param>
	/// <returns>保留16 位无符号整数的数量。</returns>
	public static Quantity Create(ushort value, IUnit unit) => new(value, unit);

	/// <summary>使用32 位有符号整数创建数量。</summary>
	/// <param name="value">32 位有符号整数。</param>
	/// <param name="unit">数值的单位。</param>
	/// <returns>保留32 位有符号整数的数量。</returns>
	public static Quantity Create(int value, IUnit unit) => new(value, unit);

	/// <summary>使用32 位无符号整数创建数量。</summary>
	/// <param name="value">32 位无符号整数。</param>
	/// <param name="unit">数值的单位。</param>
	/// <returns>保留32 位无符号整数的数量。</returns>
	public static Quantity Create(uint value, IUnit unit) => new(value, unit);

	/// <summary>使用64 位有符号整数创建数量。</summary>
	/// <param name="value">64 位有符号整数。</param>
	/// <param name="unit">数值的单位。</param>
	/// <returns>保留64 位有符号整数的数量。</returns>
	public static Quantity Create(long value, IUnit unit) => new(value, unit);

	/// <summary>使用64 位无符号整数创建数量。</summary>
	/// <param name="value">64 位无符号整数。</param>
	/// <param name="unit">数值的单位。</param>
	/// <returns>保留64 位无符号整数的数量。</returns>
	public static Quantity Create(ulong value, IUnit unit) => new(value, unit);

	/// <summary>使用单精度浮点数创建数量。</summary>
	/// <param name="value">有限的单精度浮点数。</param>
	/// <param name="unit">数值的单位。</param>
	/// <returns>保留单精度浮点数的数量。</returns>
	public static Quantity Create(float value, IUnit unit) => new(value, unit);

	/// <summary>使用双精度浮点数创建数量。</summary>
	/// <param name="value">有限的双精度浮点数。</param>
	/// <param name="unit">数值的单位。</param>
	/// <returns>保留双精度浮点数的数量。</returns>
	public static Quantity Create(double value, IUnit unit) => new(value, unit);

	/// <summary>使用十进制数创建数量。</summary>
	/// <param name="value">十进制数。</param>
	/// <param name="unit">数值的单位。</param>
	/// <returns>保留十进制数的数量。</returns>
	public static Quantity Create(decimal value, IUnit unit) => new(value, unit);
	#endregion

	#region 公共方法
	/// <summary>按指定小数位数和规则舍入，保留数值类型。整数直接返回。</summary>
	/// <param name="digits">保留的小数位数。</param>
	/// <param name="mode">舍入方式，默认将中点舍入到远离零的方向。</param>
	/// <returns>舍入后的数量。</returns>
	public Quantity Round(int digits, MidpointRounding mode = MidpointRounding.AwayFromZero) => this.Value switch
	{
		decimal number => new Quantity(Math.Round(number, digits, mode), this.Unit),
		double number => new Quantity(Math.Round(number, digits, mode), this.Unit),
		float number => new Quantity(MathF.Round(number, digits, mode), this.Unit),
		_ => this,
	};
	#endregion

	#region 相等比较
	public bool Equals(Quantity other) => object.Equals(this.Value, other.Value) && StringComparer.OrdinalIgnoreCase.Equals(this.Unit?.Code, other.Unit?.Code);
	public override bool Equals(object obj) => obj is Quantity other && this.Equals(other);
	public override int GetHashCode() => HashCode.Combine(this.Value, this.Unit?.Code is string code ? StringComparer.OrdinalIgnoreCase.GetHashCode(code) : 0);
	public static bool operator ==(Quantity left, Quantity right) => left.Equals(right);
	public static bool operator !=(Quantity left, Quantity right) => !left.Equals(right);
	#endregion

	#region 重写方法
	public override string ToString() => this.Unit is null ? string.Empty : $"{FormatValue(this.Value)}({this.Unit.Code})";
	#endregion

	#region 私有方法
	private static string FormatValue(object value)
	{
		var culture = CultureInfo.InvariantCulture;

		return value switch
		{
			sbyte number => number.ToString(culture) + "sb",
			byte number => number.ToString(culture) + "b",
			short number => number.ToString(culture) + "s",
			ushort number => number.ToString(culture) + "us",
			int number => number.ToString(culture),
			uint number => number.ToString(culture) + "u",
			long number => number.ToString(culture) + "L",
			ulong number => number.ToString(culture) + "UL",
			float number => number.ToString("R", culture) + "f",
			double number => number.ToString("R", culture) + "d",
			decimal number => number.ToString(culture) + "m",
			_ => throw new FormatException(Properties.Resources.InvalidFormat_Message),
		};
	}
	#endregion

	#region 内部方法
	internal static object PreserveType(object source, object converted)
	{
		if(source is float && converted is double real && Math.Abs(real) <= float.MaxValue)
		{
			var single = (float)real;
			return single != 0 || real == 0 ? (object)single : real;
		}

		if(converted is not decimal number || decimal.Truncate(number) != number)
			return converted;

		return source switch
		{
			sbyte when number is >= sbyte.MinValue and <= sbyte.MaxValue => (sbyte)number,
			byte when number is >= byte.MinValue and <= byte.MaxValue => (byte)number,
			short when number is >= short.MinValue and <= short.MaxValue => (short)number,
			ushort when number is >= ushort.MinValue and <= ushort.MaxValue => (ushort)number,
			int when number is >= int.MinValue and <= int.MaxValue => (int)number,
			uint when number is >= uint.MinValue and <= uint.MaxValue => (uint)number,
			long when number is >= long.MinValue and <= long.MaxValue => (long)number,
			ulong when number is >= ulong.MinValue and <= ulong.MaxValue => (ulong)number,
			_ => converted,
		};
	}
	#endregion
}
