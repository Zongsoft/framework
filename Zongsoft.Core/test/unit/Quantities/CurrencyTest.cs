using System;
using System.Linq;
using System.Reflection;
using System.Globalization;
using System.Collections.Generic;
using System.Text.Json;
using System.ComponentModel;

namespace Zongsoft.Quantities.Tests;

public class CurrencyTest
{
	[Fact]
	public void AmountKeepsItsCurrencyAcrossCultures()
	{
		var china = new CultureInfo("zh-CN", false);
		var us = new CultureInfo("en-US", false);
		var yuan = Currency.FromRegion(new RegionInfo(china.Name));

		Assert.Equal("CNY", yuan.Code);
		Assert.Same(Currency.Yuan.CN, yuan);
		Assert.Equal(1234.50m.ToString("C", china), yuan.Format(1234.50m, china));
		Assert.Equal("CNY 1,234.50", yuan.Format(1234.50m, us));
		Assert.Equal("CNY 0.0001", yuan.Format(0.0001m, CultureInfo.InvariantCulture));
		Assert.Equal("JPY", Currency.FromRegion(new RegionInfo("ja-JP")).Code);
	}

	[Fact]
	public void BuiltInFieldsShareIdentityWithCodesAndRegions()
	{
		(Currency Currency, string Code, string Region, string Symbol)[] cases =
		[
			(Currency.Yuan.CN, "CNY", "CN", "¥"),
			(Currency.Dollar.US, "USD", "US", "$"),
			(Currency.Dollar.CA, "CAD", "CA", "$"),
			(Currency.Dollar.HK, "HKD", "HK", "$"),
			(Currency.Pound.GB, "GBP", "GB", "£"),
			(Currency.Yen.JP, "JPY", "JP", "¥"),
			(Currency.Euro, "EUR", "FR", "€"),
		];

		foreach(var item in cases)
		{
			var currency = item.Currency;
			Assert.Equal(item.Code, currency.Code);
			Assert.Same(currency, Currency.Parse(item.Code.ToLowerInvariant()));
			Assert.Same(currency, Currency.FromRegion(new RegionInfo(item.Region)));
			Assert.Equal(item.Symbol, currency.Symbol);
		}

		Assert.NotEqual(Currency.Dollar.US, Currency.Dollar.CA);
		Assert.NotEqual(Currency.Yuan.CN, Currency.Yen.JP);
		Assert.Equal("CAD 12.50", Currency.Dollar.CA.Format(12.50m, CultureInfo.GetCultureInfo("en-US")));
	}

