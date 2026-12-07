using System;
using System.Threading.Tasks;

using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.PostgreSql.Tests;

public class DatabaseFixture : IAsyncDisposable
{
	#region 常量定义
	private const string CONNECTION_STRING = @"server=127.0.0.1;database=zongsoft;username=program;password=xxxxxx;";
	#endregion

	#region 私有变量
	private readonly Mapping.Loader _loader;
	#endregion

	#region 构造函数
	public DatabaseFixture()
	{
		Mapping.Commands
			.Add("TruncateLog", DataCommandMutability.Delete)
			.Script(PostgreSqlDriver.NAME, "TRUNCATE TABLE \"Log\"");

		Mapping.Loaders.Add(_loader = new Metadata.Profiles.MetadataFileLoader(AppContext.BaseDirectory));
		DataEnvironment.Drivers.Add(PostgreSqlDriver.Instance);

		this.ConnectionSettings = Configuration.PostgreSqlConnectionSettingsDriver.Instance.GetSettings(Environment.GetEnvironmentVariable("ZONGSOFT_POSTGRES_TEST_CONNECTION_STRING") ?? CONNECTION_STRING);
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
