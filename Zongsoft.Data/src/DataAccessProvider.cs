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
	IServiceProvider<IDataAccess>,
	IServiceProvider<DataAccessBase>,
	IServiceProvider<DataAccess>>(Members = nameof(Instance))]
public class DataAccessProvider : DataAccessProviderBase<DataAccess>
{
	#region 单例字段
	public static readonly DataAccessProvider Instance = new();
	#endregion

	#region 公共方法
	/// <summary>按指定名称或来源组取得共享访问器。找不到时返回假，不回退到默认连接。</summary>
	/// <param name="name">连接或来源组名称。</param>
	/// <param name="accessor">成功时返回由提供程序管理的访问器。</param>
	/// <returns>指定名称存在则返回真，未找到则返回假。</returns>
	public bool TryGetAccessor(string name, out DataAccess accessor) =>
		this.TryGetAccessor(name, ApplicationContext.Current?.Configuration?.GetOption<ConnectionSettingsCollection>("/Data/ConnectionSettings"), out accessor);

	/// <summary>从指定的连接设置集中严格选择名称或来源组。</summary>
	/// <param name="name">连接或来源组名称。</param>
	/// <param name="connections">用于查找的连接设置集。</param>
	/// <param name="accessor">成功时返回由提供程序管理的访问器。</param>
	/// <returns>指定名称存在则返回真，未找到则返回假。</returns>
	public bool TryGetAccessor(string name, ConnectionSettingsCollection connections, out DataAccess accessor)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		accessor = null;

		if(connections == null || connections.Count == 0)
			return false;

		var settings = connections.Where(setting => Common.DataSourceProvider.Matches(setting.Name, name)).ToArray();
		if(settings.Length == 0)
			return false;

		Validate(settings);

		var canonical = connections.TryGetValue(name, out var primary) ? primary.Name : settings[0].Name[..name.Length];
		var result = this.GetAccessor(canonical, new DataAccessOptions(settings));
		var sources = result.Provider.Multiplexer.Provider.GetSources(canonical);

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
	public DataAccess Create(string name, IDataAccessOptions options)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		var settings = options?.Settings?.ToArray();
		if(settings is null or { Length: 0 })
			throw new ArgumentException(null, nameof(options));

		Validate(settings);

		return this.CreateAccessor(name, new DataAccessOptions(settings, options.Filters));
	}
	#endregion

	#region 重写方法
	/// <summary>创建访问器，并优先使用同名模块的服务执行依赖注入。</summary>
	/// <param name="name">数据访问器名称。</param>
	/// <param name="options">数据访问选项。</param>
	/// <returns>返回创建的数据访问器。</returns>
	protected override DataAccess CreateAccessor(string name, IDataAccessOptions options)
	{
		var result = new DataAccess(name, options);

		if(ApplicationContext.Current == null)
			return result;

		var services = ApplicationContext.Current.Services;

		if(!string.IsNullOrEmpty(name) && ApplicationContext.Current.Modules.TryGetValue(name, out var module))
			services = module.Services;

		ServiceInjector.Inject(services, result);
		return result;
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
