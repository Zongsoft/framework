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

namespace Zongsoft.Quantities;

public sealed partial class Unit
{
	/// <summary>面积单位。</summary>
	public static class Area
	{
		/// <summary>平方米（m2）。</summary>
		public static readonly Unit SquareMeter = new("m2", Unit.Converters.Area, "㎡");

		/// <summary>平方分米（dm2）。</summary>
		public static readonly Unit SquareDecimeter = new("dm2", Unit.Converters.Area, "㍸");

		/// <summary>平方厘米（cm2）。</summary>
		public static readonly Unit SquareCentimeter = new("cm2", Unit.Converters.Area, "㎠");

		/// <summary>平方毫米（mm2）。</summary>
		public static readonly Unit SquareMillimeter = new("mm2", Unit.Converters.Area, "㎟");

		/// <summary>平方千米（km2）。</summary>
		public static readonly Unit SquareKilometer = new("km2", Unit.Converters.Area, "㎢");

		/// <summary>公顷（ha）。</summary>
		public static readonly Unit Hectare = new("ha", Unit.Converters.Area, "㏊");
	}

	/// <summary>长度单位。</summary>
	public static class Length
	{
		/// <summary>米（m）。</summary>
		public static readonly Unit Meter = new("m", Unit.Converters.Length, "m");

		/// <summary>分米（dm）。</summary>
		public static readonly Unit Decimeter = new("dm", Unit.Converters.Length, "㍷");

		/// <summary>厘米（cm）。</summary>
		public static readonly Unit Centimeter = new("cm", Unit.Converters.Length, "㎝");

		/// <summary>毫米（mm）。</summary>
		public static readonly Unit Millimeter = new("mm", Unit.Converters.Length, "㎜");

		/// <summary>千米（km）。</summary>
		public static readonly Unit Kilometer = new("km", Unit.Converters.Length, "㎞");

		/// <summary>微米（um）。</summary>
		public static readonly Unit Micrometer = new("um", Unit.Converters.Length, "㎛");

		/// <summary>纳米（nm）。</summary>
		public static readonly Unit Nanometer = new("nm", Unit.Converters.Length, "㎚");

		/// <summary>英寸（in）。</summary>
		public static readonly Unit Inch = new("in", Unit.Converters.Length, "㏌");

		/// <summary>英尺（ft）。</summary>
		public static readonly Unit Foot = new("ft", Unit.Converters.Length, "ft");

		/// <summary>码（yd）。</summary>
		public static readonly Unit Yard = new("yd", Unit.Converters.Length, "yd");

		/// <summary>英里（mi）。</summary>
		public static readonly Unit Mile = new("mi", Unit.Converters.Length, "mi");
	}

	/// <summary>质量单位。</summary>
	public static class Weight
	{
		/// <summary>克（g）。</summary>
		public static readonly Unit Gram = new("g", Unit.Converters.Weight, "g");

		/// <summary>千克（kg）。</summary>
		public static readonly Unit Kilogram = new("kg", Unit.Converters.Weight, "㎏", Properties.Resources.Unit_kg_Aliases.Split('|'));

		/// <summary>厘克（cg）。</summary>
		public static readonly Unit Centigram = new("cg", Unit.Converters.Weight, "cg");

		/// <summary>毫克（mg）。</summary>
		public static readonly Unit Milligram = new("mg", Unit.Converters.Weight, "㎎");

		/// <summary>吨（t）。</summary>
		public static readonly Unit Tonne = new("t", Unit.Converters.Weight, "t");

		/// <summary>市斤（jin）。</summary>
		public static readonly Unit ChineseJin = new("jin", Unit.Converters.Weight, '斤'.ToString());

		/// <summary>磅（lb）。</summary>
		public static readonly Unit Pound = new("lb", Unit.Converters.Weight, "lb");

		/// <summary>常衡盎司（oz）。</summary>
		public static readonly Unit AvoirdupoisOunce = new("oz", Unit.Converters.Weight, "oz");

		/// <summary>微克（ug）。</summary>
		public static readonly Unit Microgram = new("ug", Unit.Converters.Weight, "㎍");
	}

	/// <summary>体积单位。</summary>
	public static class Volume
	{
		/// <summary>立方米（m3）。</summary>
		public static readonly Unit CubicMeter = new("m3", Unit.Converters.Volume, "㎥");

