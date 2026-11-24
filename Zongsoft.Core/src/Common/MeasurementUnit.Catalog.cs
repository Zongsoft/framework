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
using System.Collections.Frozen;
using System.Collections.Generic;

namespace Zongsoft.Common;

public sealed partial class MeasurementUnit
{
	/// <summary>面积单位。</summary>
	public static class Area
	{
		/// <summary>平方米（MTK）。</summary>
		public static readonly MeasurementUnit SquareMeter = new("MTK", MeasurementUnitKind.Area, "㎡", 1);

		/// <summary>平方分米（DMK）。</summary>
		public static readonly MeasurementUnit SquareDecimeter = new("DMK", MeasurementUnitKind.Area, "㍸", 0.01);

		/// <summary>平方厘米（CMK）。</summary>
		public static readonly MeasurementUnit SquareCentimeter = new("CMK", MeasurementUnitKind.Area, "㎠", 0.0001);

		/// <summary>平方毫米（MMK）。</summary>
		public static readonly MeasurementUnit SquareMillimeter = new("MMK", MeasurementUnitKind.Area, "㎟", 1e-6);

		/// <summary>平方千米（KMK）。</summary>
		public static readonly MeasurementUnit SquareKilometer = new("KMK", MeasurementUnitKind.Area, "㎢", 1e6);

		/// <summary>公顷（HAR）。</summary>
		public static readonly MeasurementUnit Hectare = new("HAR", MeasurementUnitKind.Area, "㏊", 1e4);
	}

	/// <summary>长度单位。</summary>
	public static class Length
	{
		/// <summary>米（MTR）。</summary>
		public static readonly MeasurementUnit Meter = new("MTR", MeasurementUnitKind.Length, "m", 1);

		/// <summary>分米（DMT）。</summary>
		public static readonly MeasurementUnit Decimeter = new("DMT", MeasurementUnitKind.Length, "㍷", 0.1);

		/// <summary>厘米（CMT）。</summary>
		public static readonly MeasurementUnit Centimeter = new("CMT", MeasurementUnitKind.Length, "㎝", 0.01);

		/// <summary>毫米（MMT）。</summary>
		public static readonly MeasurementUnit Millimeter = new("MMT", MeasurementUnitKind.Length, "㎜", 0.001);

		/// <summary>千米（KMT）。</summary>
		public static readonly MeasurementUnit Kilometer = new("KMT", MeasurementUnitKind.Length, "㎞", 1000);

		/// <summary>微米（4H）。</summary>
		public static readonly MeasurementUnit Micrometer = new("4H", MeasurementUnitKind.Length, "㎛", 1e-6);

		/// <summary>纳米（C45）。</summary>
		public static readonly MeasurementUnit Nanometer = new("C45", MeasurementUnitKind.Length, "㎚", 1e-9);

		/// <summary>英寸（INH）。</summary>
		public static readonly MeasurementUnit Inch = new("INH", MeasurementUnitKind.Length, "㏌", 0.0254);

		/// <summary>英尺（FOT）。</summary>
		public static readonly MeasurementUnit Foot = new("FOT", MeasurementUnitKind.Length, "ft", 0.3048);

		/// <summary>码（YRD）。</summary>
		public static readonly MeasurementUnit Yard = new("YRD", MeasurementUnitKind.Length, "yd", 0.9144);

		/// <summary>英里（SMI）。</summary>
		public static readonly MeasurementUnit Mile = new("SMI", MeasurementUnitKind.Length, "mi", 1609.344);
	}

	/// <summary>质量单位。</summary>
	public static class Weight
	{
		/// <summary>克（GRM）。</summary>
		public static readonly MeasurementUnit Gram = new("GRM", MeasurementUnitKind.Weight, "g", 0.001);

		/// <summary>千克（KGM）。</summary>
		public static readonly MeasurementUnit Kilogram = new("KGM", MeasurementUnitKind.Weight, "㎏", 1);

