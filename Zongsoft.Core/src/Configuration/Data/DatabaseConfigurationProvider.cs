/*
 *   _____                                ______
 *  /_   /  ____  ____  ____  _________  / __/ /_
 *    / /  / __ \/ __ \/ __ \/ ___/ __ \/ /_/ __/
 *   / /__/ /_/ / / / / /_/ /\_ \/ /_/ / __/ /_
 *  /____/\____/_/ /_/\__  /____/\____/_/  \__/
 *                   /____/
 *
 * Authors:
 *   钟峰(Popeye Zhong) <zongsoft@qq.com>
 *
 * Copyright (c) Zongsoft Studio. All rights reserved.
 *
 * Licensed under the MIT License (see LICENSE).
 */

using System;
using System.Data.Common;
using System.Collections.Generic;

using Microsoft.Extensions.Configuration;

namespace Zongsoft.Configuration.Data;

/// <summary>从数据库表读取配置项，并在显式重载时重新读取整张表。</summary>
public sealed class DatabaseConfigurationProvider : ConfigurationProvider
{
	#region 成员字段
	private readonly IConfiguration _configuration;
	private IConnectionSettings<DbConnectionStringBuilder> _settings;
	#endregion

	#region 构造函数
	public DatabaseConfigurationProvider(DatabaseConfigurationSource source, IConfiguration configuration)
	{
		this.Source = source ?? throw new ArgumentNullException(nameof(source));
		_configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
	}
	#endregion

	#region 公共属性
	public DatabaseConfigurationSource Source { get; }
	#endregion

	#region 重写方法
	public override void Load()
	{
		//首次加载时选定启动连接，表内的配置项不会改变下次重载的连接
		var settings = _settings ??= this.GetConnectionSettings();
		var factory = DbProviderFactories.GetFactory(settings.Driver.Name);
		var data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

		using(var builder = factory.CreateCommandBuilder())
		using(var connection = factory.CreateConnection())
		{
			if(builder == null || connection == null)
				throw new NotSupportedException(string.Format(Properties.Resources.Configuration_Data_UnsupportedFactory_Message, settings.Driver.Name));

			connection.ConnectionString = settings.GetOptions().ConnectionString;
			connection.Open();

			using var command = connection.CreateCommand();
			var mapping = this.Source.Mapping;
			command.CommandText = $"SELECT {builder.QuoteIdentifier(mapping.Fields.Key)}, {builder.QuoteIdentifier(mapping.Fields.Value)} FROM {builder.QuoteIdentifier(mapping.Table)}";
			using var reader = command.ExecuteReader();

			while(reader.Read())
			{
				var key = ConfigurationUtility.GetConfigurationPath(reader.GetString(0));
				if(key.Length > 0)
					data.Add(key, reader.IsDBNull(1) ? null : reader.GetString(1));
			}
		}

		this.Data = data;
	}
	#endregion

	#region 私有方法
	private IConnectionSettings<DbConnectionStringBuilder> GetConnectionSettings()
	{
		const string ROOT = "Data:ConnectionSettings";
		var path = this.Source.ConnectionSetting?.Trim();

		if(string.IsNullOrEmpty(path))
			path = ConfigurationPath.Combine(ROOT, _configuration.GetRequiredSection(ROOT + ":Default").Value);
		else if(path[0] == '/')
			path = ConfigurationUtility.GetConfigurationPath(path);
		else
			path = ConfigurationPath.Combine(ROOT, path);

		var section = _configuration.GetRequiredSection(path);
		return section.GetOption<IConnectionSettings>() as IConnectionSettings<DbConnectionStringBuilder> ??
			throw new ConfigurationException(string.Format(Properties.Resources.Configuration_Data_InvalidConnection_Message, path, section[nameof(IConnectionSettings.Driver)]));
	}
	#endregion
}
