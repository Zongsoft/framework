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
using System.Reflection;
using System.Collections.Generic;
using System.Collections.Concurrent;

using Zongsoft.Common;
using Zongsoft.Reflection;

namespace Zongsoft.Data;

/// <summary>提供条件转换的静态类。</summary>
public static class Criteria
{
	#region 静态变量
	private static readonly ConcurrentDictionary<Type, CriteriaDescriptor> _cache = new();
	#endregion

	#region 公共方法
	public static ICondition Transform(this IModel criteria, string path = null)
	{
		if(criteria == null)
			return null;

		var changes = criteria.GetChanges();

		if(changes == null || changes.Count == 0)
			return null;

		var descriptor = GetDescriptor(criteria.GetType());

		if(changes.Count == 1)
			return GetCondition(criteria, descriptor.Properties[changes.First().Key], path);

		var conditions = ConditionCollection.And(changes.Select(p => GetCondition(criteria, descriptor.Properties[p.Key], path)));
		return conditions.Count == 0 ? null : conditions;
	}

	public static ICondition Transform<TCriteria>(string expression, bool strict) => Transform(typeof(TCriteria), expression, 0, -1, strict);
	public static ICondition Transform(Type criteriaType, string expression, bool strict) => Transform(criteriaType, expression, 0, -1, strict);

	public static ICondition Transform<TCriteria>(string expression, int start = 0, int count = -1, bool strict = true) => Transform(typeof(TCriteria), expression, start, count, strict);
	public static ICondition Transform(Type criteriaType, string expression, int start = 0, int count = -1, bool strict = true)
	{
		if(criteriaType == null)
			throw new ArgumentNullException(nameof(criteriaType));

		KeyValuePair<string, string>[] members;

		if(strict)
			members = CriteriaParser.Parse(expression, start, count);
		else if(!CriteriaParser.TryParse(expression, start, count, out members))
			return null;

		return Transform(criteriaType, members, strict);
	}

	public static ICondition Transform<TCriteria>(IEnumerable<KeyValuePair<string, string>> members, bool strict = true) => Transform(typeof(TCriteria), members, strict);
	public static ICondition Transform(Type criteriaType, IEnumerable<KeyValuePair<string, string>> members, bool strict = true)
	{
		if(criteriaType == null)
			throw new ArgumentNullException(nameof(criteriaType));

		if(members == null || !members.Any())
			return null;

		if(!typeof(IModel).IsAssignableFrom(criteriaType))
			throw new ArgumentException(string.Format(Properties.Resources.Criteria_InvalidType_Message, criteriaType.FullName));

		var instance = Create(criteriaType);

		foreach(var member in members)
		{
			if(!TrySetValue(instance, member.Key, member.Value) && strict)
				throw new DataArgumentException(member.Key, string.Format(Properties.Resources.Criteria_UndefinedCondition_Message, member.Key, criteriaType.FullName));
		}

		return Transform(instance);
	}
	#endregion

	#region 私有方法
	private static IModel Create(Type type) => (IModel)(type.IsAbstract ? Model.Build(type) : Activator.CreateInstance(type));
	private static CriteriaDescriptor GetDescriptor(Type type) => _cache.GetOrAdd(type, static type => new CriteriaDescriptor(type));

	private static bool TrySetValue(IModel criteria, ReadOnlySpan<char> path, string value)
	{
		//先核实完整的条件路径，避免无效的子条件改变上级模型
		var descriptor = GetDescriptor(criteria.GetType());
		List<CriteriaPropertyDescriptor> parents = null;

		int index;
		while((index = path.IndexOf('.')) >= 0)
		{
			if(!descriptor.TryGetProperty(path[..index], out var parent) || !typeof(IModel).IsAssignableFrom(parent.PropertyType))
				return false;

			(parents ??= []).Add(parent);
			descriptor = GetDescriptor(parent.PropertyType);
			path = path[(index + 1)..];
		}

		if(!descriptor.TryGetProperty(path, out var property))
			return false;

		if(parents != null)
		{
			foreach(var parent in parents)
			{
				if(!criteria.TryGetValue(parent.Name, out var current) || current == null)
				{
					current = Create(parent.PropertyType);

					if(!criteria.TrySetValue(parent.Name, current))
						return false;
				}

				criteria = (IModel)current;
			}
		}

		return criteria.TrySetValue(property.Name, ConvertValue(property.PropertyType, value));
	}

