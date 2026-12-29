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
using System.Data;
using System.Reflection;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.Common;

public class ModelPopulatorProvider : IDataPopulatorProvider
{
	#region 单例模式
	public static readonly ModelPopulatorProvider Instance = new();
	#endregion

	#region 静态变量
	private static readonly ModelPopulator<object> _value = new(null);
	private static readonly ConcurrentDictionary<PopulatorKey, IDataPopulator> _populators = new();
	private static readonly ConditionalWeakTable<IDataEntity, ConcurrentDictionary<PopulatorKey, IDataPopulator>> _entities = new();
	private static readonly MethodInfo _CreatePopulatorMethod_ = typeof(ModelPopulatorProvider).GetMethod(
		nameof(CreatePopulator),
		1,
		BindingFlags.NonPublic | BindingFlags.Static,
		null,
		[typeof(IDataDriver), typeof(IDataRecord), typeof(IDataEntity)],
		null);
	#endregion

	#region 私有构造
	private ModelPopulatorProvider() { }
	#endregion

	#region 公共方法
	public bool CanPopulate(Type type)
	{
		return !(type.IsPrimitive || type.IsArray || type.IsEnum ||
			Zongsoft.Common.TypeExtension.IsScalarType(type) ||
			Zongsoft.Common.TypeExtension.IsEnumerable(type));
	}
	#endregion

	#region 组装方法
	public IDataPopulator GetPopulator(IDataDriver driver, Type type, IDataRecord record, IDataEntity entity = null)
	{
		// object 直接读取首列，不依赖列名，也无需按结果集结构缓存成员映射。
		if(type == typeof(object) && entity == null)
			return _value;

		var key = new PopulatorKey(driver, type, record, entity);

		var populators = entity == null ? _populators : _entities.GetOrCreateValue(entity);
		return populators.GetOrAdd(key, (key, record) =>
		{
			var method = _CreatePopulatorMethod_.MakeGenericMethod(key.ModelType);
			var invoker = method.CreateDelegate(typeof(Func<,,,>)
				.MakeGenericType(
					typeof(IDataDriver),
					typeof(IDataRecord),
					typeof(IDataEntity),
					typeof(ModelPopulator<>).MakeGenericType(key.ModelType)
				), null);

			return (IDataPopulator)invoker.DynamicInvoke(key.Driver, record, key.Entity);
		}, record);
	}

	private static ModelPopulator<T> CreatePopulator<T>(IDataDriver driver, IDataRecord record, IDataEntity entity = null)
	{
		var populator = new ModelPopulator<T>(entity);

		for(int ordinal = 0; ordinal < record.FieldCount; ordinal++)
		{
			//获取当前列对应的属性名（注意：由查询引擎确保返回的列名就是属性名）
			var name = record.GetName(ordinal);

			//如果属性名的首字符不是字母或下划线则忽略当前列
			if(!IsLetterOrUnderscore(name[0]))
				continue;

			//初始化模型组装器
			Initialize(driver, populator, name, ordinal);
		}

		return populator;
	}
	#endregion

	#region 私有方法
	[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
	private static bool IsLetterOrUnderscore(char chr) =>
		(chr >= 'A' && chr <= 'Z') ||
		(chr >= 'a' && chr <= 'z') || chr == '_';

	private static void Initialize<T>(IDataDriver driver, ModelPopulator<T> populator, string name, int ordinal)
	{
		var index = name.IndexOf('.');
		var members = ModelMemberTokenManager.GetMembers<T>(driver);

		if(index > 0 && index < name.Length - 1)
		{
			if(members.TryGetValue(name.AsSpan()[..index].ToString(), out var member))
			{
				var subsidiary = GetAssociativePopulator(driver, populator, member, name.AsSpan()[(index + 1)..], ordinal);

				if(subsidiary != null && !populator.Members.Contains(member.Name))
					populator.Members.Add(new ModelPopulator<T>.MemberMapping(member, subsidiary));
			}
		}
		else
		{
			if(members.TryGetValue(name, out var member))
			{
				populator.Members.Add(new ModelPopulator<T>.MemberMapping(member, ordinal));
			}
		}
	}

	private static IDataPopulator GetAssociativePopulator<T>(IDataDriver driver, ModelPopulator<T> populator, ModelMemberToken<T> member, ReadOnlySpan<char> children, int ordinal)
	{
		IDataPopulator result;

		if(populator.Members.TryGetValue(member.Name, out var m))
			result = m.Populator;
		else if(populator.Entity is null)
			result = (IDataPopulator)Activator.CreateInstance(typeof(ModelPopulator<>).MakeGenericType(member.Type), [null]);
		else
		{
			if(!populator.Entity.Properties.TryGetValue(member.Name, out var property))
				throw new DataException(string.Format(Properties.Resources.ModelPopulator_PropertyUndefined_Message, member.Name, populator.Entity));

			if(property.IsSimplex)
				throw new DataException(string.Format(Properties.Resources.ModelPopulator_PropertyNotComplex_Message, member.Name, populator.Entity));

			result = (IDataPopulator)Activator.CreateInstance(typeof(ModelPopulator<>).MakeGenericType(member.Type), [((IDataEntityComplexProperty)property).GetTarget()]);
		}

		if(!children.IsEmpty)
			DoInitialize(driver, result, children.ToString(), ordinal);

		return result;
	}

	private static void DoInitialize(IDataDriver driver, object populator, string name, int ordinal)
	{
		var type = populator.GetType().GetGenericArguments()[0];
		var method = typeof(ModelPopulatorProvider).GetMethod(nameof(Initialize), BindingFlags.Static | BindingFlags.NonPublic).MakeGenericMethod(type);
		method.Invoke(null, [driver, populator, name, ordinal]);
	}
	#endregion

	#region 嵌套结构
	private readonly struct PopulatorKey : IEquatable<PopulatorKey>
	{
		public readonly IDataDriver Driver;
		public readonly Type ModelType;
		public readonly IDataEntity Entity;
		public readonly int Record;
		public readonly string[] Fields;

		public PopulatorKey(IDataDriver driver, Type modelType, IDataRecord record, IDataEntity entity)
		{
			this.Driver = driver;
			this.ModelType = modelType;
			this.Entity = entity;
			this.Fields = new string[record.FieldCount];

			var code = new HashCode();
			for(int i = 0; i < record.FieldCount; i++)
			{
				this.Fields[i] = record.GetName(i);
				code.Add(this.Fields[i]);
			}

			this.Record = code.ToHashCode();
		}

		public bool Equals(PopulatorKey other) =>
			this.Driver == other.Driver &&
			this.ModelType == other.ModelType &&
			ReferenceEquals(this.Entity, other.Entity) &&
			this.Record == other.Record &&
			System.Linq.Enumerable.SequenceEqual(this.Fields, other.Fields);

		public override bool Equals(object obj) => obj is PopulatorKey other && this.Equals(other);
		public override int GetHashCode() => HashCode.Combine(this.Driver, this.ModelType, this.Entity, this.Record);
	}
	#endregion
}
