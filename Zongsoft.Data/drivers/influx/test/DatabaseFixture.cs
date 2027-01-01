using System;
using System.Threading.Tasks;

namespace Zongsoft.Data.Influx.Tests;

public class DatabaseFixture : IAsyncDisposable
{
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

		var mapping = new Mapping.LoaderCollection(Metadata.Profiles.MetadataFileLoader.Default).GetMapping();
		DataEnvironment.Drivers.Add(InfluxDriver.Instance);

		this.Accessor = DataAccessorProvider.Instance.GetAccessor("Test", new DataAccessOptions([this.ConnectionSettings], mapping: mapping));
	}
	#endregion

	#region 公共属性
	public DataAccessor Accessor { get; }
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
			if(this.Accessor != null)
			{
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
