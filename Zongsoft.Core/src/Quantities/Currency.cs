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
using System.Collections.Generic;

namespace Zongsoft.Quantities;

/// <summary>由三字母代码标识的币种，提供本地化名称及紧凑显示符号。</summary>
/// <remarks>
/// <para>内置币种的代码采用 <see href="https://www.six-group.com/dam/download/financial-information/data-center/iso-currrency/lists/list-one.xml">ISO 4217 维护机构 SIX 的现行清单</see>（2026-09-17），收录范围见 <see cref="All"/>。<see cref="TryParse(string, out Currency)"/> 也接受其他符合三字母格式的代码。</para>
/// <para><see cref="Symbol"/> 用于已知币种的紧凑显示。多种币种可共用同一符号，参见 <see href="https://www.unicode.org/reports/tr35/tr35-numbers.html#Currencies">Unicode CLDR 货币格式</see>。</para>
/// </remarks>
public sealed partial class Currency : IEquatable<Currency>, IEqualityOperators<Currency, Currency, bool>, ISpanParsable<Currency>
{
	#region 构造函数
	private Currency(string code, string symbol = null)
	{
		this.Code = code;
		this.Symbol = symbol ?? code;
	}
	#endregion

	#region 公共属性
	/// <summary>获取按代码排列的内置货币（不含基金代码、贵金属、专用记账单位和占位代码）。</summary>
	public static IReadOnlyList<Currency> All => Catalog.All;

	/// <summary>获取规范化的大写币种代码。</summary>
	public string Code { get; }

	/// <summary>获取当前界面语言的币种名称，未收录时返回币种代码。</summary>
	public string Name => Properties.Resources.ResourceManager.GetString($"Currency.{this.Code}.Name", CultureInfo.CurrentUICulture) ?? this.Code;

	/// <summary>获取常用的紧凑显示符号，未收录时返回币种代码。</summary>
	public string Symbol { get; }
	#endregion

	#region 公共方法
	/// <summary>获取指定地区的默认币种。</summary>
	/// <param name="region">提供默认币种的地区。</param>
	/// <returns>该地区的默认币种。</returns>
	public static Currency FromRegion(RegionInfo region)
	{
		ArgumentNullException.ThrowIfNull(region);
		return Parse(region.ISOCurrencySymbol);
	}

	/// <summary>按指定文化格式化金额。跨地区显示时保留显式币种代码和金额精度。</summary>
	/// <param name="amount">以当前币种基本单位表示的金额。</param>
	/// <param name="culture">控制显示格式的文化，默认为当前文化。</param>
	/// <returns>带有币种标识的格式化金额。</returns>
	public string Format(decimal amount, CultureInfo culture = null)
	{
		culture ??= CultureInfo.CurrentCulture;

		if(!culture.IsNeutralCulture && culture.Name.Length > 0 &&
			new RegionInfo(culture.Name).ISOCurrencySymbol == this.Code)
			return amount.ToString("C", culture);

		return $"{this.Code} {amount.ToString($"N{amount.Scale}", culture)}";
	}
	#endregion

	#region 解析方法
	/// <summary>从三个 ASCII 字母解析币种，代码大小写不限。</summary>
	/// <param name="text">三字母币种代码。</param>
	/// <returns>规范化的币种。</returns>
	/// <exception cref="FormatException">代码格式无效。</exception>
	public static Currency Parse(string text) => Parse(text.AsSpan());

	/// <summary>从三个 ASCII 字母解析币种，代码大小写不限。</summary>
	/// <param name="text">包含三字母币种代码的字符片段。</param>
	/// <returns>规范化的币种。</returns>
	/// <exception cref="FormatException">代码格式无效。</exception>
	public static Currency Parse(ReadOnlySpan<char> text) => TryParse(text, out var currency) ? currency : throw new FormatException();

	/// <summary>尝试解析三字母币种代码，允许格式有效的未收录代码。</summary>
	/// <param name="text">待解析的三个 ASCII 字母。</param>
	/// <param name="currency">解析成功时返回币种，失败时为空引用。</param>
	/// <returns>格式有效时返回真。</returns>
	public static bool TryParse(string text, out Currency currency) => TryParse(text.AsSpan(), out currency);

	/// <summary>尝试解析三字母币种代码，允许格式有效的未收录代码。</summary>
	/// <param name="text">包含三个 ASCII 字母的字符片段。</param>
	/// <param name="currency">解析成功时返回币种，失败时为空引用。</param>
	/// <returns>格式有效时返回真。</returns>
	public static bool TryParse(ReadOnlySpan<char> text, out Currency currency)
	{
		currency = null;

		if(text.Length != 3 || !char.IsAsciiLetter(text[0]) || !char.IsAsciiLetter(text[1]) || !char.IsAsciiLetter(text[2]))
			return false;

		if(!Catalog.ByCode.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(text, out currency))
		{
			Span<char> code = stackalloc char[3];
			text.ToUpperInvariant(code);
			currency = new(new string(code));
		}

		return true;
	}

	/// <summary>识别三字母代码或给定来源明确声明的币种简称。</summary>
	/// <param name="text">来源文本。</param>
	/// <param name="provider">包含币种简称的格式提供程序。</param>
	/// <param name="currency">识别成功时返回币种。</param>
	/// <returns>币种可以确定时返回真。</returns>
	public static bool TryResolve(ReadOnlySpan<char> text, IFormatProvider provider, out Currency currency)
	{
		text = text.Trim();
		return TryParse(text, out currency) || provider?.GetFormat(typeof(CurrencyFormat)) is CurrencyFormat format && format.TryResolve(text, out currency);
	}

	static Currency IParsable<Currency>.Parse(string text, IFormatProvider provider) => Parse(text);
	static bool IParsable<Currency>.TryParse(string text, IFormatProvider provider, out Currency result) => TryParse(text, out result);
	static Currency ISpanParsable<Currency>.Parse(ReadOnlySpan<char> text, IFormatProvider provider) => Parse(text);
	static bool ISpanParsable<Currency>.TryParse(ReadOnlySpan<char> text, IFormatProvider provider, out Currency result) => TryParse(text, out result);
	#endregion

	#region 重写方法
	/// <summary>按币种代码判断两者是否相等。</summary>
	/// <param name="other">要比较的币种。</param>
	/// <returns>两者代码相同时返回真。</returns>
	public bool Equals(Currency other) => other is not null && this.Code == other.Code;
	public override bool Equals(object obj) => this.Equals(obj as Currency);
	public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(this.Code);
	public override string ToString() => this.Code;
	#endregion

	#region 符号重载
	public static bool operator ==(Currency left, Currency right) => left is null ? right is null : left.Equals(right);
	public static bool operator !=(Currency left, Currency right) => !(left == right);
	#endregion
}
