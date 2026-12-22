using System;
using System.Threading.Tasks;

using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.MySql.Tests;

public class DatabaseFixture : IAsyncDisposable
{
	#region 私有变量
	private readonly Mapping.Loader _loader;
	#endregion

	#region 构造函数
	public DatabaseFixture()
	{
		var driver = Configuration.MySqlConnectionSettingsDriver.Instance;
		this.ConnectionSettings = TestPod.GetSettings("mysql", driver, password => new Configuration.MySqlConnectionSettings(driver, null)
		{
			Server = "127.0.0.1",
			Database = "zongsoft",
			UserName = "program",
			Password = password,
			Charset = "utf8mb4",
			ConvertZeroDateTime = true,
			AllowZeroDateTime = true,
			AllowLoadLocalInfile = true,
			AllowPublicKeyRetrieval = true,
		});

		Mapping.Commands
			.Add("TruncateLog", DataCommandMutability.Delete)
			.Script(MySqlDriver.NAME, "TRUNCATE TABLE `Log`");

		Mapping.Loaders.Add(_loader = new Metadata.Profiles.MetadataFileLoader(AppContext.BaseDirectory));
		DataEnvironment.Drivers.Add(MySqlDriver.Instance);

		this.Accessor = DataAccessProvider.Instance.GetAccessor("Zongsoft.Data.MySql.Tests", new DataAccessOptions([this.ConnectionSettings]));
		this.Accessor.Sequencer.Sequence = new Zongsoft.Data.Tests.SequenceMocker(TimeSpan.FromMilliseconds(10));
	}
	#endregion

	#region 公共属性
	public DataAccess Accessor { get; }
	public Configuration.MySqlConnectionSettings ConnectionSettings { get; }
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
			DataEnvironment.Drivers.Remove(MySqlDriver.Instance);
		}
	}
	#endregion
}

[CollectionDefinition("Database")]
public class DatabaseCollection : ICollectionFixture<DatabaseFixture>
{
}