		/// <summary>厘克（CGM）。</summary>
		public static readonly MeasurementUnit Centigram = new("CGM", MeasurementUnitKind.Weight, "cg", 1e-5);

		/// <summary>毫克（MGM）。</summary>
		public static readonly MeasurementUnit Milligram = new("MGM", MeasurementUnitKind.Weight, "㎎", 1e-6);

		/// <summary>吨（TNE）。</summary>
		public static readonly MeasurementUnit Tonne = new("TNE", MeasurementUnitKind.Weight, "t", 1000);

		/// <summary>市斤（CN-JIN）。</summary>
		public static readonly MeasurementUnit ChineseJin = new("CN-JIN", MeasurementUnitKind.Weight, '斤'.ToString(), 0.5);

		/// <summary>磅（LBR）。</summary>
		public static readonly MeasurementUnit Pound = new("LBR", MeasurementUnitKind.Weight, "lb", 0.45359237);

		/// <summary>常衡盎司（ONZ）。</summary>
		public static readonly MeasurementUnit AvoirdupoisOunce = new("ONZ", MeasurementUnitKind.Weight, "oz", 0.028349523125);

		/// <summary>微克（MC）。</summary>
		public static readonly MeasurementUnit Microgram = new("MC", MeasurementUnitKind.Weight, "㎍", 1e-9);
	}

	/// <summary>体积单位。</summary>
	public static class Volume
	{
		/// <summary>立方米（MTQ）。</summary>
		public static readonly MeasurementUnit CubicMeter = new("MTQ", MeasurementUnitKind.Volume, "㎥", 1);

		/// <summary>立方分米（DMQ）。</summary>
		public static readonly MeasurementUnit CubicDecimeter = new("DMQ", MeasurementUnitKind.Volume, "㍹", 0.001);

		/// <summary>立方厘米（CMQ）。</summary>
		public static readonly MeasurementUnit CubicCentimeter = new("CMQ", MeasurementUnitKind.Volume, "㎤", 1e-6);

		/// <summary>立方毫米（MMQ）。</summary>
		public static readonly MeasurementUnit CubicMillimeter = new("MMQ", MeasurementUnitKind.Volume, "㎣", 1e-9);

		/// <summary>升（LTR）。</summary>
		public static readonly MeasurementUnit Liter = new("LTR", MeasurementUnitKind.Volume, "L", 0.001);

		/// <summary>毫升（MLT）。</summary>
		public static readonly MeasurementUnit Milliliter = new("MLT", MeasurementUnitKind.Volume, "㎖", 1e-6);

		/// <summary>厘升（CLT）。</summary>
		public static readonly MeasurementUnit Centiliter = new("CLT", MeasurementUnitKind.Volume, "cL", 1e-5);

		/// <summary>分升（DLT）。</summary>
		public static readonly MeasurementUnit Deciliter = new("DLT", MeasurementUnitKind.Volume, "㎗", 0.0001);
	}

	/// <summary>时间单位。</summary>
	public static class Time
	{
		/// <summary>秒（SEC）。</summary>
		public static readonly MeasurementUnit Second = new("SEC", MeasurementUnitKind.Time, "s", 1);

		/// <summary>分钟（MIN）。</summary>
		public static readonly MeasurementUnit Minute = new("MIN", MeasurementUnitKind.Time, "min", 60);

		/// <summary>小时（HUR）。</summary>
		public static readonly MeasurementUnit Hour = new("HUR", MeasurementUnitKind.Time, "h", 3600);

		/// <summary>天（DAY）。</summary>
		public static readonly MeasurementUnit Day = new("DAY", MeasurementUnitKind.Time, "d", 86400);

		/// <summary>周（WEE）。</summary>
		public static readonly MeasurementUnit Week = new("WEE", MeasurementUnitKind.Time, "wk", 604800);

