using System;
using System.Threading.Tasks;
using System.IO;

using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.DuckDB.Tests;

public class DatabaseFixture : IAsyncLifetime
{
	#region 静态字段
	private static readonly string DATABASE_FILE = Path.Combine(AppContext.BaseDirectory, "test.db");
	private static readonly string CONNECTION_STRING = $"DataSource={DATABASE_FILE}";
	#endregion

	#region 构造函数
	public DatabaseFixture()
	{
		File.Delete(DATABASE_FILE);
		File.Delete($"{DATABASE_FILE}.wal");

		var mapping = new Mapping.LoaderCollection(Metadata.Profiles.MetadataFileLoader.Default).GetMapping();
		mapping.Commands
			.Add("TruncateLog", DataCommandMutability.Delete)
			.Script(DuckDBDriver.NAME, "TRUNCATE TABLE \"Log\"");

		DataEnvironment.Drivers.Add(DuckDBDriver.Instance);

		this.ConnectionSettings = Configuration.DuckDBConnectionSettingsDriver.Instance.GetSettings(CONNECTION_STRING);
		this.Accessor = DataAccessorProvider.Instance.GetAccessor("Test", new DataAccessOptions([this.ConnectionSettings], mapping: mapping));
		this.Accessor.Sequencer.Sequence = new Zongsoft.Data.Tests.SequenceMocker(TimeSpan.FromMilliseconds(10));
	}
	#endregion

	#region 公共属性
	public DataAccessor Accessor { get; }
	public Configuration.DuckDBConnectionSettings ConnectionSettings { get; }
	#endregion

	#region 初始化
	public async ValueTask InitializeAsync()
	{
		using var reader = File.OpenText(@"../../../script/init.sql");
		this.Accessor.Mapping.Commands.Add("InitSQL").Script(DuckDBDriver.NAME, await reader.ReadToEndAsync());
		await this.Accessor.ExecuteAsync("InitSQL");
	}
	#endregion

	#region 释放方法
	public async ValueTask DisposeAsync()
	{
		try
		{
			await ((IAsyncDisposable)this.Accessor).DisposeAsync();
		}
		finally
		{
			DataEnvironment.Drivers.Remove(DuckDBDriver.Instance);
		}
	}
	#endregion
}

[CollectionDefinition("Database")]
public class DatabaseCollection : ICollectionFixture<DatabaseFixture>
{
}
