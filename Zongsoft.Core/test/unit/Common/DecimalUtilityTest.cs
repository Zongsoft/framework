using System.Globalization;

namespace Zongsoft.Common.Tests;

public class DecimalUtilityTest
{
	[Theory]
	[InlineData("  +1.230  ", "1.230")]
	[InlineData("-12.5E+2", "-1250")]
	[InlineData("0e-29", "0")]
	[InlineData("1000e-31", "0.0000000000000000000000000001")]
	[InlineData("0.00000000000000000000000000001e1", "0.0000000000000000000000000001")]
	[InlineData("79228162514264337593543950335", "79228162514264337593543950335")]
	public void TryParseExact(string text, string expected)
	{
		Assert.True(DecimalUtility.TryParseExact(text, out var value));
		Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), value);
	}

	[Fact]
	public void PreservesRepresentableScale()
	{
		Assert.True(DecimalUtility.TryParseExact("1.230", out var value));
		Assert.Equal(3, value.Scale);
		Assert.True(DecimalUtility.TryParseExact("0.00", out value));
		Assert.Equal(2, value.Scale);
	}

	[Theory]
	[InlineData("")]
	[InlineData("1,2")]
	[InlineData("1e")]
	[InlineData("1e-29")]
	[InlineData("1001e-31")]
	[InlineData("1.00000000000000000000000000001")]
	[InlineData("-1.23456789012345678901234567891")]
	[InlineData("79228162514264337593543950336")]
	public void FailureClearsValue(string text)
	{
		Assert.False(DecimalUtility.TryParseExact(text, out var value));
		Assert.Equal(0m, value);
	}
}