		/// <summary>毫秒（C26）。</summary>
		public static readonly MeasurementUnit Millisecond = new("C26", MeasurementUnitKind.Time, "㎳", 0.001);

		/// <summary>微秒（B98）。</summary>
		public static readonly MeasurementUnit Microsecond = new("B98", MeasurementUnitKind.Time, "㎲", 1e-6);

		/// <summary>纳秒（C47）。</summary>
		public static readonly MeasurementUnit Nanosecond = new("C47", MeasurementUnitKind.Time, "㎱", 1e-9);
	}

	/// <summary>热力学温度单位。</summary>
	public static class Temperature
	{
		/// <summary>开尔文（KEL）。</summary>
		public static readonly MeasurementUnit Kelvin = new("KEL", MeasurementUnitKind.Temperature, "K", 1);

		/// <summary>摄氏度（CEL）。</summary>
		public static readonly MeasurementUnit Celsius = new("CEL", MeasurementUnitKind.Temperature, "℃", 1, 273.15);

		/// <summary>华氏度（FAH）。</summary>
		public static readonly MeasurementUnit Fahrenheit = new("FAH", MeasurementUnitKind.Temperature, "℉", 5d / 9d, 273.15d - 32d * 5d / 9d);
	}

	/// <summary>电流单位。</summary>
	public static class ElectricCurrent
	{
		/// <summary>安培（AMP）。</summary>
		public static readonly MeasurementUnit Ampere = new("AMP", MeasurementUnitKind.ElectricCurrent, "A", 1);

		/// <summary>毫安（4K）。</summary>
		public static readonly MeasurementUnit Milliampere = new("4K", MeasurementUnitKind.ElectricCurrent, "㎃", 0.001);
	}

	/// <summary>物质的量单位。</summary>
	public static class AmountOfSubstance
	{
		/// <summary>摩尔（C34）。</summary>
		public static readonly MeasurementUnit Mole = new("C34", MeasurementUnitKind.AmountOfSubstance, "㏖", 1);
	}

	/// <summary>发光强度单位。</summary>
	public static class LuminousIntensity
	{
		/// <summary>坎德拉（CDL）。</summary>
		public static readonly MeasurementUnit Candela = new("CDL", MeasurementUnitKind.LuminousIntensity, "㏅", 1);
	}

	/// <summary>速度单位。</summary>
	public static class Speed
	{
		/// <summary>米每秒（MTS）。</summary>
		public static readonly MeasurementUnit MeterPerSecond = new("MTS", MeasurementUnitKind.Speed, "㎧", 1);

		/// <summary>千米每小时（KMH）。</summary>
		public static readonly MeasurementUnit KilometerPerHour = new("KMH", MeasurementUnitKind.Speed, "㎞/h", 1d / 3.6d);
	}

	/// <summary>加速度单位。</summary>
	public static class Acceleration
	{
		/// <summary>米每二次方秒（MSK）。</summary>
		public static readonly MeasurementUnit MeterPerSecondSquared = new("MSK", MeasurementUnitKind.Acceleration, "㎨", 1);
	}

	/// <summary>频率单位。</summary>
	public static class Frequency
	{
		/// <summary>赫兹（HTZ）。</summary>
		public static readonly MeasurementUnit Hertz = new("HTZ", MeasurementUnitKind.Frequency, "㎐", 1);

		/// <summary>千赫兹（KHZ）。</summary>
		public static readonly MeasurementUnit Kilohertz = new("KHZ", MeasurementUnitKind.Frequency, "㎑", 1000);

		/// <summary>兆赫兹（MHZ）。</summary>
		public static readonly MeasurementUnit Megahertz = new("MHZ", MeasurementUnitKind.Frequency, "㎒", 1e6);

		/// <summary>吉赫兹（A86）。</summary>
		public static readonly MeasurementUnit Gigahertz = new("A86", MeasurementUnitKind.Frequency, "㎓", 1e9);
	}

