using System;
using System.Threading.Tasks;

namespace Zongsoft.Data.Influx.Tests;

public class DatabaseFixture : IAsyncDisposable
{
	#region 私有变量
	private readonly Mapping.Loader _loader;
	#endregion

	#region 构造函数
	public DatabaseFixture()
	{
		if(!Global.IsTestingEnabled)
			return;

		var driver = Configuration.InfluxConnectionSettingsDriver.Instance;
		this.ConnectionSettings = TestPod.GetSettings("influx", driver, token => new Configuration.InfluxConnectionSettings(driver, null)
		{
			Server = "http://127.0.0.1:8181",
			Database = "zongsoft",
			Token = token,
		});

		Mapping.Loaders.Add(_loader = new Metadata.Profiles.MetadataFileLoader(AppContext.BaseDirectory));
		DataEnvironment.Drivers.Add(InfluxDriver.Instance);

		this.Accessor = DataAccessProvider.Instance.GetAccessor("Test", new DataAccessOptions([this.ConnectionSettings]));
	}
	#endregion

	#region 公共属性
	public DataAccess Accessor { get; }
	public Configuration.InfluxConnectionSettings ConnectionSettings { get; }
	#endregion

	#region 释放方法
	public async ValueTask DisposeAsync()
	{
		try
		{
			if(this.Accessor != null)
				await this.Accessor.DisposeAsync();
		}
		finally
		{
			if(_loader != null)
			{
				Mapping.Loaders.Remove(_loader);
				DataEnvironment.Drivers.Remove(InfluxDriver.Instance);
			}
		}
	}
	#endregion
}

[CollectionDefinition("Database")]
public class DatabaseCollection : ICollectionFixture<DatabaseFixture>
{
}
