using System;
using System.Globalization;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace Zongsoft.Quantities.Tests;

public class UnitPriceTest
{
	private static readonly CultureInfo _culture = CultureInfo.GetCultureInfo("zh-CN");
	private static readonly CurrencyFormat _format = new((Currency.Yuan.CN, "元"));

	[Theory]
	[InlineData("0.01元/克", 1000, "g", 10)]
	[InlineData("1元/500公斤", 5, "t", 10)]
	[InlineData("3200元/500公斤", 5, "t", 32000)]
	[InlineData("-1.5 USD/3(kg)", 4, "kg", -2)]
	public async Task CalculatesAmountsAcrossUnitScales(string text, int count, string code, int expected)
	{
		Assert.True(UnitPrice.TryParse(text, null, _culture, _format, out var price));
		Assert.True(UnitPrice.TryParse(price.ToString(), null, null, null, out var copy));
		Assert.Equal(price, copy);
		var total = await price.GetAmountAsync(Quantity.Create(count, Unit.Parse(code)), TestContext.Current.CancellationToken);
		Assert.Equal(new Amount(expected, price.Amount.Currency), total);
	}

	[Fact]
	public async Task RoundsOnlyTheFinalAmount()
	{
		var unit = Unit.Weight.Kilogram;
		var currency = Currency.Dollar.US;
		var large = new UnitPrice(new(decimal.MaxValue, currency), Quantity.Create(3, unit));
		Assert.Equal(new Amount((decimal.MaxValue / 3) * 2, currency), await large.GetAmountAsync(Quantity.Create(2, unit), TestContext.Current.CancellationToken));

		var small = new UnitPrice(new(0.0000000000000000000000000001m, currency), Quantity.Create(0.4m, unit));
		Assert.Equal(new Amount(0.0000000000000000000000000002m, currency), await small.GetAmountAsync(Quantity.Create(0.6m, unit), TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task UsesCompoundAndExtensionUnits()
	{
		Assert.True(UnitPrice.TryParse("2 USD/m/s", null, null, null, out var speed));
		Assert.Equal(Unit.Speed.MeterPerSecond, speed.Per.Unit);
		var unit = new Package();
		var snapshot = new Dictionary<string, IUnit> { [unit.Code] = unit };
		Assert.True(UnitPrice.TryParse("3 USD/2包", snapshot, _culture, _format, out var price));
		var total = await price.GetAmountAsync(Quantity.Create(0.5, unit), TestContext.Current.CancellationToken);
		Assert.Equal(new Amount(0.75m, Currency.Dollar.US), total);
		Assert.Null(await price.GetAmountAsync(Quantity.Create(1, Unit.Weight.Gram), TestContext.Current.CancellationToken));
	}

	[Fact]
	public void BasisHasCurrencyAndQuantity()
	{
		Assert.True(UnitPrice.TryParseBasis("元/500公斤", null, _culture, _format, out var currency, out var per));
		Assert.Equal(Currency.Yuan.CN, currency);
		Assert.Equal(Quantity.Create(500m, Unit.Weight.Kilogram), per);
		Assert.True(UnitPrice.TryParseBasis("元/m/s", null, _culture, _format, out _, out per));
		Assert.Equal(Quantity.Create(1m, Unit.Speed.MeterPerSecond), per);

		var unit = new Package();
		var snapshot = new Dictionary<string, IUnit> { [unit.Code] = unit };
		Assert.True(UnitPrice.TryParseBasis("USD/2测试包", snapshot, _culture, null, out currency, out per));
		Assert.Equal(Currency.Dollar.US, currency);
		Assert.Equal(Quantity.Create(2m, unit), per);
		Assert.False(UnitPrice.TryParseBasis("3200元/500公斤", null, _culture, _format, out currency, out per));
		Assert.Null(currency);
		Assert.Equal(default, per);
	}

	[Theory]
	[InlineData("元/500公斤")]
	[InlineData("1$/kg")]
	[InlineData("1 USD/1.00000000000000000000000000001(kg)")]
	[InlineData("1 USD/0kg")]
	[InlineData("1 USD/-2kg")]
	[InlineData("1元/吨/手")]
	[InlineData("0.5点")]
	public void RequiresAnAmountAndPositiveDenominator(string text) =>
		Assert.False(UnitPrice.TryParse(text, null, _culture, _format, out _));

	private sealed class Package : IUnit
	{
		public string Code => "PKG";
		public string Name => "测试包";
		public string Symbol => "包";
	}
}
