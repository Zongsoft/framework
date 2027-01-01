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

[Service<IDataAccessorProvider, IServiceProvider<IDataAccessor>>]
public abstract class DataAccessorProviderBase<TDataAccessor> : IDataAccessorProvider, IServiceProvider<TDataAccessor> where TDataAccessor : class, IDataAccessor
{
	#region 成员字段
	private readonly MemoryCache _accesses = new();
	private readonly IApplicationContext _application;
	private readonly IServiceProvider<Mapping> _mappings;
	#endregion

	#region 构造函数
	protected DataAccessorProviderBase(IApplicationContext application = null, IServiceProvider<Mapping> mappings = null)
	{
		_application = application;
		_mappings = mappings;
	}
	#endregion

	#region 公共属性
	public int Count => _accesses.Count;
	#endregion

	#region 公共方法
	/// <summary>获取指定名称的共享数据访问器。</summary>
	/// <param name="name">连接名称，未指定或未匹配时使用默认连接。</param>
	/// <returns>返回由提供程序管理的共享访问器。</returns>
	public TDataAccessor GetAccessor(string name = null) => this.GetAccessor(name, null);

	/// <summary>根据名称和访问选项获取共享数据访问器。</summary>
	/// <param name="name">访问器名称。未提供显式连接设置时，找不到指定名称则使用默认连接。</param>
	/// <param name="options">包含映射、连接设置和过滤器的访问选项。</param>
	/// <returns>返回与映射、连接设置、模块服务和过滤器匹配的共享访问器。</returns>
	public TDataAccessor GetAccessor(string name, IDataAccessOptions options = null)
	{
		var mapping = options?.Mapping;
		var settings = options?.Settings?.ToArray();
		name = name?.Trim();

		if(string.IsNullOrEmpty(name) || settings is null or { Length: 0 })
		{
			var connections = this.GetConnectionSettings() ?? throw new DataException(Properties.Resources.DataAccessor_MissingConnections_Message);
			if(string.IsNullOrEmpty(name))
				name = GetGroupName(connections.Default);

			if(settings is null or { Length: 0 })
			{
				settings = GetSettings(connections, name);
				if(settings.Length == 0)
					settings = GetSettings(connections, GetGroupName(connections.Default));
			}

			if(string.IsNullOrEmpty(name) || settings.Length == 0)
				throw new DataException(Properties.Resources.DataAccessor_MissingConnections_Message);
		}

		mapping ??= this.GetMapping(name);
		var services = this.GetServices(name);
		var key = (name.ToUpperInvariant(), mapping);
		var filters = options?.Filters?.ToArray() ?? [];
		var sources = settings.Select(setting => new SourceSnapshot(setting.Name, setting.Driver, setting.Value)).ToArray();

		//每个名称与映射组合只保留当前配置。替换缓存项时，已有调用方仍可继续使用原访问器。
		lock(_accesses)
		{
			if(_accesses.TryGetValue<Entry>(key, out var entry) && entry.Matches(services, sources, filters))
				return entry.Accessor;

			var accessor = this.CreateAccessor(name, new DataAccessOptions(settings, filters, mapping));
			_accesses.SetValue(key, new Entry(accessor, services, sources, filters), accessor.Disposed);
			return accessor;
		}
	}
	#endregion

	#region 抽象方法
	protected abstract TDataAccessor CreateAccessor(string name, IDataAccessOptions options);
	#endregion

	#region 保护方法
	protected Mapping GetMapping(string name) => Mapping.Select(name, _mappings);
	protected IServiceProvider GetServices(string name)
	{
		var application = _application ?? ApplicationContext.Current;
		return application != null && application.Modules.TryGetValue(name, out var module) ? module.Services : application?.Services;
	}

	protected ConnectionSettingsCollection GetConnectionSettings() => (_application ?? ApplicationContext.Current)?.Configuration?.GetOption<ConnectionSettingsCollection>("/Data/ConnectionSettings");
	protected static IConnectionSettings[] GetSettings(ConnectionSettingsCollection connections, string name)
	{
		if(connections == null || string.IsNullOrEmpty(name))
			return [];

		var prefix = $"{name}#";
		return connections.Where(setting => setting.Name.Equals(name, StringComparison.OrdinalIgnoreCase) ||
			setting.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray();
	}

	protected static string GetGroupName(string name) => name?.IndexOf('#') is int index && index >= 0 ? name[..index] : name;
	#endregion

	#region 嵌套子类
	private sealed class SourceSnapshot(string name, IConnectionSettingsDriver driver, string value)
	{
		private readonly string _name = name;
		private readonly string _value = value;
		private readonly IConnectionSettingsDriver _driver = driver;

		public bool Matches(SourceSnapshot other) => _name == other._name && ReferenceEquals(_driver, other._driver) && _value == other._value;
	}

	private sealed class Entry(TDataAccessor accessor, IServiceProvider services, SourceSnapshot[] sources, object[] filters)
	{
		public TDataAccessor Accessor { get; } = accessor;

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
	TDataAccessor IServiceProvider<TDataAccessor>.GetService(string name) => this.GetAccessor(name);
	IDataAccessor IDataAccessorProvider.GetAccessor(string name) => this.GetAccessor(name);
	IDataAccessor IDataAccessorProvider.GetAccessor(string name, IDataAccessOptions options) => this.GetAccessor(name, options);
	#endregion
}
