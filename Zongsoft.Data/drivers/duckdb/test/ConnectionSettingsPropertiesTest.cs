using System.Data.Common;

using DuckDB.NET.Data;

namespace Zongsoft.Data.DuckDB.Tests;

public class ConnectionSettingsPropertiesTest
{
	[Fact]
	public void RegisteredFactoryCreatesProviderConnection()
	{
		var driver = Configuration.DuckDBConnectionSettingsDriver.Instance;
		var factory = DbProviderFactories.GetFactory(driver.Name);
		using var connection = factory.CreateConnection();
		Assert.IsType<DuckDBConnection>(connection);
	}

	[Fact]
	public void UnknownPropertiesArePreserved()
	{
		var settings = Configuration.DuckDBConnectionSettingsDriver.Instance.GetSettings(
			"CircuitBreaker.Duration=00:01:00;CircuitBreaker.MaximumDuration=00:02:00");

		Assert.Equal("00:01:00", settings.Properties["CircuitBreaker.Duration"]);
		Assert.Equal("00:02:00", settings.Properties["CircuitBreaker.MaximumDuration"]);
	}
}
