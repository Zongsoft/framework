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
using System.Reflection;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Zongsoft.Services;
using Zongsoft.Data.Common;
using Zongsoft.Data.Metadata.Profiles;

namespace Zongsoft.Data;

/// <summary>提供数据访问操作的环境信息。</summary>
[DefaultMember(nameof(Filters))]
[Service(Members = $"{nameof(Filters)}")]
public static class DataEnvironment
{
	#region 成员字段
	private static IDataValidatorProvider _validators;
	#endregion

	#region 静态构造
	static DataEnvironment()
	{
		Drivers = new();
		Filters = new();
		Populators = new();
		Interceptors = new();
		_validators = DataValidatorProvider.Instance;
	}
	#endregion

	#region 公共属性
	/// <summary>获取已注册的数据驱动集合。</summary>
	public static DataDriverCollection Drivers { get; }

	/// <summary>获取全局数据访问过滤器集合。</summary>
	public static DataAccessFilterCollection Filters { get; }

	/// <summary>获取全局命令拦截器集合。</summary>
	/// <remarks>执行命令前，先调用全局拦截器，再调用数据访问器实例的拦截器。</remarks>
	public static DataInterceptorCollection Interceptors { get; }

	/// <summary>获取按目标类型选择数据填充器的管理器。</summary>
	public static DataPopulatorProviderManager Populators { get; }

	/// <summary>获取或设置全局数据验证器提供程序。</summary>
	/// <exception cref="ArgumentNullException">设置的值为空。</exception>
	public static IDataValidatorProvider Validators
	{
		get => _validators;
		set => _validators = value ?? throw new ArgumentNullException();
	}
	#endregion

	#region 服务注册
	private sealed class Registration : IServiceRegistration
	{
		public void Register(IServiceCollection services, IConfiguration configuration)
		{
			services.AddSingleton<Mapping.LoaderCollection>();

			services.AddSingleton<Mapping.Loader>(provider =>
				new MetadataFileLoader(provider.GetRequiredService<IApplicationContext>().ApplicationPath));

			services.AddSingleton<IServiceProvider<Mapping>>(provider =>
				provider.GetRequiredService<Mapping.LoaderCollection>());
		}
	}
	#endregion
}