	/// <summary>力单位。</summary>
	public static class Force
	{
		/// <summary>牛顿（NEW）。</summary>
		public static readonly MeasurementUnit Newton = new("NEW", MeasurementUnitKind.Force, "N", 1);

		/// <summary>千牛（B47）。</summary>
		public static readonly MeasurementUnit Kilonewton = new("B47", MeasurementUnitKind.Force, "kN", 1000);
	}

	/// <summary>压力单位。</summary>
	public static class Pressure
	{
		/// <summary>帕斯卡（PAL）。</summary>
		public static readonly MeasurementUnit Pascal = new("PAL", MeasurementUnitKind.Pressure, "㎩", 1);

		/// <summary>百帕（A97）。</summary>
		public static readonly MeasurementUnit Hectopascal = new("A97", MeasurementUnitKind.Pressure, "㍱", 100);

		/// <summary>千帕（KPA）。</summary>
		public static readonly MeasurementUnit Kilopascal = new("KPA", MeasurementUnitKind.Pressure, "㎪", 1000);

		/// <summary>兆帕（MPA）。</summary>
		public static readonly MeasurementUnit Megapascal = new("MPA", MeasurementUnitKind.Pressure, "㎫", 1e6);

		/// <summary>巴（BAR）。</summary>
		public static readonly MeasurementUnit Bar = new("BAR", MeasurementUnitKind.Pressure, "㍴", 100000);
	}

	/// <summary>能量单位。</summary>
	public static class Energy
	{
		/// <summary>焦耳（JOU）。</summary>
		public static readonly MeasurementUnit Joule = new("JOU", MeasurementUnitKind.Energy, "J", 1);

		/// <summary>千焦（KJO）。</summary>
		public static readonly MeasurementUnit Kilojoule = new("KJO", MeasurementUnitKind.Energy, "kJ", 1000);

		/// <summary>兆焦（3B）。</summary>
		public static readonly MeasurementUnit Megajoule = new("3B", MeasurementUnitKind.Energy, "MJ", 1e6);

		/// <summary>千瓦时（KWH）。</summary>
		public static readonly MeasurementUnit KilowattHour = new("KWH", MeasurementUnitKind.Energy, "㎾·h", 3.6e6);
	}

	/// <summary>功率单位。</summary>
	public static class Power
	{
		/// <summary>瓦特（WTT）。</summary>
		public static readonly MeasurementUnit Watt = new("WTT", MeasurementUnitKind.Power, "W", 1);

		/// <summary>千瓦（KWT）。</summary>
		public static readonly MeasurementUnit Kilowatt = new("KWT", MeasurementUnitKind.Power, "㎾", 1000);

		/// <summary>兆瓦（MAW）。</summary>
		public static readonly MeasurementUnit Megawatt = new("MAW", MeasurementUnitKind.Power, "㎿", 1e6);
	}

	/// <summary>平面角单位。</summary>
	public static class Angle
	{
		/// <summary>弧度（C81）。</summary>
		public static readonly MeasurementUnit Radian = new("C81", MeasurementUnitKind.Angle, "㎭", 1);

		/// <summary>度（DD）。</summary>
		public static readonly MeasurementUnit Degree = new("DD", MeasurementUnitKind.Angle, "°", Math.PI / 180);

		/// <summary>角分（D61）。</summary>
		public static readonly MeasurementUnit Arcminute = new("D61", MeasurementUnitKind.Angle, "′", Math.PI / 10800);

		/// <summary>角秒（D62）。</summary>
		public static readonly MeasurementUnit Arcsecond = new("D62", MeasurementUnitKind.Angle, "″", Math.PI / 648000);
	}

	/// <summary>立体角单位。</summary>
	public static class SolidAngle
	{
		/// <summary>球面度（D27）。</summary>
		public static readonly MeasurementUnit Steradian = new("D27", MeasurementUnitKind.SolidAngle, "㏛", 1);
	}

