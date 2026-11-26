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
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace Zongsoft.Quantities;

/// <summary>提供同类单位按比例和偏移量换算的公共实现。</summary>
public abstract class UnitConverterBase : IUnitConverter
{
	#region 成员字段
	private readonly Dictionary<string, Parameters> _parameters;
	#endregion

	#region 构造函数
	protected UnitConverterBase(UnitKind kind) : this(kind, []) { }

	/// <summary>按单位代号登记本类单位相对于基准单位的换算规则。</summary>
	/// <param name="kind">换算器处理的单位类别。</param>
	/// <param name="rules">单位代号及其换算参数。</param>
	protected UnitConverterBase(UnitKind kind, params (string Code, Parameters Rule)[] rules)
	{
		this.Kind = kind;
		_parameters = new(rules.Length, StringComparer.OrdinalIgnoreCase);

		foreach(var (code, rule) in rules)
			_parameters.Add(code, rule);
	}
	#endregion

	#region 公共属性
	/// <summary>获取换算器处理的单位类别。</summary>
	public UnitKind Kind { get; }
	#endregion

	#region 公共方法
	/// <summary>按来源数值类型换算数量。</summary>
	/// <param name="quantity">来源数量。</param>
	/// <param name="target">目标单位。</param>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>以目标单位表示的数量，无法换算时为空。</returns>
	public virtual ValueTask<Quantity?> ConvertAsync(Quantity quantity, IUnit target, CancellationToken cancellation = default)
	{
		cancellation.ThrowIfCancellationRequested();

		object number;
		if(quantity.Value is float or double)
			number = this.Convert(System.Convert.ToDouble(quantity.Value), quantity.Unit, target);
		else
			number = this.Convert(System.Convert.ToDecimal(quantity.Value), quantity.Unit, target);

		return ValueTask.FromResult<Quantity?>(number == null ? null : new Quantity(Quantity.PreserveType(quantity.Value, number), target));
	}

	/// <summary>以十进制换算有符号整数，保留结果的小数部分。</summary>
	/// <param name="value">以来源单位表示的数值。</param>
	/// <param name="source">来源单位。</param>
	/// <param name="target">目标单位。</param>
	/// <returns>以目标单位表示的数值，无法换算时为空。</returns>
	public decimal? Convert(long value, IUnit source, IUnit target) => this.Convert((decimal)value, source, target);

	/// <summary>以十进制换算无符号整数，保留结果的小数部分。</summary>
	/// <param name="value">以来源单位表示的数值。</param>
	/// <param name="source">来源单位。</param>
	/// <param name="target">目标单位。</param>
	/// <returns>以目标单位表示的数值，无法换算时为空。</returns>
	public decimal? Convert(ulong value, IUnit source, IUnit target) => this.Convert((decimal)value, source, target);

	/// <summary>以双精度进行换算，返回可表示的单精度结果。</summary>
	/// <param name="value">以来源单位表示的数值。</param>
	/// <param name="source">来源单位。</param>
	/// <param name="target">目标单位。</param>
	/// <returns>以目标单位表示的数值，无法换算时为空。</returns>
	public float? Convert(float value, IUnit source, IUnit target)
	{
		if(this.Convert((double)value, source, target) is not double result || Math.Abs(result) > float.MaxValue)
			return null;

		var converted = (float)result;
		return converted == 0 && result != 0 ? null : converted;
	}

	/// <summary>以双精度换算数值，单位不适用或结果非有限时返回空值。</summary>
	/// <param name="value">以来源单位表示的数值。</param>
	/// <param name="source">来源单位。</param>
	/// <param name="target">目标单位。</param>
	/// <returns>以目标单位表示的数值，无法换算时为空。</returns>
	public virtual double? Convert(double value, IUnit source, IUnit target)
	{
		if(!double.IsFinite(value) || !this.TryGetParameters(source, out var from) || !this.TryGetParameters(target, out var to))
			return null;

		var result = value * (from.Scale / to.Scale) + (from.Offset - to.Offset) / to.Scale;
		return double.IsFinite(result) ? result : null;
	}

	/// <summary>以十进制换算数值，单位不适用时返回空值。</summary>
	/// <param name="value">以来源单位表示的数值。</param>
	/// <param name="source">来源单位。</param>
	/// <param name="target">目标单位。</param>
	/// <returns>以目标单位表示的数值，无法换算时为空。</returns>
	public virtual decimal? Convert(decimal value, IUnit source, IUnit target)
	{
		if(!this.TryGetParameters(source, out var from) || !this.TryGetParameters(target, out var to))
			return null;

		if(ReferenceEquals(source, target))
			return value;

		try
		{
			var basis = (value - from.Origin) * from.Factor / from.Divisor + (from.Basis - to.Basis);
			return basis * to.Divisor / to.Factor + to.Origin;
		}
		catch(OverflowException)
		{
			// 合并比例后直接换算，避免中间值超出 decimal 范围。
			var numerator = from.Factor * to.Divisor;
			var denominator = from.Divisor * to.Factor;
			var offset = (from.Basis - to.Basis) * to.Divisor / to.Factor + to.Origin - from.Origin * numerator / denominator;

			if(numerator > denominator)
			{
				var scale = numerator / denominator;
				return (value + offset / scale) * scale;
			}

			return value / (denominator / numerator) + offset;
		}
	}
	#endregion

	#region 保护方法
	/// <summary>获取此类别下指定单位的换算参数。派生类可覆盖此方法以支持扩展单位。</summary>
	/// <param name="unit">待查询的单位。</param>
	/// <param name="parameters">单位的比例和偏移参数。</param>
	/// <returns>找到换算参数时返回真。</returns>
	protected virtual bool TryGetParameters(IUnit unit, out Parameters parameters)
	{
		parameters = default;
		if(unit is Unit standard)
			return standard.Kind == this.Kind && standard.Converter._parameters.TryGetValue(standard.Code, out parameters);

		return unit is not null && _parameters.TryGetValue(unit.Code, out parameters);
	}
	#endregion

	#region 嵌套结构
	/// <summary>按 (value − origin) × factor / divisor + basis 将单位值映射到基准值。</summary>
	protected internal readonly struct Parameters
	{
		public Parameters(decimal factor, decimal divisor = 1, decimal origin = 0, decimal basis = 0)
		{
			ArgumentOutOfRangeException.ThrowIfZero(factor);
			ArgumentOutOfRangeException.ThrowIfZero(divisor);

			this.Factor = factor;
			this.Divisor = divisor;
			this.Origin = origin;
			this.Basis = basis;
			this.Scale = (double)factor / (double)divisor;
			this.Offset = (double)basis - (double)origin * this.Scale;
		}

		public readonly decimal Factor, Divisor, Origin, Basis;
		internal readonly double Scale, Offset;
	}
	#endregion
}
