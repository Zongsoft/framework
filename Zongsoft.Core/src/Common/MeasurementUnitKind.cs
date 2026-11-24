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

namespace Zongsoft.Common;

/// <summary>计量单位所属的物理量类别。既有类别保留其持久化编号。</summary>
public enum MeasurementUnitKind : byte
{
	/// <summary>未指定类别。</summary>
	None = 0,
	/// <summary>面积。</summary>
	Area = 1,
	/// <summary>长度。</summary>
	Length = 2,
	/// <summary>质量。</summary>
	Weight = 3,
	/// <summary>体积。</summary>
	Volume = 4,
	/// <summary>时间。</summary>
	Time = 5,
	/// <summary>热力学温度。</summary>
	Temperature = 6,
	/// <summary>电流。</summary>
	ElectricCurrent = 7,
	/// <summary>物质的量。</summary>
	AmountOfSubstance = 8,
	/// <summary>发光强度。</summary>
	LuminousIntensity = 9,
	/// <summary>速度。</summary>
	Speed = 10,
	/// <summary>加速度。</summary>
	Acceleration = 11,
	/// <summary>频率。</summary>
	Frequency = 12,
	/// <summary>力。</summary>
	Force = 13,
	/// <summary>压力。</summary>
	Pressure = 14,
	/// <summary>能量。</summary>
	Energy = 15,
	/// <summary>功率。</summary>
	Power = 16,
	/// <summary>平面角。</summary>
	Angle = 17,
	/// <summary>立体角。</summary>
	SolidAngle = 18,
	/// <summary>电压。</summary>
	Voltage = 19,
	/// <summary>电阻。</summary>
	Resistance = 20,
	/// <summary>电荷。</summary>
	Charge = 21,
	/// <summary>电容。</summary>
	Capacitance = 22,
	/// <summary>电导。</summary>
	Conductance = 23,
	/// <summary>电感。</summary>
	Inductance = 24,
	/// <summary>磁通量。</summary>
	MagneticFlux = 25,
	/// <summary>磁通密度。</summary>
	MagneticFluxDensity = 26,
	/// <summary>光通量。</summary>
	LuminousFlux = 27,
	/// <summary>照度。</summary>
	Illuminance = 28,
	/// <summary>放射性活度。</summary>
	Radioactivity = 29,
	/// <summary>吸收剂量。</summary>
	AbsorbedDose = 30,
	/// <summary>剂量当量。</summary>
	EquivalentDose = 31,
	/// <summary>催化活性。</summary>
	CatalyticActivity = 32,
	/// <summary>密度。</summary>
	Density = 33,
}
