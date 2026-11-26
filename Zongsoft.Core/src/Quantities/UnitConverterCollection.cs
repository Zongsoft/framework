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
using System.Collections;
using System.Collections.Generic;

namespace Zongsoft.Quantities;

/// <summary>枚举内置换算器与当前宿主的扩展换算器。</summary>
public sealed class UnitConverterCollection : IReadOnlyCollection<IUnitConverter>
{
	#region 成员字段
	private readonly List<(IServiceProvider Owner, IUnitConverter Item)> _items = [];
	#endregion

	#region 公共字段
	/// <summary>获取面积单位换算器。</summary>
	public readonly UnitConverterBase Area = UnitConverter.Area;
	/// <summary>获取长度单位换算器。</summary>
	public readonly UnitConverterBase Length = UnitConverter.Length;
	/// <summary>获取质量单位换算器。</summary>
	public readonly UnitConverterBase Weight = UnitConverter.Weight;
	/// <summary>获取体积单位换算器。</summary>
	public readonly UnitConverterBase Volume = UnitConverter.Volume;
	/// <summary>获取时间单位换算器。</summary>
	public readonly UnitConverterBase Time = UnitConverter.Time;
	/// <summary>获取热力学温度单位换算器。</summary>
	public readonly UnitConverterBase Temperature = UnitConverter.Temperature;
	/// <summary>获取电流单位换算器。</summary>
	public readonly UnitConverterBase ElectricCurrent = UnitConverter.ElectricCurrent;
	/// <summary>获取物质的量单位换算器。</summary>
	public readonly UnitConverterBase AmountOfSubstance = UnitConverter.AmountOfSubstance;
	/// <summary>获取发光强度单位换算器。</summary>
	public readonly UnitConverterBase LuminousIntensity = UnitConverter.LuminousIntensity;
	/// <summary>获取速度单位换算器。</summary>
	public readonly UnitConverterBase Speed = UnitConverter.Speed;
	/// <summary>获取加速度单位换算器。</summary>
	public readonly UnitConverterBase Acceleration = UnitConverter.Acceleration;
	/// <summary>获取频率单位换算器。</summary>
	public readonly UnitConverterBase Frequency = UnitConverter.Frequency;
	/// <summary>获取力单位换算器。</summary>
	public readonly UnitConverterBase Force = UnitConverter.Force;
	/// <summary>获取压力单位换算器。</summary>
	public readonly UnitConverterBase Pressure = UnitConverter.Pressure;
	/// <summary>获取能量单位换算器。</summary>
	public readonly UnitConverterBase Energy = UnitConverter.Energy;
	/// <summary>获取功率单位换算器。</summary>
	public readonly UnitConverterBase Power = UnitConverter.Power;
	/// <summary>获取平面角单位换算器。</summary>
	public readonly UnitConverterBase Angle = UnitConverter.Angle;
	/// <summary>获取立体角单位换算器。</summary>
	public readonly UnitConverterBase SolidAngle = UnitConverter.SolidAngle;
	/// <summary>获取电压单位换算器。</summary>
	public readonly UnitConverterBase Voltage = UnitConverter.Voltage;
	/// <summary>获取电阻单位换算器。</summary>
	public readonly UnitConverterBase Resistance = UnitConverter.Resistance;
	/// <summary>获取电荷单位换算器。</summary>
	public readonly UnitConverterBase Charge = UnitConverter.Charge;
	/// <summary>获取电容单位换算器。</summary>
	public readonly UnitConverterBase Capacitance = UnitConverter.Capacitance;
	/// <summary>获取电导单位换算器。</summary>
	public readonly UnitConverterBase Conductance = UnitConverter.Conductance;
	/// <summary>获取电感单位换算器。</summary>
	public readonly UnitConverterBase Inductance = UnitConverter.Inductance;
	/// <summary>获取磁通量单位换算器。</summary>
	public readonly UnitConverterBase MagneticFlux = UnitConverter.MagneticFlux;
	/// <summary>获取磁通密度单位换算器。</summary>
	public readonly UnitConverterBase MagneticFluxDensity = UnitConverter.MagneticFluxDensity;
	/// <summary>获取光通量单位换算器。</summary>
	public readonly UnitConverterBase LuminousFlux = UnitConverter.LuminousFlux;
	/// <summary>获取照度单位换算器。</summary>
	public readonly UnitConverterBase Illuminance = UnitConverter.Illuminance;
	/// <summary>获取放射性活度单位换算器。</summary>
	public readonly UnitConverterBase Radioactivity = UnitConverter.Radioactivity;
	/// <summary>获取吸收剂量单位换算器。</summary>
	public readonly UnitConverterBase AbsorbedDose = UnitConverter.AbsorbedDose;
	/// <summary>获取剂量当量单位换算器。</summary>
	public readonly UnitConverterBase EquivalentDose = UnitConverter.EquivalentDose;
	/// <summary>获取催化活性单位换算器。</summary>
	public readonly UnitConverterBase CatalyticActivity = UnitConverter.CatalyticActivity;
	/// <summary>获取密度单位换算器。</summary>
	public readonly UnitConverterBase Density = UnitConverter.Density;
	#endregion

	#region 公共属性
	/// <summary>获取当前有效的单位换算器数量。</summary>
	public int Count => UnitConverter.All.Count + this.GetExtensions(Unit.ServiceProvider).Length;
	#endregion

	#region 公共方法
	/// <summary>注册一个单位换算器，同一实例只添加一次。</summary>
	/// <param name="item">要注册的实例。</param>
	public void Add(IUnitConverter item)
	{
		if(item is not UnitConverter)
			Unit.AddExtension(_items, item);
	}

	/// <summary>移除一个已显式注册的单位换算器。</summary>
	/// <param name="item">要移除的实例。</param>
	/// <returns>成功移除时返回真。</returns>
	public bool Remove(IUnitConverter item) => Unit.RemoveExtension(_items, item);
	#endregion

	#region 枚举遍历
	public IEnumerator<IUnitConverter> GetEnumerator() => UnitConverter.All.Concat<IUnitConverter>(this.GetExtensions(Unit.ServiceProvider)).GetEnumerator();
	IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();
	#endregion

	#region 内部方法
	internal void RemoveOwned(IServiceProvider owner) => Unit.RemoveOwnedExtensions(_items, owner);
	internal IUnitConverter[] GetExtensions(IServiceProvider services) => Array.FindAll(Unit.GetExtensionSnapshot(_items, services), item => item is not UnitConverter);
	#endregion
}
