namespace Zongsoft.Data.Tests;

public class DataExecuteOptionsTest
{
	[Fact]
	public void StrictIsIndependentOfParameters()
	{
		IDataExecuteOptions options = new DataExecuteOptions();

		Assert.False(options.Strict);

		options.Strict = true;

		Assert.Empty(options.Parameters);

		var other = new DataExecuteOptions(options.Parameters);

		Assert.False(other.Strict);

		options.Parameters[nameof(options.Strict)] = false;

		Assert.True(options.Strict);

		options.Parameters.Clear();

		Assert.True(options.Strict);
	}

	[Fact]
	public void BuilderCapturesStrictForEachResult()
	{
		var builder = DataExecuteOptions.Parameter("scope", "sales");

		Assert.False(builder.Strict);

		builder.Strict = true;
		var first = builder.Build();

		builder.Strict = false;
		DataExecuteOptions second = builder;

		Assert.True(first.Strict);
		Assert.False(second.Strict);

		Assert.Single(first.Parameters);
		Assert.Equal("sales", first.Parameters["scope"]);
		Assert.Equal("sales", second.Parameters["scope"]);
	}
}
