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

using Zongsoft.Services;
using Zongsoft.Configuration;

namespace Zongsoft.Data;

[Service<
	IServiceProvider<IDataAccessor>,
	IServiceProvider<DataAccessorBase>,
	IServiceProvider<DataAccessor>>]
public class DataAccessorProvider : DataAccessorProviderBase<DataAccessor>
{
	#region 单例字段
	private static readonly DataAccessorProvider _instance = new();
	public static DataAccessorProvider Instance => ApplicationContext.Current?.Services.Resolve<DataAccessorProvider>() ?? _instance;
	#endregion

	#region 构造函数
	public DataAccessorProvider(IApplicationContext application = null, IServiceProvider<Mapping> mappings = null) : base(application, mappings) { }
	#endregion

	#region 公共方法
	/// <summary>按指定名称或来源组取得共享访问器。找不到时返回假，不回退到默认连接。</summary>
	/// <param name="name">连接或来源组名称。</param>
	/// <param name="accessor">成功时返回由提供程序管理的访问器。</param>
	/// <param name="mapping">显式指定的映射。</param>
	/// <returns>指定名称存在则返回真，未找到则返回假。</returns>
	public bool TryGetAccessor(string name, out DataAccessor accessor, Mapping mapping = null) =>
		this.TryGetAccessor(name, this.GetConnectionSettings(), out accessor, mapping);

	/// <summary>从指定的连接设置集中严格选择名称或来源组。</summary>
	/// <param name="name">连接或来源组名称。</param>
	/// <param name="connections">用于查找的连接设置集。</param>
	/// <param name="accessor">成功时返回由提供程序管理的访问器。</param>
	/// <param name="mapping">显式指定的映射。</param>
	/// <returns>指定名称存在则返回真，未找到则返回假。</returns>
	public bool TryGetAccessor(string name, ConnectionSettingsCollection connections, out DataAccessor accessor, Mapping mapping = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		accessor = null;

		if(connections == null || connections.Count == 0)
			return false;

		name = name.Trim();
		var settings = GetSettings(connections, name);
		if(settings.Length == 0)
			return false;

		Validate(settings);

		var result = this.GetAccessor(name, new DataAccessOptions(settings, mapping: mapping));
		var sources = result.Provider.Multiplexer.Provider.GetSources(name);

		//使用已缓存的访问器时也校验实际来源，避免同名但配置不同的实例被借用。
		using var iterator = sources.GetEnumerator();

		foreach(var setting in settings)
		{
			if(!iterator.MoveNext() || iterator.Current.Name != setting.Name ||
				iterator.Current.ConnectionString != setting.Value ||
				!ReferenceEquals(iterator.Current.Driver, DataEnvironment.Drivers[setting.Driver.Name]))
				throw new DataException(Properties.Resources.DataProvider_SourceNotMatched_Message);
		}

		if(iterator.MoveNext())
			throw new DataException(Properties.Resources.DataProvider_SourceNotMatched_Message);

		accessor = result;
		return true;
	}

	/// <summary>使用显式连接设置创建独立访问器，由调用者负责异步释放。</summary>
	/// <param name="name">访问器名称，用于选择模块服务。</param>
	/// <param name="options">包含非空连接设置集的访问选项。</param>
	/// <returns>返回本次创建的独立访问器。</returns>
	public DataAccessor Create(string name, IDataAccessOptions options)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		name = name.Trim();
		var mapping = options?.Mapping;
		var settings = options?.Settings?.ToArray();

		if(settings is null or { Length: 0 })
			throw new ArgumentException(null, nameof(options));

		Validate(settings);

		return this.CreateAccessor(name, new DataAccessOptions(settings, options.Filters, mapping ?? this.GetMapping(name)));
	}
	#endregion

	#region 重写方法
	/// <summary>创建访问器，并优先使用同名模块的服务执行依赖注入。</summary>
	/// <param name="name">数据访问器名称。</param>
	/// <param name="options">数据访问选项。</param>
	/// <returns>返回创建的数据访问器。</returns>
	protected override DataAccessor CreateAccessor(string name, IDataAccessOptions options)
	{
		var result = new DataAccessor(name, options);

		var services = this.GetServices(name);
		if(services != null)
			ServiceInjector.Inject(services, result);

		return result;
	}
	#endregion

	#region 内部方法
	internal static string GetDefaultName() => GetGroupName(Instance.GetConnectionSettings()?.Default);
	internal static IConnectionSettings[] GetSources(ConnectionSettingsCollection connections, string name)
	{
		var settings = GetSettings(connections, name);
		return settings.Length > 0 ? settings : GetSettings(connections, GetGroupName(connections.Default));
	}
	#endregion

	#region 私有方法
	private static void Validate(IConnectionSettings[] settings)
	{
		foreach(var setting in settings)
		{
			if(setting == null || string.IsNullOrWhiteSpace(setting.Value))
				throw new ArgumentException(null, nameof(settings));

			if(string.IsNullOrWhiteSpace(setting.Driver?.Name))
				throw new DataException(Properties.Resources.DataSource_DriverUnspecified_Message);

			if(!DataEnvironment.Drivers.TryGetValue(setting.Driver.Name, out var driver))
				throw new DataException(string.Format(Properties.Resources.DataSource_DriverNotFound_Message, setting.Driver.Name));

			//解析全部候选来源，避免错误配置仅在某次选中副本后才暴露。
			driver.CreateConnectionBuilder(setting.Value);
		}
	}
	#endregion
}