	/// <summary>电压单位。</summary>
	public static class Voltage
	{
		/// <summary>伏特（VLT）。</summary>
		public static readonly MeasurementUnit Volt = new("VLT", MeasurementUnitKind.Voltage, "V", 1);

		/// <summary>毫伏（2Z）。</summary>
		public static readonly MeasurementUnit Millivolt = new("2Z", MeasurementUnitKind.Voltage, "㎷", 0.001);

		/// <summary>千伏（KVT）。</summary>
		public static readonly MeasurementUnit Kilovolt = new("KVT", MeasurementUnitKind.Voltage, "㎸", 1000);
	}

	/// <summary>电阻单位。</summary>
	public static class Resistance
	{
		/// <summary>欧姆（OHM）。</summary>
		public static readonly MeasurementUnit Ohm = new("OHM", MeasurementUnitKind.Resistance, 'Ω'.ToString(), 1);
	}

	/// <summary>电荷单位。</summary>
	public static class Charge
	{
		/// <summary>库仑（COU）。</summary>
		public static readonly MeasurementUnit Coulomb = new("COU", MeasurementUnitKind.Charge, "C", 1);
	}

	/// <summary>电容单位。</summary>
	public static class Capacitance
	{
		/// <summary>法拉（FAR）。</summary>
		public static readonly MeasurementUnit Farad = new("FAR", MeasurementUnitKind.Capacitance, "F", 1);
	}

	/// <summary>电导单位。</summary>
	public static class Conductance
	{
		/// <summary>西门子（SIE）。</summary>
		public static readonly MeasurementUnit Siemens = new("SIE", MeasurementUnitKind.Conductance, "S", 1);
	}

	/// <summary>电感单位。</summary>
	public static class Inductance
	{
		/// <summary>亨利（81）。</summary>
		public static readonly MeasurementUnit Henry = new("81", MeasurementUnitKind.Inductance, "H", 1);
	}

	/// <summary>磁通量单位。</summary>
	public static class MagneticFlux
	{
		/// <summary>韦伯（WEB）。</summary>
		public static readonly MeasurementUnit Weber = new("WEB", MeasurementUnitKind.MagneticFlux, "㏝", 1);
	}

	/// <summary>磁通密度单位。</summary>
	public static class MagneticFluxDensity
	{
		/// <summary>特斯拉（D33）。</summary>
		public static readonly MeasurementUnit Tesla = new("D33", MeasurementUnitKind.MagneticFluxDensity, "T", 1);
	}

	/// <summary>光通量单位。</summary>
	public static class LuminousFlux
	{
		/// <summary>流明（LUM）。</summary>
		public static readonly MeasurementUnit Lumen = new("LUM", MeasurementUnitKind.LuminousFlux, "㏐", 1);
	}

	/// <summary>照度单位。</summary>
	public static class Illuminance
	{
		/// <summary>勒克斯（LUX）。</summary>
		public static readonly MeasurementUnit Lux = new("LUX", MeasurementUnitKind.Illuminance, "㏓", 1);
	}

	/// <summary>放射性活度单位。</summary>
	public static class Radioactivity
	{
		/// <summary>贝可勒尔（BQL）。</summary>
		public static readonly MeasurementUnit Becquerel = new("BQL", MeasurementUnitKind.Radioactivity, "㏃", 1);
	}

	/// <summary>吸收剂量单位。</summary>
	public static class AbsorbedDose
	{
		/// <summary>戈瑞（A95）。</summary>
		public static readonly MeasurementUnit Gray = new("A95", MeasurementUnitKind.AbsorbedDose, "㏉", 1);
	}

	/// <summary>剂量当量单位。</summary>
	public static class EquivalentDose
	{
		/// <summary>希沃特（D13）。</summary>
		public static readonly MeasurementUnit Sievert = new("D13", MeasurementUnitKind.EquivalentDose, "㏜", 1);
	}

