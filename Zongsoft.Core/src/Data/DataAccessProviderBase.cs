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
using System.Linq;

using Zongsoft.Caching;
using Zongsoft.Services;
using Zongsoft.Configuration;

namespace Zongsoft.Data;

[Service<IDataAccessProvider, IServiceProvider<IDataAccess>>]
public abstract class DataAccessProviderBase<TDataAccess> : IDataAccessProvider, IServiceProvider<TDataAccess> where TDataAccess : class, IDataAccess
{
	#region 成员字段
	private readonly MemoryCache _accesses = new();
	#endregion

	#region 公共属性
	public int Count => _accesses.Count;
	#endregion

	#region 公共方法
	/// <summary>获取指定名称的共享数据访问器。</summary>
	/// <param name="name">连接名称，未指定或未匹配时使用默认连接。</param>
	/// <returns>返回由提供程序管理的共享访问器。</returns>
	public TDataAccess GetAccessor(string name = null) => this.GetAccessor(name, null);

	/// <summary>根据名称和访问选项获取共享数据访问器。</summary>
	/// <param name="name">访问器名称。未提供显式连接设置时，找不到指定名称则使用默认连接。</param>
	/// <param name="options">包含连接设置和过滤器的访问选项。</param>
	/// <returns>返回与连接设置、模块服务和过滤器匹配的共享访问器。</returns>
	public TDataAccess GetAccessor(string name, IDataAccessOptions options = null)
	{
		var settings = options?.Settings?.ToArray();

		if(string.IsNullOrEmpty(name) || settings is null or { Length: 0 })
		{
			var connections = GetConnectionSettings() ?? throw new DataException(Properties.Resources.DataAccess_MissingConnections_Message);
			name = GetName(name, connections);

			if(settings is null or { Length: 0 })
			{
				var prefix = $"{name}#";
				settings = connections.Where(setting =>
					setting.Name.Equals(name, StringComparison.OrdinalIgnoreCase) ||
					setting.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray();
			}
		}

		var application = ApplicationContext.Current;
		var services = application != null && application.Modules.TryGetValue(name, out var module) ? module.Services : application?.Services;

		var key = name.ToUpperInvariant();
		var filters = options?.Filters?.ToArray() ?? [];
		var sources = settings.Select(setting => new SourceSnapshot(setting.Name, setting.Driver, setting.Value)).ToArray();

		//每个名称只保留当前配置。替换缓存项时，已有调用方仍可继续使用原访问器。
		lock(_accesses)
		{
			if(_accesses.TryGetValue<Entry>(key, out var entry) && entry.Matches(services, sources, filters))
				return entry.Accessor;

			var accessor = this.CreateAccessor(name, new DataAccessOptions(settings, filters));
			_accesses.SetValue(key, new Entry(accessor, services, sources, filters), accessor.Disposed);
			return accessor;
		}
	}
	#endregion

	#region 抽象方法
	protected abstract TDataAccess CreateAccessor(string name, IDataAccessOptions options);
	#endregion

	#region 私有方法
	private static string GetName(string name, ConnectionSettingsCollection connectionSettings)
	{
		if(!string.IsNullOrEmpty(name) && connectionSettings.TryGetValue(name, out var setting))
			return setting.Name;

		var defaultSetting = connectionSettings.GetDefault();
		if(defaultSetting != null)
			return defaultSetting.Name;

		throw new DataException(
			string.IsNullOrEmpty(name) ?
			$"Missing the default database connection setting." :
			$"The specified '{name}' database connection setting does not exist and the default database connection setting is not defined."
		);
	}

	private static ConnectionSettingsCollection GetConnectionSettings() => ApplicationContext.Current?.Configuration?.GetOption<ConnectionSettingsCollection>("/Data/ConnectionSettings");
	#endregion

	#region 嵌套子类
	private sealed class SourceSnapshot(string name, IConnectionSettingsDriver driver, string value)
	{
		private readonly string _name = name;
		private readonly string _value = value;
		private readonly IConnectionSettingsDriver _driver = driver;

		public bool Matches(SourceSnapshot other) => _name == other._name && ReferenceEquals(_driver, other._driver) && _value == other._value;
	}

	private sealed class Entry(TDataAccess accessor, IServiceProvider services, SourceSnapshot[] sources, object[] filters)
	{
		public TDataAccess Accessor { get; } = accessor;

		public bool Matches(IServiceProvider provider, SourceSnapshot[] settings, object[] candidates)
		{
			if(this.Accessor.IsDisposed || !ReferenceEquals(services, provider) || sources.Length != settings.Length || filters.Length != candidates.Length)
				return false;

			for(int i = 0; i < sources.Length; i++)
			{
				if(!sources[i].Matches(settings[i]))
					return false;
			}

			for(int i = 0; i < filters.Length; i++)
			{
				if(!ReferenceEquals(filters[i], candidates[i]))
					return false;
			}

			return true;
		}
	}
	#endregion

	#region 显式实现
	TDataAccess IServiceProvider<TDataAccess>.GetService(string name) => this.GetAccessor(name);
	IDataAccess IDataAccessProvider.GetAccessor(string name) => this.GetAccessor(name);
	IDataAccess IDataAccessProvider.GetAccessor(string name, IDataAccessOptions options) => this.GetAccessor(name, options);
	#endregion
}