	private static object ConvertValue(Type type, string value)
	{
		if((type == typeof(bool) || type == typeof(bool?)) && string.IsNullOrEmpty(value))
			return true;

		if(!type.IsArray && !type.IsCollection())
			return Common.Convert.ConvertValue(value, type);

		var elementType = type.GetCollectionElementType();
		var parts = value.Trim('(', ')', '[', ']').Slice(',').Select(p => Common.Convert.ConvertValue(p, elementType)).ToArray();

		if(type.IsArray)
		{
			var array = Array.CreateInstance(elementType, parts.Length);
			Array.Copy(parts, array, parts.Length);
			return array;
		}

		var list = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(elementType));

		for(int i = 0; i < parts.Length; i++)
			list.Add(parts[i]);

		return list;
	}

	private static ICondition GetCondition(IModel criteria, CriteriaPropertyDescriptor property, string path = null)
	{
		//如果当前属性值为默认值，则忽略它
		if(property == null)
			return null;

		//获取当前属性对应的条件名数组
		var names = property.Attribute == null || property.Attribute.Names == null || property.Attribute.Names.Length == 0 ?
			[property.Name] :
			property.Attribute.Names;

		//创建转换器上下文
		var context = new ConditionConverterContext(criteria,
			property.Attribute == null ? ConditionBehaviors.IgnoreNullOrEmpty : property.Attribute.Behaviors,
			path,
			names,
			property.PropertyType,
			property.GetValue(criteria),
			property.Operator);

		//如果当前属性指定了特定的转换器，则使用该转换器来处理
		if(property.Converter != null)
			return property.Converter.Convert(context);

		//使用默认转换器进行转换处理
		return ConditionConverter.Default.Convert(context);
	}
	#endregion

	#region 嵌套子类
	private class CriteriaDescriptor
	{
		public readonly Type Type;
		public readonly Dictionary<string, CriteriaPropertyDescriptor> Properties;

		public CriteriaDescriptor(Type type)
		{
			this.Type = type;

			var properties = type.GetProperties(BindingFlags.Instance | BindingFlags.Public);
			this.Properties = new Dictionary<string, CriteriaPropertyDescriptor>(StringComparer.OrdinalIgnoreCase);

			foreach(var property in properties)
			{
				if(!property.CanRead)
					continue;

				var attribute = property.GetCustomAttribute<ConditionAttribute>(true);

				if(attribute != null && attribute.Ignored)
					continue;

				var descriptor = new CriteriaPropertyDescriptor(property, attribute);
				this.Properties.Add(property.Name, descriptor);

				foreach(var alias in property.GetCustomAttributes<Components.AliasAttribute>(true))
				{
					if(!string.IsNullOrWhiteSpace(alias.Alias))
						this.Properties.TryAdd(alias.Alias, descriptor);
				}
			}
		}

		public bool TryGetProperty(ReadOnlySpan<char> name, out CriteriaPropertyDescriptor property) =>
			this.Properties.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(name.Trim(), out property) && property.PropertyInfo.CanWrite;
	}

	private class CriteriaPropertyDescriptor
	{
		public readonly string Name;
		public readonly Type PropertyType;
		public readonly PropertyInfo PropertyInfo;
		public readonly ConditionAttribute Attribute;
		public readonly IConditionConverter Converter;

		public CriteriaPropertyDescriptor(PropertyInfo property, ConditionAttribute attribute)
		{
			this.PropertyInfo = property;
			this.Attribute = attribute;
			this.Name = property.Name;
			this.PropertyType = property.PropertyType;

			if(attribute != null && attribute.ConverterType != null)
				this.Converter = Activator.CreateInstance(attribute.ConverterType) as IConditionConverter;
			else
			{
				var propertyType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;

				if(propertyType.IsGenericType && propertyType.GetGenericTypeDefinition() == typeof(Mixture<>))
					this.Converter = (IConditionConverter)Activator.CreateInstance(typeof(MixtureConverter<>).MakeGenericType(propertyType.GenericTypeArguments[0]));
			}
		}

		public ConditionOperator? Operator => this.Attribute?.Operator;
		public object GetValue(object target) => Reflector.GetValue(this.PropertyInfo, ref target);
	}
	#endregion
}
