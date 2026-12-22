using System;
using System.Threading.Tasks;

using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.PostgreSql.Tests;

public class DatabaseFixture : IAsyncDisposable
{
	#region 私有变量
	private readonly Mapping.Loader _loader;
	#endregion

	#region 构造函数
	public DatabaseFixture()
	{
		var driver = Configuration.PostgreSqlConnectionSettingsDriver.Instance;
		this.ConnectionSettings = TestPod.GetSettings("postgres", driver, password => new Configuration.PostgreSqlConnectionSettings(driver, null)
		{
			Server = "127.0.0.1",
			Database = "zongsoft",
			UserName = "program",
			Password = password,
		});

		Mapping.Commands
			.Add("TruncateLog", DataCommandMutability.Delete)
			.Script(PostgreSqlDriver.NAME, "TRUNCATE TABLE \"Log\"");

		Mapping.Loaders.Add(_loader = new Metadata.Profiles.MetadataFileLoader(AppContext.BaseDirectory));
		DataEnvironment.Drivers.Add(PostgreSqlDriver.Instance);

		this.Accessor = DataAccessProvider.Instance.GetAccessor("Zongsoft.Data.PostgreSql.Tests", new DataAccessOptions([this.ConnectionSettings]));
		this.Accessor.Sequencer.Sequence = new Zongsoft.Data.Tests.SequenceMocker(TimeSpan.FromMilliseconds(10));
	}
	#endregion

	#region 公共属性
	public DataAccess Accessor { get; }
	public Configuration.PostgreSqlConnectionSettings ConnectionSettings { get; }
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
			Mapping.Loaders.Remove(_loader);
			DataEnvironment.Drivers.Remove(PostgreSqlDriver.Instance);
		}
	}
	#endregion
}

[CollectionDefinition("Database")]
public class DatabaseCollection : ICollectionFixture<DatabaseFixture>
{
}
