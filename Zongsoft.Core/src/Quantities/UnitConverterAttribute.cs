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

namespace Zongsoft.Quantities;

/// <summary>指定单位实现类型首选的换算器。</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = true)]
public class UnitConverterAttribute : Attribute
{
	public UnitConverterAttribute(Type converterType)
	{
		ArgumentNullException.ThrowIfNull(converterType);

		if(!typeof(IUnitConverter).IsAssignableFrom(converterType))
			throw new ArgumentException(Properties.Resources.InvalidFormat_Message, nameof(converterType));

		this.ConverterType = converterType;
	}

	/// <summary>获取实现 <see cref="IUnitConverter"/> 的换算器类型。</summary>
	public Type ConverterType { get; }
}

/// <summary>指定单位实现类型首选的换算器。</summary>
/// <typeparam name="TConverter">实现 <see cref="IUnitConverter"/> 的换算器类型。</typeparam>
public sealed class UnitConverterAttribute<TConverter>() : UnitConverterAttribute(typeof(TConverter)) where TConverter : IUnitConverter;
