using System;
using System.Data;
using System.Data.Common;

using Microsoft.Extensions.Configuration;

using Zongsoft.Configuration.Data;

namespace Zongsoft.Configuration.Tests;

[Collection(ConfigurationSettingsScenarioCollection.NAME)]
public class DatabaseConfigurationTest
{
	[Theory]
	[InlineData(null, "Primary")]
	[InlineData("  ", "Primary")]
	[InlineData("Reports", "Reports")]
	[InlineData("/Archive/Storage", "Storage")]
	public void LoadUsesTheSelectedConnectionAndPublishesCompleteSnapshots(string selection, string database)
	{
		var driver = new TestDriver();
		var factory = new TestFactory();
		ConnectionSettings.Drivers.Add(driver);
		DbProviderFactories.RegisterFactory(driver.Name, factory);

		try
		{
			using var configuration = new ConfigurationManager();
			configuration["Data:ConnectionSettings:Default"] = "Primary";

			foreach(var path in new[] { "Data:ConnectionSettings:Primary", "Data:ConnectionSettings:Reports", "Archive:Storage" })
			{
				configuration[path + ":Driver"] = driver.Name;
				configuration[path + ":Value"] = "Database=" + ConfigurationPath.GetSectionKey(path);
			}

			configuration["App:Title"] = "fallback";
			var source = new DatabaseConfigurationSource { ConnectionSetting = selection };
			Assert.IsType<DatabaseConfigurationProvider>(source.Build(configuration));
			Assert.Equal(0, factory.Reads);
			Assert.Equal("Configuration", source.Mapping.Table);
			Assert.Equal("Key", source.Mapping.Fields.Key);
			Assert.Equal("Value", source.Mapping.Fields.Value);

			source.Mapping.Table = "Settings";
			source.Mapping.Fields.Key = "Name";
			source.Settings["Mapping.Fields.Value"] = "Content";
			Assert.Equal("Settings", source.Settings["Mapping.Table"]);
			Assert.Equal("Name", source.Settings["Mapping.Fields.Key"]);
			factory.Rows.Rows.Add("App/Title", "first");
			factory.Rows.Rows.Add("Data:ConnectionSettings:Default", "Missing");
			configuration.Sources.Add(source);
			Assert.Equal("first", configuration["app:title"]);
			Assert.Equal(database, new DbConnectionStringBuilder { ConnectionString = factory.ConnectionString }["Database"]);
			Assert.Equal("SELECT [Name], [Content] FROM [Settings]", factory.Query);
			Assert.Equal(1, factory.Reads);

			factory.Rows.Rows.Clear();
			factory.Rows.Rows.Add("App:Title", "second");
			factory.Rows.Rows.Add("App/Title", "duplicate");
			Assert.Throws<ArgumentException>(((IConfigurationRoot)configuration).Reload);
			Assert.Equal("first", configuration["App:Title"]);
			factory.Rows.Rows.RemoveAt(1);
			((IConfigurationRoot)configuration).Reload();
			Assert.Equal("second", configuration["App:Title"]);

			factory.Rows.Rows.Clear();
			((IConfigurationRoot)configuration).Reload();
			Assert.Equal("fallback", configuration["App:Title"]);
			Assert.Equal(4, factory.Reads);
		}
		finally
		{
			DbProviderFactories.UnregisterFactory(driver.Name);
			ConnectionSettings.Drivers.Remove(driver.Name);
		}
	}

	[Fact]
	public void OrdinaryBuilderAcceptsSeparateStartupConfiguration()
	{
		using var startup = new ConfigurationManager();
		var builder = new ConfigurationBuilder();
		var source = new DatabaseConfigurationSource(startup);
		var provider = Assert.IsType<DatabaseConfigurationProvider>(source.Build(builder));
		Assert.Throws<InvalidOperationException>(provider.Load);
		Assert.Throws<InvalidOperationException>(() => new DatabaseConfigurationSource().Build(builder));
	}

	private sealed class TestDriver() : ConnectionSettingsDriver<TestSettings>("Configuration.Tests.Data") { }
	private sealed class TestSettings(TestDriver driver, string name, string value) : ConnectionSettingsBase<TestDriver>(driver, name, value), IConnectionSettings<DbConnectionStringBuilder>
	{
		public DbConnectionStringBuilder GetOptions() => new() { ["Database"] = this["Database"] };
	}

	private sealed class TestFactory : DbProviderFactory
	{
		public TestFactory()
		{
			this.Rows.Columns.Add("Key", typeof(string));
			this.Rows.Columns.Add("Value", typeof(string));
		}

		public DataTable Rows { get; } = new();
		public int Reads { get; set; }
		public string Query { get; set; }
		public string ConnectionString { get; set; }
		public override DbConnection CreateConnection() => new Connection(this);
		public override DbCommandBuilder CreateCommandBuilder() => new CommandBuilder();
	}

	private sealed class Connection(TestFactory factory) : DbConnection
	{
		public override string ConnectionString { get; set; }
		public override string Database => throw new NotSupportedException();
		public override string DataSource => throw new NotSupportedException();
		public override string ServerVersion => throw new NotSupportedException();
		public override ConnectionState State => ConnectionState.Closed;
		public override void Open() => factory.ConnectionString = this.ConnectionString;
		public override void Close() { }
		public override void ChangeDatabase(string databaseName) => throw new NotSupportedException();
		protected override DbCommand CreateDbCommand() => new Command(factory);
		protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => throw new NotSupportedException();
	}

	private sealed class Command(TestFactory factory) : DbCommand
	{
		public override string CommandText { get; set; }
		public override int CommandTimeout { get; set; }
		public override CommandType CommandType { get; set; }
		public override bool DesignTimeVisible { get; set; }
		public override UpdateRowSource UpdatedRowSource { get; set; }
		protected override DbConnection DbConnection { get; set; }
		protected override DbTransaction DbTransaction { get; set; }
		protected override DbParameterCollection DbParameterCollection => throw new NotSupportedException();
		public override void Cancel() => throw new NotSupportedException();
		public override void Prepare() => throw new NotSupportedException();
		public override int ExecuteNonQuery() => throw new NotSupportedException();
		public override object ExecuteScalar() => throw new NotSupportedException();
		protected override DbParameter CreateDbParameter() => throw new NotSupportedException();
		protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
		{
			factory.Query = this.CommandText;
			factory.Reads++;
			return factory.Rows.CreateDataReader();
		}
	}

	private sealed class CommandBuilder : DbCommandBuilder
	{
		public override string QuoteIdentifier(string identifier) => "[" + identifier.Replace("]", "]]") + "]";
		protected override void ApplyParameterInfo(DbParameter parameter, DataRow row, StatementType statementType, bool whereClause) => throw new NotSupportedException();
		protected override string GetParameterName(int parameterOrdinal) => throw new NotSupportedException();
		protected override string GetParameterName(string parameterName) => throw new NotSupportedException();
		protected override string GetParameterPlaceholder(int parameterOrdinal) => throw new NotSupportedException();
		protected override void SetRowUpdatingHandler(DbDataAdapter adapter) { }
	}
}
