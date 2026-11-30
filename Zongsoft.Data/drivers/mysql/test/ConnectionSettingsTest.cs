using System.Data.Common;

using MySqlConnector;

namespace Zongsoft.Data.MySql.Tests;

public class ConnectionSettingsTest
{
	[Fact]
	public void RegistersFactoryForConfigurationSources()
	{
		var driver = Configuration.MySqlConnectionSettingsDriver.Instance;
		var factory = DbProviderFactories.GetFactory(driver.Name);
		Assert.Same(MySqlConnectorFactory.Instance, factory);
		using var builder = factory.CreateCommandBuilder();
		Assert.Equal("`Key`", builder.QuoteIdentifier("Key"));
		Assert.Equal("`User``Key`", builder.QuoteIdentifier("User`Key"));
		using var connection = factory.CreateConnection();
		Assert.IsType<MySqlConnection>(connection);
	}

	[Fact]
	public void MaximumPoolSizeMatchesProviderDefault()
	{
		var settings = Configuration.MySqlConnectionSettingsDriver.Instance.GetSettings("Server=localhost");
		var builder = new MySqlConnectionStringBuilder();

		Assert.Equal(builder.MaximumPoolSize, settings.MaximumPoolSize);
	}
}
