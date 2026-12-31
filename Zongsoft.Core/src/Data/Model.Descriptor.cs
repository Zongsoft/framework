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
using System.Collections.Generic;
using System.Collections.Concurrent;

namespace Zongsoft.Data;

partial class Model
{
	#region 私有变量
	private static readonly ConcurrentDictionary<Type, ModelDescriptor> _descriptors = new();
	private static readonly ConcurrentDictionary<Type, Type> _serviceModels = new();
	#endregion

	#region 公共方法
	/// <summary>获取指定数据服务对应的模型描述器。</summary>
	/// <typeparam name="TModel">指定的数据模型类型。</typeparam>
	/// <param name="service">指定的数据服务。</param>
	/// <returns>返回结合数据服务映射元数据的模型描述器。</returns>
	/// <remarks>服务上下文描述器不会进入全局类型缓存，以免相同模型类型的不同服务映射互相污染。</remarks>
	public static ModelDescriptor GetDescriptor<TModel>(this IDataService<TModel> service)
	{
		ArgumentNullException.ThrowIfNull(service);
		return GetDescriptor(service, typeof(TModel));
	}

	/// <summary>获取指定数据服务对应的模型描述器。</summary>
	/// <param name="service">指定的数据服务。</param>
	/// <returns>返回结合数据服务映射元数据的模型描述器，如果无法确定服务的模型类型则返回空(<c>null</c>)。</returns>
	public static ModelDescriptor GetDescriptor(this IDataService service)
	{
		ArgumentNullException.ThrowIfNull(service);
		var modelType = GetModelType(service);
		return modelType == null ? null : GetDescriptor(service, modelType);
	}

	/// <summary>获取指定类型的模型描述器。</summary>
	/// <typeparam name="TModel">指定的数据模型类型。</typeparam>
	/// <returns>返回指定类型的模型描述器。</returns>
	public static ModelDescriptor GetDescriptor<TModel>() => GetDescriptor(typeof(TModel));

	/// <summary>获取指定类型的模型描述器。</summary>
	/// <param name="modelType">指定的数据模型类型。</param>
	/// <returns>返回指定类型的模型描述器。</returns>
	/// <remarks>类型描述器仅包含模型声明元数据，并按规范化后的模型类型全局缓存。</remarks>
	public static ModelDescriptor GetDescriptor(Type modelType)
	{
		modelType = Normalize(modelType);
		return modelType == null ? null : _descriptors.GetOrAdd(modelType, modelType => new ModelDescriptor(modelType));
	}
	#endregion

	#region 模型类型
	/// <summary>获取数据服务声明的模型类型，无法确定时返回空值。</summary>
	/// <param name="service">待检查的数据服务。</param>
	/// <returns>数据服务声明的模型类型。</returns>
	public static Type GetModelType(IDataService service)
	{
		if(service == null)
			return null;

		return _serviceModels.GetOrAdd(service.GetType(), static serviceType =>
		{
			var contracts = serviceType.GetInterfaces();
			Type modelType = null;

			for(int i = 0; i < contracts.Length; i++)
			{
				if(contracts[i].IsGenericType && contracts[i].GetGenericTypeDefinition() == typeof(IDataService<>))
				{
					var type = contracts[i].GetGenericArguments()[0];

					if(modelType == null)
						modelType = type;
					else if(modelType != type)
						throw new InvalidOperationException(string.Format(Properties.Resources.Model_MultipleContracts_Message, serviceType.FullName));
				}
			}

			return modelType;
		});
	}
	#endregion

	#region 私有方法
	private static ModelDescriptor GetDescriptor(IDataService service, Type modelType)
	{
		modelType = Normalize(modelType);
		if(modelType == null)
			return null;

		//服务上下文中的映射可能因服务名或数据访问器而不同，必须使用独立的描述器实例
		var model = new ModelDescriptor(modelType);
		var accessor = service.DataAccess;
		if(accessor == null)
			return model;

		var name = service.Name;
		Metadata.IDataEntity entity = null;
		if(accessor.Mapping is Mapping mapping && !mapping.Entities.TryGetValue(name, out entity))
			return model;

		var schema = accessor.Schema?.Parse(name, "*", modelType);
		Metadata.IDataEntity owner = null;

		foreach(var property in model.Properties)
		{
			if(property is not ModelPropertyDescriptor.SimplexPropertyDescriptor descriptor ||
			   schema?.Find(property.Name)?.Property is not Metadata.IDataEntitySimplexProperty metadata)
				continue;

			//仅提供模式的服务可能只投影了基类属性，先从成员所属映射查找服务实体
			if(entity == null && metadata.Entity is { } source)
			{
				if(string.Equals(source.QualifiedName, name, StringComparison.OrdinalIgnoreCase))
					entity = source;
				else if(owner == null)
				{
					owner = source;
					source.Mapping?.Entities.TryGetValue(name, out entity);
				}
			}

			descriptor.Hint = metadata.Hint;
			descriptor.Alias = metadata.Alias;
			descriptor.DataType = metadata.Type;
			descriptor.Immutable = metadata.Immutable;
			descriptor.Length = metadata.Length;
			descriptor.Precision = metadata.Precision;
			descriptor.Scale = metadata.Scale;
			descriptor.DefaultValue = metadata.DefaultValue;
			descriptor.Nullable = metadata.Nullable;
			descriptor.Sortable = metadata.Sortable;
			descriptor.Sequence = GetSequence(metadata.Sequence);
		}

		entity ??= owner;
		if(entity != null)
		{
			//采用继承链中最近的主键，模型缺失任一成员时不提供主键
			HashSet<Metadata.IDataEntity> visited = null;

			while(!entity.HasKey && !string.IsNullOrEmpty(entity.BaseName))
			{
				if(!(visited ??= new(ReferenceEqualityComparer.Instance)).Add(entity))
					throw new InvalidOperationException(Properties.Resources.Mapping_CircularReference_Message);

				entity = Metadata.DataEntityUtility.Locate(entity, entity.BaseName);
			}

			model.Key = entity.HasKey ? model.ResolveKey(entity.Key.Select(static key => key.Name), out _) : [];
		}

		return model;

		static DataPropertySequence GetSequence(Metadata.IDataEntityPropertySequence sequence)
		{
			if(sequence == null)
				return default;

			var references = sequence.References;
			var names = references == null || references.Length == 0 ? null : new string[references.Length];

			for(int index = 0; names != null && index < names.Length; index++)
				names[index] = references[index].Name;

			return new(sequence.Name, sequence.Seed, sequence.Interval, names);
		}
	}

	private static Type Normalize(Type modelType)
	{
		ArgumentNullException.ThrowIfNull(modelType);
		modelType = GetModelType(modelType);

		//排除基元、枚举、数组、开放泛型、泛型集合以及静态类
		if(modelType.IsPrimitive || modelType.IsEnum || modelType.IsArray || modelType.ContainsGenericParameters ||
		  (modelType.IsGenericType && typeof(System.Collections.IEnumerable).IsAssignableFrom(modelType)) ||
		  (modelType.IsAbstract && modelType.IsSealed))
			return null;

		//对动态模型类进行特殊处理
		while(modelType.IsClass && modelType.Assembly.IsDynamic && modelType.BaseType != null)
			modelType = modelType.BaseType;

		return modelType;
	}
	#endregion
}
