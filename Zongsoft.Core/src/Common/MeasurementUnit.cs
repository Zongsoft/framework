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
using System.Collections.Generic;

namespace Zongsoft.Common;

/// <summary>由稳定代号标识的只读计量单位定义。</summary>
/// <remarks>
/// <para>
///		<see cref="Code"/> 采用联合国欧洲经济委员会（UNECE）<see href="https://unece.org/trade/uncefact/cl-recommendations">第 20 号建议《国际贸易计量单位代码》</see>中的通用代码。
///		例如，<see href="https://unece.org/fileadmin/DAM/cefact/recommendations/rec20/rec20_rev3_Annex3e.pdf">附录 III（按代码排列）</see>将纳米列为 <c>C45</c>，其单位符号为 <c>nm</c>。
///		中国大陆市斤使用项目自定义代码 <c>CN-JIN</c>，每市斤为 500 克。
/// </para>
/// <para>
///		国际单位制（SI）的单位定义、词头及标准符号参见国际计量局（BIPM）的<see href="https://www.bipm.org/en/publications/si-brochure">《国际单位制手册》</see>。
///		<see cref="Symbol"/> 的显示形式可使用 <see href="https://www.unicode.org/charts/PDF/U3300.pdf">Unicode 中日韩兼容字符表</see>中的单字符，例如纳米的 <c>㎚</c>（U+339A）。
///	</para>
/// </remarks>
public sealed partial class MeasurementUnit : ISpanParsable<MeasurementUnit>
{
	#region 私有变量
	private readonly double _scale;
	private readonly double _offset;
	#endregion

	#region 构造函数
	private MeasurementUnit(string code, MeasurementUnitKind kind, string symbol, double scale, double offset = 0)
	{
		this.Code = code;
		this.Kind = kind;
		this.Symbol = symbol;

		_scale = scale;
		_offset = offset;
	}
	#endregion

	#region 公共属性
	/// <summary>获取单位的稳定代号。</summary>
	public string Code { get; }
	/// <summary>获取该单位所测的量。</summary>
	public MeasurementUnitKind Kind { get; }
	/// <summary>获取单位的显示符号，优先使用单个 Unicode 字符。</summary>
	public string Symbol { get; }
	/// <summary>获取当前界面语言的单位名称。</summary>
	public string Name => Properties.Resources.ResourceManager.GetString($"Unit.{this.Code}.Name");

	/// <summary>获取全部内置单位。</summary>
	public static IReadOnlyList<MeasurementUnit> All => Catalog.All;
	#endregion

	#region 公共方法
	/// <summary>按类别枚举内置单位。</summary>
	/// <param name="kind">要筛选的类别。</param>
	/// <returns>该类别的内置定义。</returns>
	public static IEnumerable<MeasurementUnit> GetUnits(MeasurementUnitKind kind) => All.Where(unit => unit.Kind == kind);

	/// <summary>按不区分大小写的稳定代号查找单位。</summary>
	/// <param name="code">单位的业务代号。</param>
	/// <param name="unit">返回匹配的内置单位。</param>
	/// <returns>找到单位时返回真。</returns>
	public static bool TryGet(string code, out MeasurementUnit unit) => TryParse(code, out unit);

	/// <summary>在已识别的同类计量单位之间换算。</summary>
	/// <param name="value">来源数值。</param>
	/// <param name="sourceCode">来源单位代号。</param>
	/// <param name="targetCode">目标单位代号。</param>
	/// <param name="result">换算后的数值。</param>
	/// <returns>两个代号存在且可以换算时返回真。</returns>
	public static bool TryConvert(double value, string sourceCode, string targetCode, out double result)
	{
		result = default;

		return
			TryGet(sourceCode, out var source) &&
			TryGet(targetCode, out var target) &&
			source.TryConvert(value, target, out result);
	}

	/// <summary>将数值转换为同类单位，以该类别的基准单位为中介。</summary>
	/// <param name="value">来源单位的数值。</param>
	/// <param name="target">同类目标单位。</param>
	/// <param name="result">换算后的数值。</param>
	/// <returns>成功得到有限结果时返回真。</returns>
	public bool TryConvert(double value, MeasurementUnit target, out double result)
	{
		result = default;

		if(target == null || this.Kind != target.Kind || !double.IsFinite(value))
			return false;

		var converted = value * (_scale / target._scale) + (_offset - target._offset) / target._scale;
		if(!double.IsFinite(converted))
			return false;

		result = converted;
		return true;
	}
	#endregion

	#region 解析方法
	/// <summary>按大小写无关的稳定代号解析内置计量单位。</summary>
	/// <param name="text">待解析的单位代号。</param>
	/// <returns>对应的内置单位。</returns>
	/// <exception cref="FormatException">代号为空或未在内置目录中收录。</exception>
	public static MeasurementUnit Parse(string text) => Parse(text.AsSpan());

	/// <summary>按大小写无关的稳定代号解析内置计量单位。</summary>
	/// <param name="text">包含单位代号的字符片段。</param>
	/// <returns>对应的内置单位。</returns>
	/// <exception cref="FormatException">代号为空或未在内置目录中收录。</exception>
	public static MeasurementUnit Parse(ReadOnlySpan<char> text) => TryParse(text, out var unit) ? unit : throw new FormatException(Properties.Resources.InvalidFormat_Message);

	/// <summary>尝试按稳定代号解析内置计量单位。</summary>
	/// <param name="text">待解析的单位代号。</param>
	/// <param name="unit">成功时返回对应的内置单位，失败时为空引用。</param>
	/// <returns>代号存在时返回真。</returns>
	public static bool TryParse(string text, out MeasurementUnit unit) => TryParse(text.AsSpan(), out unit);

	/// <summary>尝试按稳定代号解析内置计量单位。</summary>
	/// <param name="text">包含单位代号的字符片段。</param>
	/// <param name="unit">成功时返回对应的内置单位，失败时为空引用。</param>
	/// <returns>代号存在时返回真。</returns>
	public static bool TryParse(ReadOnlySpan<char> text, out MeasurementUnit unit) => Catalog.Codes.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(text, out unit);

	static MeasurementUnit IParsable<MeasurementUnit>.Parse(string text, IFormatProvider provider) => Parse(text);
	static bool IParsable<MeasurementUnit>.TryParse(string text, IFormatProvider provider, out MeasurementUnit result) => TryParse(text, out result);
	static MeasurementUnit ISpanParsable<MeasurementUnit>.Parse(ReadOnlySpan<char> text, IFormatProvider provider) => Parse(text);
	static bool ISpanParsable<MeasurementUnit>.TryParse(ReadOnlySpan<char> text, IFormatProvider provider, out MeasurementUnit result) => TryParse(text, out result);
	#endregion

	#region 重写方法
	public override string ToString() => this.Code;
	#endregion
}
