using System;
using System.Threading.Tasks;

namespace Zongsoft.Data.TDengine.Tests;

public class DatabaseFixture : IAsyncDisposable
{
	#region 私有变量
	private readonly Mapping.Loader _loader;
	#endregion

	#region 构造函数
	public DatabaseFixture()
	{
		var driver = Configuration.TDengineConnectionSettingsDriver.Instance;
		this.ConnectionSettings = TestPod.GetSettings("tdengine", driver, password => new Configuration.TDengineConnectionSettings(driver, null)
		{
			Server = "127.0.0.1",
			Port = 6041,
			Database = "zongsoft",
			UserName = "program",
			Password = password,
			Protocol = Configuration.TDengineConnectionProtocol.WebSocket,
			Reconnectable = true,
			Compressible = true,
		});

		Mapping.Loaders.Add(_loader = new Metadata.Profiles.MetadataFileLoader(AppContext.BaseDirectory));
		DataEnvironment.Drivers.Add(TDengineDriver.Instance);

		this.Accessor = DataAccessProvider.Instance.GetAccessor("Zongsoft.Data.TDengine.Tests", new DataAccessOptions([this.ConnectionSettings]));
	}
	#endregion

	#region 公共属性
	public DataAccess Accessor { get; }
	public Configuration.TDengineConnectionSettings ConnectionSettings { get; }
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
			DataEnvironment.Drivers.Remove(TDengineDriver.Instance);
		}
	}
	#endregion
}

[CollectionDefinition("Database")]
public class DatabaseCollection : ICollectionFixture<DatabaseFixture>
{
}
