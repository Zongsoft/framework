using System;
using System.Threading.Tasks;

using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.MsSql.Tests;

public class DatabaseFixture : IAsyncDisposable
{
	#region 构造函数
	public DatabaseFixture()
	{
		var driver = Configuration.MsSqlConnectionSettingsDriver.Instance;
		this.ConnectionSettings = TestPod.GetSettings("mssql", driver, password => new Configuration.MsSqlConnectionSettings(driver, null)
		{
			Server = "127.0.0.1",
			Database = "zongsoft",
			UserName = "program",
			Password = password,
			TrustServerCertificate = true,
		});

		var mapping = new Mapping.LoaderCollection(Metadata.Profiles.MetadataFileLoader.Default).GetMapping();
		mapping.Commands
			.Add("TruncateLog", DataCommandMutability.Delete)
			.Script(MsSqlDriver.NAME, "TRUNCATE TABLE [Log]");

		DataEnvironment.Drivers.Add(MsSqlDriver.Instance);

		this.Accessor = DataAccessorProvider.Instance.GetAccessor("Zongsoft.Data.MsSql.Tests", new DataAccessOptions([this.ConnectionSettings], mapping: mapping));
		this.Accessor.Sequencer.Sequence = new Zongsoft.Data.Tests.SequenceMocker(TimeSpan.FromMilliseconds(10));
	}
	#endregion

	#region 公共属性
	public DataAccessor Accessor { get; }
	public Configuration.MsSqlConnectionSettings ConnectionSettings { get; }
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
			DataEnvironment.Drivers.Remove(MsSqlDriver.Instance);
		}
	}
	#endregion
}

[CollectionDefinition("Database")]
public class DatabaseCollection : ICollectionFixture<DatabaseFixture>
{
}