		/// <summary>立方分米（dm3）。</summary>
		public static readonly Unit CubicDecimeter = new("dm3", Unit.Converters.Volume, "㍹");

		/// <summary>立方厘米（cm3）。</summary>
		public static readonly Unit CubicCentimeter = new("cm3", Unit.Converters.Volume, "㎤");

		/// <summary>立方毫米（mm3）。</summary>
		public static readonly Unit CubicMillimeter = new("mm3", Unit.Converters.Volume, "㎣");

		/// <summary>升（L）。</summary>
		public static readonly Unit Liter = new("L", Unit.Converters.Volume, "L");

		/// <summary>毫升（mL）。</summary>
		public static readonly Unit Milliliter = new("mL", Unit.Converters.Volume, "㎖");

		/// <summary>厘升（cL）。</summary>
		public static readonly Unit Centiliter = new("cL", Unit.Converters.Volume, "cL");

		/// <summary>分升（dL）。</summary>
		public static readonly Unit Deciliter = new("dL", Unit.Converters.Volume, "㎗");
	}

	/// <summary>时间单位。</summary>
	public static class Time
	{
		/// <summary>秒（s）。</summary>
		public static readonly Unit Second = new("s", Unit.Converters.Time, "s");

		/// <summary>分钟（min）。</summary>
		public static readonly Unit Minute = new("min", Unit.Converters.Time, "min");

		/// <summary>小时（h）。</summary>
		public static readonly Unit Hour = new("h", Unit.Converters.Time, "h");

		/// <summary>天（d）。</summary>
		public static readonly Unit Day = new("d", Unit.Converters.Time, "d");

		/// <summary>周（wk）。</summary>
		public static readonly Unit Week = new("wk", Unit.Converters.Time, "wk");

		/// <summary>毫秒（ms）。</summary>
		public static readonly Unit Millisecond = new("ms", Unit.Converters.Time, "㎳");

		/// <summary>微秒（us）。</summary>
		public static readonly Unit Microsecond = new("us", Unit.Converters.Time, "㎲");

		/// <summary>纳秒（ns）。</summary>
		public static readonly Unit Nanosecond = new("ns", Unit.Converters.Time, "㎱");
	}

	/// <summary>热力学温度单位。</summary>
	public static class Temperature
	{
		/// <summary>开尔文（K）。</summary>
		public static readonly Unit Kelvin = new("K", Unit.Converters.Temperature, "K");

		/// <summary>摄氏度（degC）。</summary>
		public static readonly Unit Celsius = new("degC", Unit.Converters.Temperature, "℃");

		/// <summary>华氏度（degF）。</summary>
		public static readonly Unit Fahrenheit = new("degF", Unit.Converters.Temperature, "℉");
	}

	/// <summary>电流单位。</summary>
	public static class ElectricCurrent
	{
		/// <summary>安培（A）。</summary>
		public static readonly Unit Ampere = new("A", Unit.Converters.ElectricCurrent, "A");

		/// <summary>毫安（mA）。</summary>
		public static readonly Unit Milliampere = new("mA", Unit.Converters.ElectricCurrent, "㎃");
	}

	/// <summary>物质的量单位。</summary>
	public static class AmountOfSubstance
	{
		/// <summary>摩尔（mol）。</summary>
		public static readonly Unit Mole = new("mol", Unit.Converters.AmountOfSubstance, "㏖");
	}

	/// <summary>发光强度单位。</summary>
	public static class LuminousIntensity
	{
		/// <summary>坎德拉（cd）。</summary>
		public static readonly Unit Candela = new("cd", Unit.Converters.LuminousIntensity, "㏅");
	}

	/// <summary>速度单位。</summary>
	public static class Speed
	{
		/// <summary>米每秒（mps）。</summary>
		public static readonly Unit MeterPerSecond = new("mps", Unit.Converters.Speed, "㎧");

		/// <summary>千米每小时（kmh）。</summary>
		public static readonly Unit KilometerPerHour = new("kmh", Unit.Converters.Speed, "㎞/h");
	}

	/// <summary>加速度单位。</summary>
	public static class Acceleration
	{
		/// <summary>米每二次方秒（mps2）。</summary>
		public static readonly Unit MeterPerSecondSquared = new("mps2", Unit.Converters.Acceleration, "㎨");
	}

