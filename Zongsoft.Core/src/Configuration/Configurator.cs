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
using System.Collections.ObjectModel;

using Microsoft.Extensions.Configuration;

namespace Zongsoft.Configuration;

/// <summary>提供应用配置源的登记集合。</summary>
public static class Configurator
{
	public static ConfigurationSourceCollection Sources { get; } = new();
}

/// <summary>按登记顺序保存配置源。</summary>
public sealed class ConfigurationSourceCollection : Collection<IConfigurationSource>, Components.IDiscriminator
{
	object Components.IDiscriminator.Discriminate(object argument)
	{
		if(argument is not string name)
			return null;

		var type = Common.TypeAlias.Aliases[name];
		if(type == null || type.IsAbstract || type.ContainsGenericParameters || !typeof(IConfigurationSource).IsAssignableFrom(type))
			return null;

		return type.AsType();
	}
}
