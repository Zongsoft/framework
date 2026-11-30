using System.Data.Common;

namespace Zongsoft.Data.Influx.Tests;

public class ConnectionSettingsPropertiesTest
{
	[Fact]
	public void RegisteredFactoryCreatesProviderConnection()
	{
		var driver = Configuration.InfluxConnectionSettingsDriver.Instance;
		var factory = DbProviderFactories.GetFactory(driver.Name);
		using var connection = factory.CreateConnection();
		Assert.IsType<Common.InfluxConnection>(connection);

		connection.ConnectionString = "Database=metrics";
		Assert.Equal("metrics", connection.Database);
		using var command = connection.CreateCommand();
		Assert.Same(connection, command.Connection);
		using var standalone = factory.CreateCommand();
		Assert.IsType<Common.InfluxCommand>(standalone);
		Assert.IsType<Common.InfluxConnectionStringBuilder>(factory.CreateConnectionStringBuilder());
		Assert.IsType<Common.InfluxParameter>(factory.CreateParameter());
	}

	[Fact]
	public void UnknownPropertiesArePreserved()
	{
		var settings = Configuration.InfluxConnectionSettingsDriver.Instance.GetSettings(
			"CircuitBreaker.Duration=00:01:00;CircuitBreaker.MaximumDuration=00:02:00");

		Assert.Equal("00:01:00", settings.Properties["CircuitBreaker.Duration"]);
		Assert.Equal("00:02:00", settings.Properties["CircuitBreaker.MaximumDuration"]);
	}
}