	/// <summary>频率单位。</summary>
	public static class Frequency
	{
		/// <summary>赫兹（Hz）。</summary>
		public static readonly Unit Hertz = new("Hz", Unit.Converters.Frequency, "㎐");

		/// <summary>千赫兹（kHz）。</summary>
		public static readonly Unit Kilohertz = new("kHz", Unit.Converters.Frequency, "㎑");

		/// <summary>兆赫兹（MHz）。</summary>
		public static readonly Unit Megahertz = new("MHz", Unit.Converters.Frequency, "㎒");

		/// <summary>吉赫兹（GHz）。</summary>
		public static readonly Unit Gigahertz = new("GHz", Unit.Converters.Frequency, "㎓");
	}

	/// <summary>力单位。</summary>
	public static class Force
	{
		/// <summary>牛顿（N）。</summary>
		public static readonly Unit Newton = new("N", Unit.Converters.Force, "N");

		/// <summary>千牛（kN）。</summary>
		public static readonly Unit Kilonewton = new("kN", Unit.Converters.Force, "kN");
	}

	/// <summary>压力单位。</summary>
	public static class Pressure
	{
		/// <summary>帕斯卡（Pa）。</summary>
		public static readonly Unit Pascal = new("Pa", Unit.Converters.Pressure, "㎩");

		/// <summary>百帕（hPa）。</summary>
		public static readonly Unit Hectopascal = new("hPa", Unit.Converters.Pressure, "㍱");

		/// <summary>千帕（kPa）。</summary>
		public static readonly Unit Kilopascal = new("kPa", Unit.Converters.Pressure, "㎪");

		/// <summary>兆帕（MPa）。</summary>
		public static readonly Unit Megapascal = new("MPa", Unit.Converters.Pressure, "㎫");

		/// <summary>巴（bar）。</summary>
		public static readonly Unit Bar = new("bar", Unit.Converters.Pressure, "㍴");
	}

	/// <summary>能量单位。</summary>
	public static class Energy
	{
		/// <summary>焦耳（J）。</summary>
		public static readonly Unit Joule = new("J", Unit.Converters.Energy, "J");

		/// <summary>千焦（kJ）。</summary>
		public static readonly Unit Kilojoule = new("kJ", Unit.Converters.Energy, "kJ");

		/// <summary>兆焦（MJ）。</summary>
		public static readonly Unit Megajoule = new("MJ", Unit.Converters.Energy, "MJ");

		/// <summary>千瓦时（kWh）。</summary>
		public static readonly Unit KilowattHour = new("kWh", Unit.Converters.Energy, "㎾·h");
	}

	/// <summary>功率单位。</summary>
	public static class Power
	{
		/// <summary>瓦特（W）。</summary>
		public static readonly Unit Watt = new("W", Unit.Converters.Power, "W");

		/// <summary>千瓦（kW）。</summary>
		public static readonly Unit Kilowatt = new("kW", Unit.Converters.Power, "㎾");

		/// <summary>兆瓦（MW）。</summary>
		public static readonly Unit Megawatt = new("MW", Unit.Converters.Power, "㎿");
	}

	/// <summary>平面角单位。</summary>
	public static class Angle
	{
		/// <summary>弧度（rad）。</summary>
		public static readonly Unit Radian = new("rad", Unit.Converters.Angle, "㎭");

		/// <summary>度（deg）。</summary>
		public static readonly Unit Degree = new("deg", Unit.Converters.Angle, "°");

		/// <summary>角分（arcmin）。</summary>
		public static readonly Unit Arcminute = new("arcmin", Unit.Converters.Angle, "′");

		/// <summary>角秒（arcsec）。</summary>
		public static readonly Unit Arcsecond = new("arcsec", Unit.Converters.Angle, "″");
	}

	/// <summary>立体角单位。</summary>
	public static class SolidAngle
	{
		/// <summary>球面度（sr）。</summary>
		public static readonly Unit Steradian = new("sr", Unit.Converters.SolidAngle, "㏛");
	}

	/// <summary>电压单位。</summary>
	public static class Voltage
	{
		/// <summary>伏特（V）。</summary>
		public static readonly Unit Volt = new("V", Unit.Converters.Voltage, "V");

