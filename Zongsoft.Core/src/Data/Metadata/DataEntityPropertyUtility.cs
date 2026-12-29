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
using System.Collections.Generic;

using Zongsoft.Services;
using Zongsoft.Resources;

namespace Zongsoft.Data.Metadata;

public static class DataEntityPropertyUtility
{
	public static bool IsPrimaryKey(this IDataEntityProperty property) => property is IDataEntitySimplexProperty simplex && simplex.IsPrimaryKey;

	public static bool IsSimplex(this IDataEntityProperty property, out IDataEntitySimplexProperty simplex)
	{
		if(property != null && property.IsSimplex)
		{
			simplex = (IDataEntitySimplexProperty)property;
			return true;
		}

		simplex = null;
		return false;
	}

	public static bool IsComplex(this IDataEntityProperty property, out IDataEntityComplexProperty complex)
	{
		if(property != null && property.IsComplex)
		{
			complex = (IDataEntityComplexProperty)property;
			return true;
		}

		complex = null;
		return false;
	}

	/// <summary>获取指定导航属性指向的最终实体。</summary>
	/// <param name="property">指定的导航属性。</param>
	/// <returns>直接关联的外部实体，或沿复合属性逐级跳转后到达的外部实体。</returns>
	/// <exception cref="ArgumentNullException">指定的 <paramref name="property"/> 参数为空。</exception>
	/// <exception cref="DataException">导航属性之间存在循环引用。</exception>
	public static IDataEntity GetTarget(this IDataEntityComplexProperty property)
	{
		ArgumentNullException.ThrowIfNull(property);

		HashSet<IDataEntityComplexProperty> path = null;
		while(property.ForeignProperty is IDataEntityComplexProperty next)
		{
			if(!(path ??= new(ReferenceEqualityComparer.Instance)).Add(property))
				throw new DataException(Properties.Resources.Mapping_CircularReference_Message);

			property = next;
		}

		return property.Foreign;
	}

	public static string GetLabel(this IDataEntityProperty property)
	{
		if(property == null || property.Entity == null || ApplicationContext.Current == null)
			return null;

		IApplicationModule module;

		if(string.IsNullOrEmpty(property.Entity.Namespace))
		{
			if(ApplicationContext.Current.Modules.TryGetValue(string.Empty, out module))
				return ResourceUtility.GetResourceString(module.Assembly, [$"{property.Entity.Name}.{property.Name}.Label", $"{property.Entity.Name}.{property.Name}", $"{property.Name}.Label", property.Name]);

			if(ApplicationContext.Current.Modules.TryGetValue("Common", out module))
				return ResourceUtility.GetResourceString(module.Assembly, [$"{property.Entity.Name}.{property.Name}.Label", $"{property.Entity.Name}.{property.Name}", $"{property.Name}.Label", property.Name]);
		}

		if(ApplicationContext.Current.Modules.TryGetValue(property.Entity.Namespace, out module))
			return ResourceUtility.GetResourceString(module.Assembly, [$"{property.Entity.Name}.{property.Name}.Label", $"{property.Entity.Name}.{property.Name}", $"{property.Name}.Label", property.Name]);

		return null;
	}

	public static string GetDescription(this IDataEntityProperty property)
	{
		if(property == null || property.Entity == null || ApplicationContext.Current == null)
			return null;

		IApplicationModule module;

		if(string.IsNullOrEmpty(property.Entity.Namespace))
		{
			if(ApplicationContext.Current.Modules.TryGetValue(string.Empty, out module))
				return ResourceUtility.GetResourceString(module.Assembly, [$"{property.Entity.Name}.{property.Name}.Description", $"{property.Name}.Description"]);

			if(ApplicationContext.Current.Modules.TryGetValue("Common", out module))
				return ResourceUtility.GetResourceString(module.Assembly, [$"{property.Entity.Name}.{property.Name}.Description", $"{property.Name}.Description"]);
		}

		if(ApplicationContext.Current.Modules.TryGetValue(property.Entity.Namespace, out module))
			return ResourceUtility.GetResourceString(module.Assembly, [$"{property.Entity.Name}.{property.Name}.Description", $"{property.Name}.Description"]);

		return null;
	}
}
