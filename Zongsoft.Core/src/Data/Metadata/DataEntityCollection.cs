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
using System.Collections;
using System.Collections.Generic;

namespace Zongsoft.Data.Metadata;

public class DataEntityCollection : ICollection<IDataEntity>
{
	#region 成员字段
	private readonly Mapping _mapping;
	private readonly Collections.SynchronizedDictionary<string, IDataEntity> _dictionary = new(StringComparer.OrdinalIgnoreCase);
	#endregion

	#region 构造函数
	public DataEntityCollection() { }
	internal DataEntityCollection(Mapping mapping) => _mapping = mapping;
	#endregion

	#region 公共属性
	public int Count => _dictionary.Count;
	public IDataEntity this[string qualifiedName] => _dictionary[qualifiedName];
	public IDataEntity this[string name, string @namespace] => _dictionary[DataUtility.Qualify(name, @namespace)];
	#endregion

	#region 公共方法
	public void Add(IDataEntity entity)
	{
		ArgumentNullException.ThrowIfNull(entity);
		if(!this.TryAdd(entity))
			throw new InvalidOperationException(string.Format(Properties.Resources.DataEntity_Duplicate_Message, entity.QualifiedName));
	}

	public bool TryAdd(IDataEntity entity)
	{
		if(entity == null)
			return false;

		this.Register(entity, out var added);
		return added;
	}

	public IDataEntity GetOrAdd(IDataEntity entity) => entity == null ? null : this.Register(entity, out _);
	private IDataEntity Register(IDataEntity entity, out bool added)
	{
		bool inserted = false;
		var result = _dictionary.GetOrAdd(entity.QualifiedName, _ =>
		{
			if(_mapping != null)
			{
				if(entity is Mapping.IMember member)
					member.Bind(_mapping);
				else if(entity.Mapping != _mapping)
					throw new InvalidOperationException(Properties.Resources.Mapping_OwnerReadOnly_Message);
			}

			inserted = true;
			return entity;
		});

		added = inserted;
		return result;
	}

	public bool Contains(string qualifiedName) => qualifiedName != null && _dictionary.ContainsKey(qualifiedName);
	public bool Contains(string name, string @namespace) => name != null && _dictionary.ContainsKey(DataUtility.Qualify(name, @namespace));

	public void Clear() => _dictionary.Clear();
	public bool Remove(string qualifiedName) => qualifiedName != null && _dictionary.Remove(qualifiedName);
	public bool Remove(string name, string @namespace) => name != null && _dictionary.Remove(DataUtility.Qualify(name, @namespace));
	public bool Remove(string qualifiedName, out IDataEntity entity) => _dictionary.Remove(qualifiedName, out entity);
	public bool Remove(string name, string @namespace, out IDataEntity entity) => _dictionary.Remove(DataUtility.Qualify(name, @namespace), out entity);
	public bool TryGetValue(string qualifiedName, out IDataEntity entity) => _dictionary.TryGetValue(qualifiedName, out entity);
	public bool TryGetValue(string name, string @namespace, out IDataEntity entity) => _dictionary.TryGetValue(DataUtility.Qualify(name, @namespace), out entity);
	#endregion

	#region 显式实现
	bool ICollection<IDataEntity>.IsReadOnly => false;
	bool ICollection<IDataEntity>.Contains(IDataEntity entity) => entity != null && _dictionary.ContainsKey(entity.QualifiedName);
	bool ICollection<IDataEntity>.Remove(IDataEntity entity) => entity != null && _dictionary.Remove(entity.QualifiedName);
	void ICollection<IDataEntity>.CopyTo(IDataEntity[] array, int arrayIndex)
	{
		ArgumentNullException.ThrowIfNull(array);
		ArgumentOutOfRangeException.ThrowIfLessThan(arrayIndex, 0);
		ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(arrayIndex, array.Length);

		using var enumerator = _dictionary.GetEnumerator();

		for(int i = arrayIndex; i < array.Length; i++)
		{
			if(enumerator.MoveNext())
				array[i] = enumerator.Current.Value;
			else
				break;
		}
	}
	#endregion

	#region 枚举遍历
	IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();
	public IEnumerator<IDataEntity> GetEnumerator() => _dictionary.Values.GetEnumerator();
	#endregion
}