	[Fact]
	public void RegistryMatchesTheSeptember2026CurrencyList()
	{
		// SIX List One (2026-09-17), excluding fund codes, metals, accounting units and placeholders.
		const string CODES =
			"AED AFN ALL AMD AOA ARS AUD AWG AZN BAM BBD BDT BHD BIF BMD BND BOB BRL BSD BTN " +
			"BWP BYN BZD CAD CDF CHF CLP CNY COP CRC CUP CVE CZK DJF DKK DOP DZD EGP ERN ETB " +
			"EUR FJD FKP GBP GEL GHS GIP GMD GNF GTQ GYD HKD HNL HTG HUF IDR ILS INR IQD IRR " +
			"ISK JMD JOD JPY KES KGS KHR KMF KPW KRW KWD KYD KZT LAK LBP LKR LRD LSL LYD MAD " +
			"MDL MGA MKD MMK MNT MOP MRU MUR MVR MWK MXN MYR MZN NAD NGN NIO NOK NPR NZD OMR " +
			"PAB PEN PGK PHP PKR PLN PYG QAR RON RSD RUB RWF SAR SBD SCR SDG SEK SGD SHP SLE " +
			"SOS SRD SSP STN SVC SYP SZL THB TJS TMT TND TOP TRY TTD TWD TZS UAH UGX USD UYU " +
			"UZS VED VES VND VUV WST XAF XCD XCG XOF XPF YER ZAR ZMW ZWG";
		var expected = CODES.Split(' ');
		Assert.Equal(expected, Currency.All.Select(currency => currency.Code));
		var types = typeof(Currency).GetNestedTypes().Append(typeof(Currency));
		var fields = types.SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly));
		var published = fields.Select(field =>
		{
			Assert.True(field.IsInitOnly);
			return Assert.IsType<Currency>(field.GetValue(null));
		}).OrderBy(currency => currency.Code, StringComparer.Ordinal);
		Assert.Equal(expected, published.Select(currency => currency.Code));

		foreach(var currency in published)
		{
			Assert.Same(currency, Currency.Parse(currency.Code.ToLowerInvariant()));
			Assert.False(string.IsNullOrWhiteSpace(currency.Symbol));
			Assert.False(string.IsNullOrWhiteSpace(currency.Name));
		}
	}

	[Fact]
	public void RublesLiraAndArabCurrenciesHaveDistinctIdentities()
	{
		Assert.Same(Currency.Ruble.RU, Currency.Parse("RUB"));
		Assert.Equal("₽", Currency.Ruble.RU.Symbol);
		Assert.Same(Currency.Ruble.BY, Currency.Parse("BYN"));
		Assert.Same(Currency.Lira.TR, Currency.Parse("TRY"));
		Assert.Equal("₺", Currency.Lira.TR.Symbol);
		Assert.Same(Currency.Dirham.AE, Currency.FromRegion(new RegionInfo("AE")));
		Assert.Same(Currency.Dirham.MA, Currency.Parse("MAD"));
		Assert.Same(Currency.Dinar.KW, Currency.Parse("KWD"));
		Assert.Same(Currency.Rial.SA, Currency.Parse("SAR"));
		Assert.Same(Currency.Rial.QA, Currency.Parse("QAR"));
		Assert.Same(Currency.Pound.EG, Currency.Parse("EGP"));
		Assert.Same(Currency.Pound.LB, Currency.Parse("LBP"));
		Assert.Equal("\u20C3", Currency.Dirham.AE.Symbol);
		Assert.Equal("\u20C1", Currency.Rial.SA.Symbol);
		Assert.NotEqual(Currency.Dinar.KW, Currency.Dinar.IQ);
	}

	[Fact]
	public void UnlistedCodeProvidesFallbackDisplayAndValueEquality()
	{
		Assert.True(Currency.TryParse("Xqz", out var currency));
		Assert.Equal("XQZ", currency.Code);
		Assert.Equal(currency.Code, currency.Name);
		Assert.Equal(currency.Code, currency.Symbol);
		var same = Currency.Parse("[xqz]".AsSpan(1, 3));
		Assert.Equal(currency, same);
		Assert.Equal(currency.GetHashCode(), same.GetHashCode());
		Assert.True(currency == same);
		Assert.False(currency != same);
		Assert.True(currency.Equals((object)same));
		Assert.True(currency != null);
		Assert.False(null == currency);
		Assert.True(Currency.Dollar.CA != Currency.Dollar.US);
		var balances = new Dictionary<Currency, int> { [currency] = 1 };
		Assert.Equal(1, balances[same]);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("US")]
	[InlineData("US1")]
	[InlineData("€UR")]
	[InlineData("USDD")]
	public void RejectsMalformedCodes(string text)
	{
		Assert.False(Currency.TryParse(text, out _));
		Assert.Throws<FormatException>(() => Currency.Parse(text));
	}

	[Fact]
	public void CurrencyAliasesBelongToTheirSource()
	{
		var yuan = Currency.Yuan.CN;
		var market = new CurrencyFormat((yuan, "元"), (yuan, "¥"), (Currency.Dollar.US, "$"));
		Assert.True(Currency.TryResolve("元", market, out var currency));
		Assert.Same(yuan, currency);
		Assert.True(Currency.TryResolve("xqz", market, out currency));
		Assert.Equal("XQZ", currency.Code);
		Assert.False(Currency.TryParse("元", out _));
		Assert.False(Currency.TryResolve("¥", CultureInfo.GetCultureInfo("zh-CN"), out _));
		Assert.False(Amount.TryParse("1$", out _));
		Assert.Equal(Currency.Dollar.US, Amount.Parse("1$", market).Currency);
		Assert.Throws<ArgumentException>(() => new CurrencyFormat((yuan, "usd")));
		Assert.Throws<ArgumentException>(() => new CurrencyFormat((Currency.Dollar.CA, "$"), (Currency.Dollar.US, "$")));
		Assert.Equal("JPY", market.GetLabel(Currency.Yen.JP));
	}

	[Theory]
	[InlineData("1.00元")]
	[InlineData("1.00 cny")]
	[InlineData("1.00(CNY)")]
	public void TextPreservesDecimalScale(string text)
	{
		var format = new CurrencyFormat((Currency.Yuan.CN, "元"));
		var amount = Amount.Parse(text.AsSpan(), format);
		Assert.Equal("1.00(CNY)", amount.ToString());
		Assert.Equal("1.00元", amount.ToString(format));
		Assert.Equal(new Amount(1m, Currency.Yuan.CN), amount);
	}

	[Theory]
	[InlineData("元")]
	[InlineData("1.00")]
	[InlineData("1,00(CNY)")]
	[InlineData("1(CNY")]
	[InlineData("1e-2 USD")]
	[InlineData("0.00000000000000000000000000001 USD")]
	[InlineData("79228162514264337593543950335.1 CNY")]
	public void RejectsAmbiguousOrInexactAmounts(string text) => Assert.False(Amount.TryParse(text, out _));

	[Fact]
	public void SerializationAndOperatorsRetainCurrency()
	{
		var amount = Amount.Parse("0.0000000000000000000000000001(XQZ)");
		var converter = TypeDescriptor.GetConverter(typeof(Amount));
		Assert.Equal(amount, converter.ConvertFromInvariantString(converter.ConvertToInvariantString(amount)));
		Assert.Equal(amount, JsonSerializer.Deserialize<Amount>(JsonSerializer.Serialize(amount)));
		var map = new Dictionary<Amount, int> { [amount] = 4 };
		Assert.Equal(4, JsonSerializer.Deserialize<Dictionary<Amount, int>>(JsonSerializer.Serialize(map))[amount]);
		Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Amount>("17"));
		Assert.Throws<JsonException>(() => JsonSerializer.Serialize(default(Amount)));
		Assert.Equal(amount, amount + amount - amount);
		Assert.NotEqual(default, amount - amount);
		Assert.Throws<InvalidOperationException>(() => amount + new Amount(0m, Currency.Euro));
		Assert.Throws<InvalidOperationException>(() => default(Amount) - default(Amount));
	}
}
