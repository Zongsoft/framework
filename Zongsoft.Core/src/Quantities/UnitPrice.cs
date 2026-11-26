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
using System.Threading;
using System.Globalization;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace Zongsoft.Quantities;

/// <summary>给定数量对应的金额，例如每 500 千克的人民币报价。</summary>
public readonly struct UnitPrice : IEquatable<UnitPrice>, IEqualityOperators<UnitPrice, UnitPrice, bool>, ISpanParsable<UnitPrice>
{
	#region 构造函数
	/// <summary>以金额及正数计价基数创建单价。</summary>
	/// <param name="amount">该数量对应的金额。</param>
	/// <param name="basis">计价基数，数值按十进制保存。</param>
	public UnitPrice(Amount amount, Quantity basis)
	{
		ArgumentNullException.ThrowIfNull(amount.Currency);

		if(basis.Unit is null || !TryGetDecimal(basis.Value, out var size) || size <= 0)
			throw new ArgumentOutOfRangeException(nameof(basis));

		this.Amount = amount;
		this.Basis = Quantity.Create(size, basis.Unit);
	}
	#endregion

	#region 公共属性
	/// <summary>获取计价基数对应的金额。</summary>
	public Amount Amount { get; }
	/// <summary>获取计价基数及其单位。</summary>
	public Quantity Basis { get; }
	#endregion

	#region 公共方法
	/// <summary>解析完整单价。</summary>
	/// <param name="text">含金额和正计价数量的单价文本。</param>
	/// <param name="provider">用于识别单位名称的区域或来源币种格式。</param>
	/// <returns>解析得到的单价。</returns>
	public static UnitPrice Parse(string text, IFormatProvider provider = null) =>
		Parse(text.AsSpan(), provider);

	/// <summary>尝试解析完整单价。</summary>
	/// <param name="text">含金额和正计价数量的单价文本。</param>
	/// <param name="provider">用于识别单位名称的区域或来源币种格式。</param>
	/// <param name="price">解析得到的单价。</param>
	/// <returns>成功时返回真。</returns>
	public static bool TryParse(string text, IFormatProvider provider, out UnitPrice price) =>
		TryParse(text.AsSpan(), provider, out price);

	/// <summary>解析完整单价。</summary>
	/// <param name="text">含金额和正计价数量的单价文本。</param>
	/// <param name="provider">用于识别单位名称的区域或来源币种格式。</param>
	/// <returns>解析得到的单价。</returns>
	public static UnitPrice Parse(ReadOnlySpan<char> text, IFormatProvider provider = null) =>
		TryParse(text, provider, out var price) ? price : throw new FormatException(Properties.Resources.InvalidFormat_Message);

	/// <summary>尝试解析完整单价。</summary>
	/// <param name="text">含金额和正计价数量的单价文本。</param>
	/// <param name="provider">用于识别单位名称的区域或来源币种格式。</param>
	/// <param name="price">解析得到的单价。</param>
	/// <returns>成功时返回真。</returns>
	public static bool TryParse(ReadOnlySpan<char> text, IFormatProvider provider, out UnitPrice price) =>
		TryParse(text, null, provider as CultureInfo, provider?.GetFormat(typeof(CurrencyFormat)) as CurrencyFormat, out price);

	/// <summary>尝试按内置目录解析完整单价。</summary>
	/// <param name="text">单价文本。</param>
	/// <param name="price">解析得到的单价。</param>
	/// <returns>成功时返回真。</returns>
	public static bool TryParse(ReadOnlySpan<char> text, out UnitPrice price) => TryParse(text, null, out price);

	/// <summary>尝试按内置目录读取报价基准。</summary>
	/// <param name="text">仅包含币种和计价数量的文本。</param>
	/// <param name="currency">报价币种。</param>
	/// <param name="basis">正计价数量。</param>
	/// <returns>成功时返回真。</returns>
	public static bool TryParse(ReadOnlySpan<char> text, out Currency currency, out Quantity basis) => TryParse(text, null, null, null, out currency, out basis);

	/// <summary>解析金额与计价基数之间以斜杠分隔的单价。分母可为一个单位或带单位的正数。</summary>
	/// <param name="text">单价文本。</param>
	/// <param name="units">已取得的单位目录，为空时使用内置单位。</param>
	/// <param name="culture">用于识别单位名称的语言。</param>
	/// <param name="currencies">来源使用的币种简称。</param>
	/// <param name="price">成功时返回单价。</param>
	/// <returns>金额与计价基数均能确定时返回真。</returns>
	public static bool TryParse(ReadOnlySpan<char> text, IReadOnlyDictionary<string, IUnit> units, CultureInfo culture, CurrencyFormat currencies, out UnitPrice price)
	{
		price = default;
		var slash = text.IndexOf('/');

		if(slash < 1 || !Amount.TryParse(text[..slash], currencies, out var amount) ||
		   !TryParseDenominator(text[(slash + 1)..], units, culture, out var basis))
			return false;

		price = new(amount, basis);
		return true;
	}

	/// <summary>读取报价口径，例如“元/500公斤”。其分子只指定币种。</summary>
	/// <param name="text">报价口径文本。</param>
	/// <param name="units">按代号索引的单位目录，为空时使用内置单位。</param>
	/// <param name="culture">用于识别单位名称的语言。</param>
	/// <param name="currencies">来源使用的币种简称。</param>
	/// <param name="currency">成功时返回计价币种。</param>
	/// <param name="basis">成功时返回计价基数及单位。</param>
	/// <returns>币种与计价基数均可识别时返回真。</returns>
	public static bool TryParse(ReadOnlySpan<char> text, IReadOnlyDictionary<string, IUnit> units, CultureInfo culture, CurrencyFormat currencies, out Currency currency, out Quantity basis)
	{
		currency = null;
		basis = default;
		var slash = text.IndexOf('/');

		if(slash < 1 || !Currency.TryResolve(text[..slash], currencies, out var resolved) ||
		   !TryParseDenominator(text[(slash + 1)..], units, culture, out basis))
			return false;

		currency = resolved;
		return true;
	}

	/// <summary>将数量换算到计价单位，再按比例计算金额。</summary>
	/// <param name="quantity">要计价的数量。</param>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>原币种的十进制金额，缺少单位换算规则时返回空。</returns>
	public async ValueTask<Amount?> GetAmountAsync(Quantity quantity, CancellationToken cancellation = default)
	{
		cancellation.ThrowIfCancellationRequested();

		if(this.Basis.Unit is null)
			throw new InvalidOperationException();
		if(quantity.Unit is null || !TryGetDecimal(quantity.Value, out var value))
			throw new ArgumentOutOfRangeException(nameof(quantity));

		var converted = await Unit.ConvertAsync(Quantity.Create(value, quantity.Unit), this.Basis.Unit, cancellation);
		if(converted is null)
			return null;

		if(!TryGetDecimal(converted.Value.Value, out var count))
			throw new OverflowException();

		return new Amount(Calculate(this.Amount.Value, count, (decimal)this.Basis.Value), this.Amount.Currency);
	}
	#endregion

	#region 私有方法
	private static decimal Calculate(decimal price, decimal count, decimal size)
	{
		if(count == size)
			return price;
		if(size == 1)
			return price * count;

		// 先求精确分数，避免先乘溢出或先除舍入。仅在最终金额超出 decimal 有效位数时取偶数舍入。
		var numerator = Significand(price) * Significand(count) * BigInteger.Pow(10, size.Scale);
		var denominator = Significand(size) * BigInteger.Pow(10, price.Scale + count.Scale);
		var limit = (BigInteger)decimal.MaxValue;

		if(numerator > limit * denominator)
			throw new OverflowException();

		numerator *= BigInteger.Pow(10, 28);
		for(var scale = 28; scale >= 0; scale--)
		{
			var result = BigInteger.DivRem(numerator, denominator, out var remainder);
			var midpoint = (remainder * 2).CompareTo(denominator);

			if(midpoint > 0 || midpoint == 0 && !result.IsEven)
				result++;

			if(result <= limit)
			{
				while(scale > 0 && result % 10 == 0)
				{
					result /= 10;
					scale--;
				}

				Span<int> bits = stackalloc int[4];
				decimal.GetBits((decimal)result, bits);
				return new decimal(bits[0], bits[1], bits[2], (price < 0) != (count < 0), (byte)scale);
			}

			denominator *= 10;
		}

		throw new OverflowException();

		static BigInteger Significand(decimal value)
		{
			Span<int> bits = stackalloc int[4];
			decimal.GetBits(value, bits);
			return ((BigInteger)(uint)bits[2] << 64) | ((BigInteger)(uint)bits[1] << 32) | (uint)bits[0];
		}
	}

	private static bool TryParseDenominator(ReadOnlySpan<char> text, IReadOnlyDictionary<string, IUnit> units, CultureInfo culture, out Quantity basis)
	{
		if(Unit.TryResolve(text, units, culture, out var unit))
		{
			basis = Quantity.Create(1m, unit);
			return true;
		}

		if(Quantity.TryParse(text, units, culture, out var quantity, preferDecimal: true) && TryGetDecimal(quantity.Value, out var value) && value > 0)
		{
			basis = Quantity.Create(value, quantity.Unit);
			return true;
		}

		basis = default;
		return false;
	}

	private static bool TryGetDecimal(object number, out decimal value)
	{
		//对浮点数使用可往返文本，避免默认转型先截为 7 或 15 位有效数字
		switch(number)
		{
			case float single:
				return decimal.TryParse(single.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && (float)value == single;
			case double real:
				return decimal.TryParse(real.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && (double)value == real;
			case null:
				value = default;
				return false;
			default:
				value = System.Convert.ToDecimal(number, CultureInfo.InvariantCulture);
				return true;
		}
	}
	#endregion

	#region 重写方法
	public bool Equals(UnitPrice other) => this.Amount == other.Amount && this.Basis == other.Basis;
	public override bool Equals(object obj) => obj is UnitPrice other && this.Equals(other);
	public override int GetHashCode() => HashCode.Combine(this.Amount, this.Basis);
	public static bool operator ==(UnitPrice left, UnitPrice right) => left.Equals(right);
	public static bool operator !=(UnitPrice left, UnitPrice right) => !left.Equals(right);
	public override string ToString() => $"{this.Amount}/{this.Basis}";
	#endregion
}
