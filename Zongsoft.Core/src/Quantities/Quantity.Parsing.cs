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
using System.Globalization;
using System.Collections.Generic;

namespace Zongsoft.Quantities;

partial struct Quantity
{
	#region 解析方法
	/// <summary>从包含数值和内置单位的文本解析数量。</summary>
	/// <param name="text">待解析的文本。</param>
	/// <returns>保留数值类型的数量。</returns>
	/// <exception cref="FormatException">文本格式无效或单位未知。</exception>
	public static Quantity Parse(string text) => Parse(text.AsSpan());

	/// <summary>从包含数值和内置单位的字符片段解析数量。</summary>
	/// <param name="text">待解析的字符片段。</param>
	/// <returns>保留数值类型的数量。</returns>
	/// <exception cref="FormatException">文本格式无效或单位未知。</exception>
	public static Quantity Parse(ReadOnlySpan<char> text) => Parse(text, null);

	/// <summary>使用指定的单位目录解析数量。</summary>
	/// <param name="text">待解析的文本。</param>
	/// <param name="units">按单位代号索引的目录，为空引用时使用内置单位。</param>
	/// <returns>保留数值类型及目录中单位实例的数量。</returns>
	/// <exception cref="FormatException">文本格式无效或单位未知。</exception>
	public static Quantity Parse(ReadOnlySpan<char> text, IReadOnlyDictionary<string, IUnit> units)
	{
		if(TryParse(text, units, null, false, out var quantity, out var unknown))
			return quantity;

		throw new FormatException(unknown.IsEmpty ? Properties.Resources.InvalidFormat_Message :
			string.Format(Properties.Resources.Unit_Unknown_Message, unknown.ToString()));
	}

	/// <summary>尝试从包含数值和内置单位的文本解析数量。</summary>
	/// <param name="text">待解析的文本。</param>
	/// <param name="quantity">成功时返回解析结果，失败时返回默认值。</param>
	/// <returns>文本有效且单位已知时返回真。</returns>
	public static bool TryParse(string text, out Quantity quantity) => TryParse(text.AsSpan(), out quantity);

	/// <summary>尝试从包含数值和内置单位的字符片段解析数量。</summary>
	/// <param name="text">待解析的字符片段。</param>
	/// <param name="quantity">成功时返回解析结果，失败时返回默认值。</param>
	/// <returns>文本有效且单位已知时返回真。</returns>
	public static bool TryParse(ReadOnlySpan<char> text, out Quantity quantity) => TryParse(text, null, out quantity);

	/// <summary>尝试使用指定的单位目录解析数量。</summary>
	/// <param name="text">待解析的文本。</param>
	/// <param name="units">按单位代号索引的目录，为空引用时使用内置单位。</param>
	/// <param name="quantity">成功时返回解析结果，失败时返回默认值。</param>
	/// <returns>文本有效且单位已知时返回真。</returns>
	public static bool TryParse(ReadOnlySpan<char> text, IReadOnlyDictionary<string, IUnit> units, out Quantity quantity) =>
		TryParse(text, units, null, false, out quantity, out _);

	/// <summary>识别指定语言的单位名称。来源约定使用十进制数时可将无尾缀数值解析为 decimal。</summary>
	/// <param name="text">待解析的数量文本。</param>
	/// <param name="units">按代号索引的目录，为空时使用内置单位。</param>
	/// <param name="culture">用于识别单位名称的语言。</param>
	/// <param name="quantity">解析成功时返回数量。</param>
	/// <param name="preferDecimal">是否按十进制读取无尾缀数值。</param>
	/// <returns>数值、单位和两者的边界均可确定时返回真。</returns>
	public static bool TryParse(ReadOnlySpan<char> text, IReadOnlyDictionary<string, IUnit> units, CultureInfo culture, out Quantity quantity, bool preferDecimal = false) =>
		TryParse(text, units, culture, preferDecimal, out quantity, out _);

	static Quantity IParsable<Quantity>.Parse(string text, IFormatProvider provider) => Parse(text);
	static bool IParsable<Quantity>.TryParse(string text, IFormatProvider provider, out Quantity result) => TryParse(text, out result);
	static Quantity ISpanParsable<Quantity>.Parse(ReadOnlySpan<char> text, IFormatProvider provider) => Parse(text);
	static bool ISpanParsable<Quantity>.TryParse(ReadOnlySpan<char> text, IFormatProvider provider, out Quantity result) => TryParse(text, out result);
	#endregion

