using System;
using System.Linq;
using System.Collections.Generic;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Primitives;

using Zongsoft.Configuration.Models;

namespace Zongsoft.Configuration.Tests;

public class ModelConfigurationTest
{
	#region 常量定义
	private const int TENANT_ID = 1;
	private const int BRANCH_ID = 0x01020300;
	private const string MODULE = "*";
	#endregion

	internal static IConfigurationRoot GetConfiguration()
	{
		//初始化数据（模拟数据库中的配置表中的记录）
		var dictionary = new Dictionary<string, string>
		{
			{ "general:name", "general.name" },
			{ "general:intranet", "true" },

			{ "general:certificates:default", "main" },

			{ "general:certificates:main:name", "main" },
			{ "general:certificates:main:code", "C001" },
			{ "general:certificates:main:secret", "xxxx" },

			{ "general:certificates:test:name", "test" },
			{ "general:certificates:test:code", "C002" },
			{ "general:certificates:test:secret", "zzzz" },

			{ "mobile:region", "Shenzhen" },
			{ "mobile.certificate", "" },

			{ "mobile:messages:alarm:name", "Alarm" },
			{ "mobile:messages:alarm:code", "SMS_01" },
			{ "mobile:messages:alarm:scheme", "Zongsoft" },

			{ "mobile:voices:numbers", "400123456, 400666888" },
			{ "mobile:voices:alarm:name", "Alarm" },
			{ "mobile:voices:alarm:code", "TTS_01" },
			{ "mobile:voices:password.forget:name", "Password.Forget" },
			{ "mobile:voices:password.forget:code", "TTS_02" },

			{ "mobile:pushing:wechat:key", "wechat" },
			{ "mobile:pushing:wechat:code", "A123" },
			{ "mobile:pushing:wechat:secret", "****" },
		};
		var models = GetModels(dictionary);

		return new ConfigurationBuilder().AddModels(models).Build();

		//获取配置数据（模拟数据库访问操作）
		IEnumerable<ConfigurationEntity> GetModels(IDictionary<string, string> data)
		{
			foreach(var entry in data)
			{
				yield return Data.Model.Build<ConfigurationEntity>(model =>
				{
					model.TenantId = TENANT_ID;
					model.BranchId = BRANCH_ID;
					model.Module = MODULE;
					model.Key = entry.Key;
					model.Value = entry.Value;
				});
			}
		}
	}

	[Fact]
	public void TestLoad()
	{
		var configuration = GetConfiguration();

		Assert.NotEmpty(configuration.Providers);

		Assert.Equal("general.name", configuration.GetSection("general:name").Value);
		Assert.Equal("true", configuration.GetSection("general:intranet").Value);
		Assert.Equal("main", configuration.GetSection("general:certificates:default").Value);

		Assert.Equal("main", configuration.GetSection("general:certificates:main:name").Value);
		Assert.Equal("C001", configuration.GetSection("general:certificates:main:code").Value);
		Assert.Equal("xxxx", configuration.GetSection("general:certificates:main:secret").Value);

		Assert.Equal("test", configuration.GetSection("general:certificates:test:name").Value);
		Assert.Equal("C002", configuration.GetSection("general:certificates:test:code").Value);
		Assert.Equal("zzzz", configuration.GetSection("general:certificates:test:secret").Value);

		Assert.Equal("Shenzhen", configuration.GetSection("mobile:region").Value);
		Assert.Empty(configuration.GetSection("mobile.certificate").Value);

		Assert.Equal("Alarm", configuration.GetSection("mobile:messages:alarm:name").Value);
		Assert.Equal("SMS_01", configuration.GetSection("mobile:messages:alarm:code").Value);
		Assert.Equal("Zongsoft", configuration.GetSection("mobile:messages:alarm:scheme").Value);

		Assert.Equal("400123456, 400666888", configuration.GetSection("mobile:voices:numbers").Value);
		Assert.Equal("Alarm", configuration.GetSection("mobile:voices:alarm:name").Value);
		Assert.Equal("TTS_01", configuration.GetSection("mobile:voices:alarm:code").Value);
		Assert.Equal("Password.Forget", configuration.GetSection("mobile:voices:password.forget:name").Value);
		Assert.Equal("TTS_02", configuration.GetSection("mobile:voices:password.forget:code").Value);

		Assert.Equal("wechat", configuration.GetSection("mobile:pushing:wechat:key").Value);
		Assert.Equal("A123", configuration.GetSection("mobile:pushing:wechat:code").Value);
		Assert.Equal("****", configuration.GetSection("mobile:pushing:wechat:secret").Value);
	}

	[Fact]
	public void ReplacePublishesChangesAndRestoresDefaults()
	{
		var configuration = new ConfigurationBuilder()
			.AddInMemoryCollection(new Dictionary<string, string> { ["Scheduling:Example:Enabled"] = "true" })
			.AddModels(Array.Empty<ConfigurationEntity>())
			.Build();
		using var root = (IDisposable)configuration;
		var provider = Assert.IsType<ModelConfigurationProvider<ConfigurationEntity>>(configuration.Providers.Last());
		var notifications = 0;
		using var subscription = ChangeToken.OnChange(configuration.GetReloadToken, () => notifications++);

		var model = Create("Scheduling/Example/Enabled", "false");
		provider.Replace([model]);
		Assert.Equal("false", configuration.GetSection("Scheduling:Example")["Enabled"]);
		Assert.Equal(1, notifications);

		model.Value = "true";
		Assert.Equal("false", configuration["Scheduling:Example:Enabled"]);
		provider.Replace([Create("scheduling:example:enabled", "false")]);
		Assert.Equal(1, notifications);

		Assert.Throws<ArgumentException>(() => provider.Replace([model, Create("scheduling:example:enabled", "false")]));
		Assert.Equal("false", configuration["Scheduling:Example:Enabled"]);
		Assert.Equal(1, notifications);

		provider.Replace([]);
		Assert.Equal("true", configuration["Scheduling:Example:Enabled"]);
		Assert.Equal(2, notifications);

		provider.Set("Scheduling/Example/Enabled", null);
		Assert.Null(configuration["Scheduling:Example:Enabled"]);
		Assert.Equal(3, notifications);

		provider.Replace([]);
		Assert.Equal("true", configuration["Scheduling:Example:Enabled"]);
		Assert.Equal(4, notifications);
	}

	private static ConfigurationEntity Create(string key, string value) => Data.Model.Build<ConfigurationEntity>(model =>
	{
		model.Key = key;
		model.Value = value;
	});
}

public abstract class ConfigurationEntity
{
	public abstract int TenantId { get; set; }
	public abstract int BranchId { get; set; }
	public abstract string Module { get; set; }
	public abstract string Key { get; set; }
	public abstract string Value { get; set; }
}
