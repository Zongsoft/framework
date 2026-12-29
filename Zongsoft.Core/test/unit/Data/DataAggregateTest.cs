using System;

namespace Zongsoft.Data.Tests;

public class DataAggregateTest
{
	[Theory]
	[InlineData(null, null)]
	[InlineData("", "")]
	[InlineData("  ", "")]
	[InlineData(" * ", "*")]
	public void WildcardCount(string name, string expected)
	{
		var count = DataAggregate.Count(name, distinct: true);
		Assert.Equal(expected, count.Name);
		Assert.True(count.HasWildcard);
		Assert.False(count.Distinct);
		Assert.Equal("Count(*)", count.ToString());
		Assert.Equal("Count(*)@Rows", DataAggregate.Count(name, true, "Rows").ToString());
	}

	[Fact]
	public void FieldAggregates()
	{
		var sum = DataAggregate.Sum(" Details.Amount ", true, "Total");
		Assert.Equal("Details.Amount", sum.Name);
		Assert.False(sum.HasWildcard);
		Assert.True(sum.Distinct);
		Assert.Equal("Sum(Details.Amount)@Total", sum.ToString());
		Assert.True(DataAggregate.Count("Id", distinct: true).Distinct);
	}

	[Fact]
	public void NavigationCount()
	{
		var count = DataAggregate.Count(" Details.* ", true, "Lines");
		Assert.True(count.HasWildcard);
		Assert.False(count.Distinct);
		Assert.Equal("Details.*", count.Name);
		Assert.Equal("Count(Details.*)@Lines", count.ToString());
		Assert.Equal("Count(Refunds.*)", DataAggregate.Count("Refunds.*").ToString());
	}

	[Theory]
	[InlineData(".*")]
	[InlineData("Details.Items.*")]
	[InlineData("Details.*.Id")]
	[InlineData("*.*")]
	public void InvalidNavigationCount(string name)
	{
		Assert.Throws<ArgumentException>("name", () => DataAggregate.Count(name));
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("  ")]
	public void MissingMember(string name)
	{
		Assert.Throws<ArgumentNullException>("name", () => DataAggregate.Sum(name));
		Assert.Throws<ArgumentNullException>("name", () => Grouping.Group("Id").Sum(name));
	}

	[Theory]
	[InlineData("*")]
	[InlineData("  *  ")]
	[InlineData("Details.*")]
	[InlineData("Details.*.Amount")]
	public void InvalidWildcard(string name)
	{
		Assert.Throws<ArgumentException>("name", () => DataAggregate.Sum(name));
		Assert.Throws<ArgumentException>("name", () => Grouping.Group("Id").Average(name));
	}
}