	#region 私有方法
	private static bool TryParse(ReadOnlySpan<char> text, IReadOnlyDictionary<string, IUnit> units, CultureInfo culture, bool preferDecimal, out Quantity quantity, out ReadOnlySpan<char> unknown)
	{
		quantity = default;
		unknown = default;
		text = text.Trim();
		var separator = 0;

		while(separator < text.Length && !char.IsWhiteSpace(text[separator]) && text[separator] != '(')
			separator++;

		if(separator == 0)
			return false;
		if(separator == text.Length || ParseValue(text[..separator], preferDecimal) is not object value)
			return TryParseCompact(text, units, culture, preferDecimal, out quantity);

		var code = text[separator..].Trim();
		if(code[0] == '(')
		{
			if(code[^1] != ')')
				return false;

			code = code[1..^1].Trim();
		}

		if(!Quantities.Unit.TryResolve(code, units, culture, out var unit))
		{
			unknown = code;
			return false;
		}

		quantity = new Quantity(value, unit);
		return true;
	}

	private static bool TryParseCompact(ReadOnlySpan<char> text, IReadOnlyDictionary<string, IUnit> units, CultureInfo culture, bool preferDecimal, out Quantity quantity)
	{
		quantity = default;
		var end = 0;

		if(!text.IsEmpty && text[0] is '+' or '-')
			end++;

		while(end < text.Length && (char.IsAsciiDigit(text[end]) || text[end] == '.'))
			end++;

		if(end == 0 || end == text.Length)
			return false;

		if(text[end] is 'e' or 'E')
		{
			var exponent = end + 1;

			if(exponent < text.Length && text[exponent] is '+' or '-')
				exponent++;

			if(exponent < text.Length && char.IsAsciiDigit(text[exponent]))
			{
				end = exponent + 1;
				while(end < text.Length && char.IsAsciiDigit(text[end]))
					end++;
			}
		}

		//最长尾缀优先。两种完整解释都成立时，由调用方用空格或括号消歧
		for(var suffix = Math.Min(2, text.Length - end - 1); suffix >= 0; suffix--)
		{
			var split = end + suffix;

			if(suffix > 0 && !char.IsAsciiLetter(text[split - 1]))
				continue;

			if(ParseValue(text[..split], preferDecimal) is not object value || !Quantities.Unit.TryResolve(text[split..], units, culture, out var unit))
				continue;

			if(quantity.Unit is not null)
			{
				quantity = default;
				return false;
			}

			quantity = new Quantity(value, unit);
		}

		return quantity.Unit is not null;
	}

	private static object ParseValue(ReadOnlySpan<char> text, bool preferDecimal)
	{
		const NumberStyles INTEGER = NumberStyles.AllowLeadingSign;
		const NumberStyles REAL = NumberStyles.Float;

		var culture = CultureInfo.InvariantCulture;
		var end = text.Length;

		while(end > 0 && char.IsAsciiLetter(text[end - 1]))
			end--;

		var value = text[..end];
		var suffix = preferDecimal && end == text.Length ? "m".AsSpan() : text[end..];
		Span<char> normalized = stackalloc char[2];

		if(suffix.Length > normalized.Length)
			return null;

		for(var index = 0; index < suffix.Length; index++)
			normalized[index] = char.ToLowerInvariant(suffix[index]);

		object parsed = normalized[..suffix.Length] switch
		{
			"sb" => sbyte.TryParse(value, INTEGER, culture, out var number) ? number : null,
			"b" => byte.TryParse(value, INTEGER, culture, out var number) ? number : null,
			"s" => short.TryParse(value, INTEGER, culture, out var number) ? number : null,
			"us" => ushort.TryParse(value, INTEGER, culture, out var number) ? number : null,
			"u" => uint.TryParse(value, INTEGER, culture, out var number) ? number : null,
			"l" => long.TryParse(value, INTEGER, culture, out var number) ? number : null,
			"ul" or "lu" => ulong.TryParse(value, INTEGER, culture, out var number) ? number : null,
			"f" => float.TryParse(value, REAL, culture, out var number) && float.IsFinite(number) ? number : null,
			"d" => double.TryParse(value, REAL, culture, out var number) && double.IsFinite(number) ? number : null,
			"m" when preferDecimal => Common.Convert.TryParseDecimalExact(value, out var number) ? number : null,
			"m" => decimal.TryParse(value, REAL, culture, out var number) ? number : null,
			"" when value.IndexOfAny('.', 'e', 'E') >= 0 =>
				double.TryParse(value, REAL, culture, out var number) && double.IsFinite(number) ? number : null,
			"" => int.TryParse(value, INTEGER, culture, out var number) ? number : null,
			_ => null,
		};

		return parsed is 0f or 0d or 0m && HasNonZeroSignificand(value) ? null : parsed;
	}

	private static bool HasNonZeroSignificand(ReadOnlySpan<char> value)
	{
		var exponent = value.IndexOfAny('e', 'E');
		return (exponent < 0 ? value : value[..exponent]).ContainsAnyInRange('1', '9');
	}
	#endregion
}
