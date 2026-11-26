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

using System.Collections.Generic;

namespace Zongsoft.Quantities;

internal sealed class UnitConverter : UnitConverterBase
{
	private UnitConverter(UnitKind kind, params (string Code, Parameters Rule)[] rules) : base(kind, rules) { }

	internal static readonly UnitConverter Area = new(UnitKind.Area,
		("m2", new(1)),
		("dm2", new(0.01m)),
		("cm2", new(0.0001m)),
		("mm2", new(1e-6m)),
		("km2", new(1e6m)),
		("ha", new(1e4m)));

	internal static readonly UnitConverter Length = new(UnitKind.Length,
		("m", new(1)),
		("dm", new(0.1m)),
		("cm", new(0.01m)),
		("mm", new(0.001m)),
		("km", new(1000)),
		("um", new(1e-6m)),
		("nm", new(1e-9m)),
		("in", new(0.0254m)),
		("ft", new(0.3048m)),
		("yd", new(0.9144m)),
		("mi", new(1609.344m)));

	internal static readonly UnitConverter Weight = new(UnitKind.Weight,
		("g", new(0.001m)),
		("kg", new(1)),
		("cg", new(1e-5m)),
		("mg", new(1e-6m)),
		("t", new(1000)),
		("jin", new(0.5m)),
		("lb", new(0.45359237m)),
		("oz", new(0.028349523125m)),
		("ug", new(1e-9m)));

	internal static readonly UnitConverter Volume = new(UnitKind.Volume,
		("m3", new(1)),
		("dm3", new(0.001m)),
		("cm3", new(1e-6m)),
		("mm3", new(1e-9m)),
		("L", new(0.001m)),
		("mL", new(1e-6m)),
		("cL", new(1e-5m)),
		("dL", new(0.0001m)));

	internal static readonly UnitConverter Time = new(UnitKind.Time,
		("s", new(1)),
		("min", new(60)),
		("h", new(3600)),
		("d", new(86400)),
		("wk", new(604800)),
		("ms", new(0.001m)),
		("us", new(1e-6m)),
		("ns", new(1e-9m)));

	internal static readonly UnitConverter Temperature = new(UnitKind.Temperature,
		("K", new(1)),
		("degC", new(1, basis: 273.15m)),
		("degF", new(5, 9, 32, 273.15m)));

	internal static readonly UnitConverter ElectricCurrent = new(UnitKind.ElectricCurrent,
		("A", new(1)),
		("mA", new(0.001m)));

	internal static readonly UnitConverter AmountOfSubstance = new(UnitKind.AmountOfSubstance, ("mol", new(1)));
	internal static readonly UnitConverter LuminousIntensity = new(UnitKind.LuminousIntensity, ("cd", new(1)));
	internal static readonly UnitConverter Speed = new(UnitKind.Speed,
		("mps", new(1)),
		("kmh", new(1, 3.6m)));

	internal static readonly UnitConverter Acceleration = new(UnitKind.Acceleration, ("mps2", new(1)));
	internal static readonly UnitConverter Frequency = new(UnitKind.Frequency,
		("Hz", new(1)),
		("kHz", new(1000)),
		("MHz", new(1e6m)),
		("GHz", new(1e9m)));

	internal static readonly UnitConverter Force = new(UnitKind.Force,
		("N", new(1)),
		("kN", new(1000)));

	internal static readonly UnitConverter Pressure = new(UnitKind.Pressure,
		("Pa", new(1)),
		("hPa", new(100)),
		("kPa", new(1000)),
		("MPa", new(1e6m)),
		("bar", new(100000)));

	internal static readonly UnitConverter Energy = new(UnitKind.Energy,
		("J", new(1)),
		("kJ", new(1000)),
		("MJ", new(1e6m)),
		("kWh", new(3.6e6m)));

	internal static readonly UnitConverter Power = new(UnitKind.Power,
		("W", new(1)),
		("kW", new(1000)),
		("MW", new(1e6m)));

	internal static readonly UnitConverter Angle = new(UnitKind.Angle,
		("rad", new(1)),
		("deg", new(3.1415926535897932384626433833m, 180)),
		("arcmin", new(3.1415926535897932384626433833m, 10800)),
		("arcsec", new(3.1415926535897932384626433833m, 648000)));

	internal static readonly UnitConverter SolidAngle = new(UnitKind.SolidAngle, ("sr", new(1)));
	internal static readonly UnitConverter Voltage = new(UnitKind.Voltage,
		("V", new(1)),
		("mV", new(0.001m)),
		("kV", new(1000)));

	internal static readonly UnitConverter Resistance = new(UnitKind.Resistance, ("ohm", new(1)));
	internal static readonly UnitConverter Charge = new(UnitKind.Charge, ("C", new(1)));
	internal static readonly UnitConverter Capacitance = new(UnitKind.Capacitance, ("F", new(1)));
	internal static readonly UnitConverter Conductance = new(UnitKind.Conductance, ("siemens", new(1)));
	internal static readonly UnitConverter Inductance = new(UnitKind.Inductance, ("henry", new(1)));
	internal static readonly UnitConverter MagneticFlux = new(UnitKind.MagneticFlux, ("Wb", new(1)));
	internal static readonly UnitConverter MagneticFluxDensity = new(UnitKind.MagneticFluxDensity, ("tesla", new(1)));
	internal static readonly UnitConverter LuminousFlux = new(UnitKind.LuminousFlux, ("lm", new(1)));
	internal static readonly UnitConverter Illuminance = new(UnitKind.Illuminance, ("lx", new(1)));
	internal static readonly UnitConverter Radioactivity = new(UnitKind.Radioactivity, ("Bq", new(1)));
	internal static readonly UnitConverter AbsorbedDose = new(UnitKind.AbsorbedDose, ("Gy", new(1)));
	internal static readonly UnitConverter EquivalentDose = new(UnitKind.EquivalentDose, ("Sv", new(1)));
	internal static readonly UnitConverter CatalyticActivity = new(UnitKind.CatalyticActivity, ("kat", new(1)));
	internal static readonly UnitConverter Density = new(UnitKind.Density,
		("kg-per-m3", new(1)),
		("g-per-cm3", new(1000)));

	internal static readonly IReadOnlyList<UnitConverter> All =
	[
		Area, Length, Weight, Volume, Time, Temperature,
		ElectricCurrent, AmountOfSubstance, LuminousIntensity, Speed, Acceleration, Frequency,
		Force, Pressure, Energy, Power, Angle, SolidAngle,
		Voltage, Resistance, Charge, Capacitance, Conductance, Inductance,
		MagneticFlux, MagneticFluxDensity, LuminousFlux, Illuminance, Radioactivity, AbsorbedDose,
		EquivalentDose, CatalyticActivity, Density,
	];
}
