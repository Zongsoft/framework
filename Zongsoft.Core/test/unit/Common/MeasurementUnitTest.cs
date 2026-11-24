using System;
using System.Linq;
using System.Reflection;

namespace Zongsoft.Common.Tests;

public class MeasurementUnitTest
{
	[Theory]
	[InlineData("KGM", "GRM", 1, 1000)]
	[InlineData("TNE", "KGM", 1, 1000)]
	[InlineData("MTQ", "LTR", 1, 1000)]
	[InlineData("CEL", "KEL", 0, 273.15)]
	[InlineData("FAH", "CEL", 32, 0)]
	[InlineData("CEL", "FAH", -40, -40)]
	[InlineData("KWH", "JOU", 1, 3600000)]
	[InlineData("KMH", "MTS", 36, 10)]
	public void ConvertsCompatibleUnits(string source, string target, double value, double expected)
	{
		Assert.True(MeasurementUnit.TryConvert(value, source, target, out var result));
		Assert.Equal(expected, result, 9);
		Assert.True(MeasurementUnit.TryConvert(result, target, source, out var original));
		Assert.Equal(value, original, 9);
	}

	[Fact]
	public void PublicUnitFieldsMatchTheCatalogByKindAndCode()
	{
		var groups = typeof(MeasurementUnit).GetNestedTypes();
		var kinds = Enum.GetValues<MeasurementUnitKind>().Where(kind => kind != MeasurementUnitKind.None);
		Assert.Equal(kinds.Select(kind => kind.ToString()).Order(), groups.Select(group => group.Name).Order());

		foreach(var group in groups)
		{
			Assert.True(group.IsAbstract && group.IsSealed);
			var kind = Enum.Parse<MeasurementUnitKind>(group.Name);
			var units = MeasurementUnit.GetUnits(kind).ToHashSet();
			var fields = group.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
			Assert.NotEmpty(fields);

			foreach(var field in fields)
			{
				Assert.True(field.IsInitOnly);
				Assert.Equal(typeof(MeasurementUnit), field.FieldType);
				var unit = Assert.IsType<MeasurementUnit>(field.GetValue(null));
				Assert.True(units.Remove(unit));
				Assert.True(MeasurementUnit.TryGet(unit.Code, out var found));
				Assert.Same(unit, found);
			}

			Assert.Empty(units);
		}
	}

	[Fact]
	public void CatalogHasCanonicalIdentities()
	{
		Assert.All(MeasurementUnit.All, unit =>
		{
			Assert.True(MeasurementUnit.TryGet(unit.Code.ToLowerInvariant(), out var found));
			Assert.Same(unit, found);
			Assert.False(string.IsNullOrWhiteSpace(unit.Name));
			Assert.False(string.IsNullOrEmpty(unit.Symbol));
		});
		Assert.True(MeasurementUnit.TryGet("KGM", out var kilogram));
		Assert.Same(MeasurementUnit.Weight.Kilogram, kilogram);
		Assert.Single(kilogram.Symbol);
		Assert.Contains(kilogram, MeasurementUnit.GetUnits(MeasurementUnitKind.Weight));
		Assert.Equal(MeasurementUnit.All.Count, Enum.GetValues<MeasurementUnitKind>().Sum(kind => MeasurementUnit.GetUnits(kind).Count()));

		Assert.False(MeasurementUnit.TryConvert(0, "GRM", "MTR", out _));
		Assert.False(MeasurementUnit.TryConvert(0, "missing", "missing", out _));
	}
}
