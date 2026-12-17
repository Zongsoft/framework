using System;
using System.Data.Common;

using Microsoft.Data.Sqlite;

namespace Zongsoft.Data.SQLite.Tests;

public class ConnectionSettingsPropertiesTest
{
	[Theory]
	[InlineData("Database")]
	[InlineData("DataSource")]
	[InlineData("Data Source")]
	[InlineData("Filename")]
	public void DatabaseAliasesPreserveTarget(string key)
	{
		var driver = SQLiteDriver.Instance;
		var text = $"{key}=sample.db";
		var builder = Assert.IsType<SqliteConnectionStringBuilder>(driver.CreateConnectionBuilder(text));
		Assert.Equal("sample.db", builder.DataSource);
		using var connection = driver.CreateConnection(text);
		Assert.Equal("sample.db", new SqliteConnectionStringBuilder(connection.ConnectionString).DataSource);
	}

	[Fact]
	public void RejectAmbiguousOrMissingDatabase()
	{
		var driver = SQLiteDriver.Instance;
		Assert.Throws<ArgumentException>(() => new Configuration.SQLiteConnectionSettings(Configuration.SQLiteConnectionSettingsDriver.Instance, "Database=first.db;Data Source=second.db"));
		Assert.Throws<ArgumentException>(() => driver.CreateConnectionBuilder("Mode=ReadOnly"));
		using var connection = driver.CreateConnection("Data Source=sample.db;Database=sample.db");
		Assert.Equal("sample.db", new SqliteConnectionStringBuilder(connection.ConnectionString).DataSource);
	}

	[Fact]
	public void RegisteredFactoryCreatesProviderConnection()
	{
		var driver = Configuration.SQLiteConnectionSettingsDriver.Instance;
		var factory = DbProviderFactories.GetFactory(driver.Name);
		using var connection = factory.CreateConnection();
		Assert.IsType<SqliteConnection>(connection);
	}

	[Fact]
	public void UnknownPropertiesArePreserved()
	{
		var settings = Configuration.SQLiteConnectionSettingsDriver.Instance.GetSettings(
			"CircuitBreaker.Duration=00:01:00;CircuitBreaker.MaximumDuration=00:02:00");

		Assert.Equal("00:01:00", settings.Properties["CircuitBreaker.Duration"]);
		Assert.Equal("00:02:00", settings.Properties["CircuitBreaker.MaximumDuration"]);
	}
}
