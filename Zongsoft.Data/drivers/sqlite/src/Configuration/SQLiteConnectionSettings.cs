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
using System.ComponentModel;

using Microsoft.Data.Sqlite;

using Zongsoft.Components;
using Zongsoft.Configuration;

namespace Zongsoft.Data.SQLite.Configuration;

public sealed class SQLiteConnectionSettings : ConnectionSettingsBase<SQLiteConnectionSettingsDriver, SqliteConnectionStringBuilder>
{
	#region 构造函数
	public SQLiteConnectionSettings(SQLiteConnectionSettingsDriver driver, string settings) : base(driver, settings) { }
	public SQLiteConnectionSettings(SQLiteConnectionSettingsDriver driver, string name, string settings) : base(driver, name, settings) { }
	#endregion

	#region 公共属性
	[Category("Connection")]
	[ConnectionSetting(true)]
	[Alias(nameof(SqliteConnectionStringBuilder.DataSource))]
	[Alias("Data Source")]
	[Alias("Filename")]
	public string Database
	{
		get => this.GetValue<string>();
		set => this.SetValue(value);
	}

	[Category("Connection")]
	[Alias(nameof(SqliteConnectionStringBuilder.Password))]
	public string Password
	{
		get => this.GetValue<string>();
		set => this.SetValue(value);
	}

	[Category("Connection")]
	[DefaultValue(SqliteOpenMode.ReadWrite)]
	public SQLiteOpenMode Mode
	{
		get => this.GetValue<SQLiteOpenMode>();
		set => this.SetValue(value);
	}

	[Category("Connection")]
	[DefaultValue(SqliteCacheMode.Default)]
	public SQLiteCacheMode Cache
	{
		get => this.GetValue<SQLiteCacheMode>();
		set => this.SetValue(value);
	}

	[Category("Other")]
	[DefaultValue(true)]
	public bool ForeignKeys
	{
		get => this.GetValue<bool>();
		set => this.SetValue(value);
	}

	[Category("Other")]
	[DefaultValue(false)]
	public bool RecursiveTriggers
	{
		get => this.GetValue<bool>();
		set => this.SetValue(value);
	}

	[DefaultValue("30s")]
	[Category("Connection")]
	[Alias(nameof(SqliteConnectionStringBuilder.DefaultTimeout))]
	[ConnectionSetting(typeof(Components.Converters.TimeSpanConverter.Seconds))]
	public TimeSpan Timeout
	{
		get => this.GetValue<TimeSpan>();
		set => this.SetValue(value);
	}

	[Category("Pooling")]
	[DefaultValue(true)]
	[ConnectionSetting(Visible = false)]
	[Alias(nameof(SqliteConnectionStringBuilder.Pooling))]
	public bool Pooling
	{
		get => this.GetValue<bool>();
		set => this.SetValue(value);
	}
	#endregion

	#region 重写方法
	/// <summary>检查数据库名称及其别名是否指定了相同的值。</summary>
	/// <param name="key">连接设置项的名称。</param>
	/// <param name="value">连接设置项的值。</param>
	/// <exception cref="ArgumentException">同一连接的数据库名称互相冲突。</exception>
	protected override void OnEntryChanged(string key, string value)
	{
		if(this.Driver.Descriptors.TryGetValue(key, out var descriptor) && descriptor.Name == nameof(this.Database) &&
			this.Entries.TryGetValue(nameof(this.Database), out var database) && !string.Equals(database, value, StringComparison.Ordinal))
			throw new ArgumentException(null, nameof(this.Database));

		base.OnEntryChanged(key, value);
	}

	protected override SqliteConnectionStringBuilder CreateOptions() => new(string.Empty);
	protected override void Populate(SqliteConnectionStringBuilder options)
	{
		base.Populate(options);
		options.Mode = this.Mode.Convert();
		options.Cache = this.Cache.Convert();
	}
	#endregion
}