		/// <summary>毫伏（mV）。</summary>
		public static readonly Unit Millivolt = new("mV", Unit.Converters.Voltage, "㎷");

		/// <summary>千伏（kV）。</summary>
		public static readonly Unit Kilovolt = new("kV", Unit.Converters.Voltage, "㎸");
	}

	/// <summary>电阻单位。</summary>
	public static class Resistance
	{
		/// <summary>欧姆（ohm）。</summary>
		public static readonly Unit Ohm = new("ohm", Unit.Converters.Resistance, 'Ω'.ToString());
	}

	/// <summary>电荷单位。</summary>
	public static class Charge
	{
		/// <summary>库仑（C）。</summary>
		public static readonly Unit Coulomb = new("C", Unit.Converters.Charge, "C");
	}

	/// <summary>电容单位。</summary>
	public static class Capacitance
	{
		/// <summary>法拉（F）。</summary>
		public static readonly Unit Farad = new("F", Unit.Converters.Capacitance, "F");
	}

	/// <summary>电导单位。</summary>
	public static class Conductance
	{
		/// <summary>西门子（siemens）。</summary>
		public static readonly Unit Siemens = new("siemens", Unit.Converters.Conductance, "S");
	}

	/// <summary>电感单位。</summary>
	public static class Inductance
	{
		/// <summary>亨利（henry）。</summary>
		public static readonly Unit Henry = new("henry", Unit.Converters.Inductance, "H");
	}

	/// <summary>磁通量单位。</summary>
	public static class MagneticFlux
	{
		/// <summary>韦伯（Wb）。</summary>
		public static readonly Unit Weber = new("Wb", Unit.Converters.MagneticFlux, "㏝");
	}

	/// <summary>磁通密度单位。</summary>
	public static class MagneticFluxDensity
	{
		/// <summary>特斯拉（tesla）。</summary>
		public static readonly Unit Tesla = new("tesla", Unit.Converters.MagneticFluxDensity, "T");
	}

	/// <summary>光通量单位。</summary>
	public static class LuminousFlux
	{
		/// <summary>流明（lm）。</summary>
		public static readonly Unit Lumen = new("lm", Unit.Converters.LuminousFlux, "㏐");
	}

	/// <summary>照度单位。</summary>
	public static class Illuminance
	{
		/// <summary>勒克斯（lx）。</summary>
		public static readonly Unit Lux = new("lx", Unit.Converters.Illuminance, "㏓");
	}

	/// <summary>放射性活度单位。</summary>
	public static class Radioactivity
	{
		/// <summary>贝可勒尔（Bq）。</summary>
		public static readonly Unit Becquerel = new("Bq", Unit.Converters.Radioactivity, "㏃");
	}

	/// <summary>吸收剂量单位。</summary>
	public static class AbsorbedDose
	{
		/// <summary>戈瑞（Gy）。</summary>
		public static readonly Unit Gray = new("Gy", Unit.Converters.AbsorbedDose, "㏉");
	}

	/// <summary>剂量当量单位。</summary>
	public static class EquivalentDose
	{
		/// <summary>希沃特（Sv）。</summary>
		public static readonly Unit Sievert = new("Sv", Unit.Converters.EquivalentDose, "㏜");
	}

	/// <summary>催化活性单位。</summary>
	public static class CatalyticActivity
	{
		/// <summary>卡塔尔（kat）。</summary>
		public static readonly Unit Katal = new("kat", Unit.Converters.CatalyticActivity, "kat");
	}

	/// <summary>密度单位。</summary>
	public static class Density
	{
		/// <summary>千克每立方米（kg-per-m3）。</summary>
		public static readonly Unit KilogramPerCubicMeter = new("kg-per-m3", Unit.Converters.Density, "㎏/㎥");

		/// <summary>克每立方厘米（g-per-cm3）。</summary>
		public static readonly Unit GramPerCubicCentimeter = new("g-per-cm3", Unit.Converters.Density, "g/㎤");
	}

	#region 内置单位目录
	private static readonly Lazy<IReadOnlyList<Unit>> _units = new(() => Array.AsReadOnly<Unit>(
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
	]));

	private static readonly Lazy<FrozenDictionary<string, Unit>> _codes = new(() => All.ToFrozenDictionary(unit => unit.Code, StringComparer.OrdinalIgnoreCase));
	#endregion
}
