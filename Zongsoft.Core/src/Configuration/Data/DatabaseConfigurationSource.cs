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

using Microsoft.Extensions.Configuration;

namespace Zongsoft.Configuration.Data;

/// <summary>指定提供应用配置的数据库连接、表及键值列。</summary>
public sealed class DatabaseConfigurationSource : IConfigurationSource
{
	#region 成员字段
	private readonly IConfiguration _configuration;
	#endregion

	#region 构造函数
	public DatabaseConfigurationSource() : this(null) { }
	public DatabaseConfigurationSource(IConfiguration configuration)
	{
		_configuration = configuration;
		this.Mapping = new(this.Settings);
	}
	#endregion

	#region 公共属性
	public Settings Settings { get; } = new();
	public TableMapping Mapping { get; }
	public string ConnectionSetting
	{
		get => this.Settings[nameof(this.ConnectionSetting)];
		set => this.Settings[nameof(this.ConnectionSetting)] = value;
	}
	#endregion

	#region 公共方法
	public IConfigurationProvider Build(IConfigurationBuilder builder) => new DatabaseConfigurationProvider(this,
		_configuration ?? builder as IConfiguration ?? throw new InvalidOperationException(Properties.Resources.Configuration_Data_BootstrapRequired_Message));
	#endregion

	#region 嵌套子类
	public sealed class TableMapping
	{
		private readonly Settings _settings;

		internal TableMapping(Settings settings)
		{
			_settings = settings;
			this.Fields = new(settings);
		}

		public string Table
		{
			get => _settings["Mapping.Table"] ?? "Configuration";
			set => _settings["Mapping.Table"] = value;
		}
		public FieldMapping Fields { get; }
	}

	public sealed class FieldMapping
	{
		private readonly Settings _settings;

		internal FieldMapping(Settings settings) => _settings = settings;

		public string Key
		{
			get => _settings["Mapping.Fields.Key"] ?? nameof(this.Key);
			set => _settings["Mapping.Fields.Key"] = value;
		}
		public string Value
		{
			get => _settings["Mapping.Fields.Value"] ?? nameof(this.Value);
			set => _settings["Mapping.Fields.Value"] = value;
		}
	}
	#endregion
}
