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

/// <summary>由十进制数值及币种组成的金额。</summary>
public readonly partial struct Amount : IEquatable<Amount>, IEqualityOperators<Amount, Amount, bool>, ISpanParsable<Amount>
{
	#region 构造函数
	/// <summary>创建指定币种的金额。</summary>
	/// <param name="value">以币种基本单位表示的数值。</param>
	/// <param name="currency">金额所属币种。</param>
	public Amount(decimal value, Currency currency)
	{
		this.Value = value;
		this.Currency = currency ?? throw new ArgumentNullException(nameof(currency));
	}
	#endregion

	#region 公共属性
	/// <summary>获取十进制数值。</summary>
	public decimal Value { get; }
	/// <summary>获取币种，未初始化的金额返回空。</summary>
	public Currency Currency { get; }
	#endregion

	#region 重写方法
	public bool Equals(Amount other) => this.Value == other.Value && this.Currency == other.Currency;
	public override bool Equals(object obj) => obj is Amount other && this.Equals(other);
	public override int GetHashCode() => HashCode.Combine(this.Value, this.Currency);
	#endregion

	#region 符号重写
	public static bool operator ==(Amount left, Amount right) => left.Equals(right);
	public static bool operator !=(Amount left, Amount right) => !left.Equals(right);

	public static Amount operator +(Amount left, Amount right)
	{
		if(left.Currency is null || left.Currency != right.Currency)
			throw new InvalidOperationException();

		return new(left.Value + right.Value, left.Currency);
	}

	public static Amount operator -(Amount left, Amount right)
	{
		if(left.Currency is null || left.Currency != right.Currency)
			throw new InvalidOperationException();

		return new(left.Value - right.Value, left.Currency);
	}
	#endregion

	#region 文本表示
	public override string ToString() => this.ToString(null);

	/// <summary>以固定小数点和币种代码输出金额，指定来源格式时使用其币种名称。</summary>
	/// <param name="format">自定义币种名称的来源格式。</param>
	/// <returns>可由同一格式解析的金额文本。</returns>
	public string ToString(CurrencyFormat format)
	{
		if(this.Currency is null)
			throw new InvalidOperationException();

		var value = this.Value.ToString(CultureInfo.InvariantCulture);
		return format is null ? $"{value}({this.Currency.Code})" : $"{value}{format.GetLabel(this.Currency)}";
	}
	#endregion

	#region 解析方法
	/// <summary>解析带币种标识的十进制金额。</summary>
	/// <param name="text">金额文本。</param>
	/// <param name="provider">来源使用的币种格式。</param>
	/// <returns>解析得到的金额。</returns>
	public static Amount Parse(string text, IFormatProvider provider = null) => Parse(text.AsSpan(), provider);
	/// <summary>解析带币种标识的十进制金额。</summary>
	/// <param name="text">金额文本。</param>
	/// <param name="provider">来源使用的币种格式。</param>
	/// <returns>解析得到的金额。</returns>
	public static Amount Parse(ReadOnlySpan<char> text, IFormatProvider provider = null) =>
		TryParse(text, provider, out var amount) ? amount : throw new FormatException(Properties.Resources.InvalidFormat_Message);

	/// <summary>尝试解析以币种代码标识的金额。</summary>
	/// <param name="text">金额文本。</param>
	/// <param name="amount">解析成功时返回金额。</param>
	/// <returns>金额和代码均有效时返回真。</returns>
	public static bool TryParse(ReadOnlySpan<char> text, out Amount amount) => TryParse(text, null, out amount);

	/// <summary>尝试解析数值及币种，需舍弃有效小数位时返回失败。</summary>
	/// <param name="text">金额文本。</param>
	/// <param name="provider">来源使用的币种格式。</param>
	/// <param name="amount">解析成功时返回金额。</param>
	/// <returns>金额和币种均可识别时返回真。</returns>
	public static bool TryParse(string text, IFormatProvider provider, out Amount amount) => TryParse(text.AsSpan(), provider, out amount);

	/// <summary>尝试解析数值及币种，需舍弃有效小数位时返回失败。</summary>
	/// <param name="text">金额文本。</param>
	/// <param name="provider">来源使用的币种格式。</param>
	/// <param name="amount">解析成功时返回金额。</param>
	/// <returns>金额和币种均可识别时返回真。</returns>
	public static bool TryParse(ReadOnlySpan<char> text, IFormatProvider provider, out Amount amount)
	{
		amount = default;
		text = text.Trim();
		var end = !text.IsEmpty && text[0] is '+' or '-' ? 1 : 0;

		while(end < text.Length && (char.IsAsciiDigit(text[end]) || text[end] == '.'))
			end++;

		var number = text[..end];
		var token = text[end..].Trim();
		if(token.IsEmpty)
			return false;

		if(token[0] == '(')
		{
			if(token[^1] != ')')
				return false;

			token = token[1..^1].Trim();
		}

		if(!Common.Convert.TryParseDecimalExact(number, out var value) ||
		   !Currency.TryResolve(token, provider, out var currency))
			return false;

		amount = new(value, currency);
		return true;
	}
	#endregion
}
