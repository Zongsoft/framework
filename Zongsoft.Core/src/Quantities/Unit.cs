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
using System.Numerics;
using System.Globalization;
using System.Collections.Generic;

namespace Zongsoft.Quantities;

/// <summary>由稳定代号标识的只读计量单位定义。</summary>
/// <remarks>
/// <para><see cref="Code"/> 使用便于输入的稳定代号（例如微米为 um，纳米为 nm）。中国大陆市斤使用 <c>jin</c>，每市斤为 500 克。</para>
/// <para>
///		国际单位制（SI）的单位定义、词头及标准符号参见国际计量局（BIPM）的<see href="https://www.bipm.org/en/publications/si-brochure">《国际单位制手册》</see>。
///		<see cref="Symbol"/> 的显示形式可使用 <see href="https://www.unicode.org/charts/PDF/U3300.pdf">Unicode 中日韩兼容字符表</see>中的单字符，例如纳米的 <c>㎚</c>（U+339A）。
///	</para>
/// </remarks>
public sealed partial class Unit : IUnit, IEquatable<Unit>, IEqualityOperators<Unit, Unit, bool>, ISpanParsable<Unit>
{
	#region 构造函数
	private Unit(string code, UnitConverterBase converter, string symbol, params string[] aliases)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(code, nameof(code));