	/// <summary>催化活性单位。</summary>
	public static class CatalyticActivity
	{
		/// <summary>卡塔尔（KAT）。</summary>
		public static readonly MeasurementUnit Katal = new("KAT", MeasurementUnitKind.CatalyticActivity, "kat", 1);
	}

	/// <summary>密度单位。</summary>
	public static class Density
	{
		/// <summary>千克每立方米（KMQ）。</summary>
		public static readonly MeasurementUnit KilogramPerCubicMeter = new("KMQ", MeasurementUnitKind.Density, "㎏/㎥", 1);

		/// <summary>克每立方厘米（23）。</summary>
		public static readonly MeasurementUnit GramPerCubicCentimeter = new("23", MeasurementUnitKind.Density, "g/㎤", 1000);
	}

	private static class Catalog
	{
		internal static readonly IReadOnlyList<MeasurementUnit> All = Array.AsReadOnly<MeasurementUnit>(
		[
			Area.SquareMeter, Area.SquareDecimeter, Area.SquareCentimeter, Area.SquareMillimeter,
			Area.SquareKilometer, Area.Hectare,
			Length.Meter, Length.Decimeter, Length.Centimeter, Length.Millimeter, Length.Kilometer,
			Length.Micrometer, Length.Nanometer, Length.Inch, Length.Foot, Length.Yard, Length.Mile,
			Weight.Gram, Weight.Kilogram, Weight.Centigram, Weight.Milligram, Weight.Tonne, Weight.ChineseJin,
			Weight.Pound, Weight.AvoirdupoisOunce, Weight.Microgram,
			Volume.CubicMeter, Volume.CubicDecimeter, Volume.CubicCentimeter, Volume.CubicMillimeter,
			Volume.Liter, Volume.Milliliter, Volume.Centiliter, Volume.Deciliter,
			Time.Second, Time.Minute, Time.Hour, Time.Day, Time.Week, Time.Millisecond, Time.Microsecond,
			Time.Nanosecond,
			Temperature.Kelvin, Temperature.Celsius, Temperature.Fahrenheit,
			ElectricCurrent.Ampere, ElectricCurrent.Milliampere,
			AmountOfSubstance.Mole,
			LuminousIntensity.Candela,
			Speed.MeterPerSecond, Speed.KilometerPerHour,
			Acceleration.MeterPerSecondSquared,
			Frequency.Hertz, Frequency.Kilohertz, Frequency.Megahertz, Frequency.Gigahertz,
			Force.Newton, Force.Kilonewton,
			Pressure.Pascal, Pressure.Hectopascal, Pressure.Kilopascal, Pressure.Megapascal, Pressure.Bar,
			Energy.Joule, Energy.Kilojoule, Energy.Megajoule, Energy.KilowattHour,
			Power.Watt, Power.Kilowatt, Power.Megawatt,
			Angle.Radian, Angle.Degree, Angle.Arcminute, Angle.Arcsecond,
			SolidAngle.Steradian,
			Voltage.Volt, Voltage.Millivolt, Voltage.Kilovolt,
			Resistance.Ohm,
			Charge.Coulomb,
			Capacitance.Farad,
			Conductance.Siemens,
			Inductance.Henry,
			MagneticFlux.Weber,
			MagneticFluxDensity.Tesla,
			LuminousFlux.Lumen,
			Illuminance.Lux,
			Radioactivity.Becquerel,
			AbsorbedDose.Gray,
			EquivalentDose.Sievert,
			CatalyticActivity.Katal,
			Density.KilogramPerCubicMeter, Density.GramPerCubicCentimeter,
		]);

		internal static readonly FrozenDictionary<string, MeasurementUnit> Codes =
			All.ToFrozenDictionary(unit => unit.Code, StringComparer.OrdinalIgnoreCase);
	}
}