		this.Code = code;
		this.Symbol = symbol;
		this.Converter = converter;
		this.Aliases = Array.AsReadOnly(aliases);
	}
	#endregion

	#region 公共属性
	/// <summary>获取单位的稳定代号，不能为空或空字符串。</summary>
	public string Code { get; }
	/// <summary>获取该单位所测的量。</summary>
	public UnitKind Kind => this.Converter.Kind;
	/// <summary>获取该单位所属类别的换算器。</summary>
	public UnitConverterBase Converter { get; }
	/// <summary>获取单位的显示符号，优先使用单个 Unicode 字符。</summary>
	public string Symbol { get; }
	/// <summary>获取用于识别输入文本的别称。</summary>
	public IReadOnlyList<string> Aliases { get; }
	/// <summary>获取当前界面语言的单位名称，不能为空或空字符串。</summary>
	public string Name => this.GetName(CultureInfo.CurrentUICulture);
	#endregion

	#region 静态属性
	/// <summary>获取全部内置单位。</summary>
	public static IReadOnlyList<Unit> All => _units.Value;
	#endregion

	#region 显式属性
	IUnitConverter IUnit.Converter => this.Converter;
	#endregion

	#region 公共方法
	/// <summary>获取指定显示语言的单位名称。</summary>
	/// <param name="culture">显示语言。</param>
	/// <returns>单位名称，缺少名称时返回单位代号。</returns>
	public string GetName(CultureInfo culture)
	{
		var name = Properties.Resources.ResourceManager.GetString($"Unit.{this.Code}.Name", culture);
		return string.IsNullOrEmpty(name) ? this.Code : name;
	}

	/// <summary>按类别枚举内置单位。</summary>
	/// <param name="kind">要筛选的类别。</param>
	/// <returns>该类别的内置定义。</returns>
	public static IEnumerable<Unit> Get(UnitKind kind) => All.Where(unit => unit.Kind == kind);

	/// <summary>按不区分大小写的稳定代号查找单位。</summary>
	/// <param name="code">单位的业务代号。</param>
	/// <param name="unit">返回匹配的内置单位。</param>
	/// <returns>找到单位时返回真。</returns>
	public static bool TryGet(string code, out Unit unit) => TryParse(code, out unit);

	/// <summary>在已识别的同类计量单位之间换算。</summary>
	/// <param name="value">来源数值。</param>
	/// <param name="source">来源单位代号。</param>
	/// <param name="target">目标单位代号。</param>
	/// <param name="result">换算后的数值。</param>
	/// <returns>两个代号存在且可以换算时返回真。</returns>
	public static bool TryConvert(double value, string source, string target, out double result)
	{
		result = default;

		return
			TryGet(source, out var from) &&
			TryGet(target, out var to) &&
			from.TryConvert(value, to, out result);
	}

	/// <summary>将数值转换为同类单位，以该类别的基准单位为中介。</summary>
	/// <param name="value">来源单位的数值。</param>
	/// <param name="target">同类目标单位。</param>
	/// <param name="result">换算后的数值。</param>
	/// <returns>成功得到有限结果时返回真。</returns>
	public bool TryConvert(double value, Unit target, out double result)
	{
		var converted = this.Convert(value, target);
		result = converted.GetValueOrDefault();
		return converted.HasValue;
	}

	/// <summary>以双精度将数值换算至另一个内置单位。</summary>
	/// <param name="value">来源数值。</param>
	/// <param name="target">目标单位。</param>
	/// <returns>换算成功时返回有限的目标数值，否则返回空值。</returns>
	public double? Convert(double value, Unit target) => this.Converter.Convert(value, this, target);

	/// <summary>以双精度进行换算，再返回单精度结果。</summary>
	/// <param name="value">来源数值。</param>
	/// <param name="target">目标单位。</param>
	/// <returns>换算成功且结果可以用单精度表示时返回目标数值，否则返回空值。</returns>
	public float? Convert(float value, Unit target) => this.Converter.Convert(value, this, target);

	/// <summary>以十进制换算有符号整数，保留结果的小数部分。</summary>
	/// <param name="value">来源数值。</param>
	/// <param name="target">目标单位。</param>
	/// <returns>目标数值，量的类别不同时返回空值。</returns>
	public decimal? Convert(long value, Unit target) => this.Convert((decimal)value, target);

	/// <summary>以十进制换算无符号整数，保留结果的小数部分。</summary>
	/// <param name="value">来源数值。</param>
	/// <param name="target">目标单位。</param>
	/// <returns>目标数值，量的类别不同时返回空值。</returns>
	public decimal? Convert(ulong value, Unit target) => this.Convert((decimal)value, target);

	// 以十进制执行数量换算，避免将商品数量或金额转换为 double。
	/// <summary>以十进制将数值换算至另一个内置单位。</summary>
	/// <param name="value">来源数值。</param>
	/// <param name="target">目标单位。</param>
	/// <returns>目标数值，量的类别不同时返回空值。</returns>
	public decimal? Convert(decimal value, Unit target) => this.Converter.Convert(value, this, target);
	#endregion

	#region 解析方法
	/// <summary>按大小写无关的稳定代号解析内置计量单位。</summary>
	/// <param name="text">待解析的单位代号。</param>
	/// <returns>对应的内置单位。</returns>
	/// <exception cref="FormatException">代号为空或未在内置目录中收录。</exception>
	public static Unit Parse(string text) => Parse(text.AsSpan());

	/// <summary>按大小写无关的稳定代号解析内置计量单位。</summary>
	/// <param name="text">包含单位代号的字符片段。</param>
	/// <returns>对应的内置单位。</returns>
	/// <exception cref="FormatException">代号为空或未在内置目录中收录。</exception>
	public static Unit Parse(ReadOnlySpan<char> text) => TryParse(text, out var unit) ? unit : throw new FormatException(Properties.Resources.InvalidFormat_Message);

	/// <summary>尝试按稳定代号解析内置计量单位。</summary>
	/// <param name="text">待解析的单位代号。</param>
	/// <param name="unit">成功时返回对应的内置单位，失败时为空引用。</param>
	/// <returns>代号存在时返回真。</returns>
	public static bool TryParse(string text, out Unit unit) => TryParse(text.AsSpan(), out unit);

	/// <summary>尝试按稳定代号解析内置计量单位。</summary>
	/// <param name="text">包含单位代号的字符片段。</param>
	/// <param name="unit">成功时返回对应的内置单位，失败时为空引用。</param>
	/// <returns>代号存在时返回真。</returns>
	public static bool TryParse(ReadOnlySpan<char> text, out Unit unit) => _codes.Value.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(text, out unit);

	static Unit IParsable<Unit>.Parse(string text, IFormatProvider provider) => Parse(text);
	static bool IParsable<Unit>.TryParse(string text, IFormatProvider provider, out Unit result) => TryParse(text, out result);
	static Unit ISpanParsable<Unit>.Parse(ReadOnlySpan<char> text, IFormatProvider provider) => Parse(text);
	static bool ISpanParsable<Unit>.TryParse(ReadOnlySpan<char> text, IFormatProvider provider, out Unit result) => TryParse(text, out result);
	#endregion

	#region 相等比较
	public bool Equals(Unit other) => other is not null && StringComparer.OrdinalIgnoreCase.Equals(this.Code, other.Code);
	public override bool Equals(object obj) => this.Equals(obj as Unit);
	public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(this.Code);
	public static bool operator ==(Unit left, Unit right) => left is null ? right is null : left.Equals(right);
	public static bool operator !=(Unit left, Unit right) => !(left == right);
	#endregion

	#region 重写方法
	public override string ToString() => this.Code;
	#endregion
}
