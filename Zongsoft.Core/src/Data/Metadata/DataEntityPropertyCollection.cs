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
using System.Collections;
using System.Collections.Generic;

namespace Zongsoft.Data.Metadata;

public class DataEntityPropertyCollection(IDataEntity entity) : ICollection<IDataEntityProperty>
{
	#region 成员字段
	private readonly IDataEntity _entity = entity ?? throw new ArgumentNullException(nameof(entity));
	private readonly Collections.SynchronizedDictionary<string, IDataEntityProperty> _dictionary = new(StringComparer.OrdinalIgnoreCase);
	#endregion

	#region 公共属性
	public int Count => _dictionary.Count;
	public IDataEntityProperty this[string name] => _dictionary[name];
	#endregion

	#region 集合方法
	public void Add(IDataEntityProperty property)
	{
		ArgumentNullException.ThrowIfNull(property);

		if(!this.TryAdd(property))
			throw new InvalidOperationException(string.Format(Properties.Resources.DataEntity_DuplicateProperty_Message, property.Name));
	}

	public bool TryAdd(IDataEntityProperty property)
	{
		if(property == null)
			return false;

		this.Register(property, out var added);
		return added;
	}

	public IDataEntityProperty GetOrAdd(IDataEntityProperty property) => property == null ? null : this.Register(property, out _);

	public void Clear()
	{
		_dictionary.Clear();
		_entity.SetKey();
	}

	public bool Contains(string name) => name != null && _dictionary.ContainsKey(name);
	public bool Remove(string name) => name != null && this.Remove(name, out _);
	public bool Remove(string name, out IDataEntityProperty property)
	{
		if(!_dictionary.Remove(name, out property))
			return false;

		this.RemoveKey(property);
		return true;
	}

	public bool TryGetValue(string name, out IDataEntityProperty property) => _dictionary.TryGetValue(name, out property);
	#endregion

	#region 公共方法
	public void Replace(IDataEntityProperty property)
	{
		if(property == null)
			return;

		if(property.IsSimplex(out var simplex))
			this.Replace(simplex);
		else if(property.IsComplex(out var complex))
			this.Replace(complex);
	}

	public void Replace(IDataEntitySimplexProperty property)
	{
		if(property == null || this.TryAdd(property))
			return;

		if(this[property.Name].IsSimplex)
		{
			var simplex = (IDataEntitySimplexProperty)this[property.Name];

			simplex.Type = property.Type;
			simplex.Hint = property.Hint;
			simplex.Alias = property.Alias;
			simplex.Length = property.Length;
			simplex.Precision = property.Precision;
			simplex.Scale = property.Scale;
			simplex.Nullable = property.Nullable;
			simplex.Sortable = property.Sortable;
			simplex.Immutable = property.Immutable;
			simplex.Sequence = property.Sequence;
			simplex.DefaultValue = property.DefaultValue;
		}
	}

	public void Replace(IDataEntityComplexProperty property)
	{
		if(property == null || this.TryAdd(property))
			return;

		if(this[property.Name].IsComplex)
		{
			var complex = (IDataEntityComplexProperty)this[property.Name];

			complex.Hint = property.Hint;
			complex.Immutable = property.Immutable;
			complex.Behaviors = property.Behaviors;
			complex.Multiplicity = property.Multiplicity;
		}
	}

	public DataEntitySimplexProperty Simplex(string name, DataType type, bool nullable, bool immutable = false)
	{
		var property = new DataEntitySimplexProperty(name, type, nullable, immutable);
		this.Add(property);
		return property;
	}

	public DataEntitySimplexProperty Simplex(string name, DataType type, int length, bool nullable, bool immutable = false)
	{
		var property = new DataEntitySimplexProperty(name, type, length, nullable, immutable);
		this.Add(property);
		return property;
	}

	public DataEntitySimplexProperty Simplex(string name, DataType type, byte precision, byte scale, bool nullable, bool immutable = false)
	{
		var property = new DataEntitySimplexProperty(name, type, precision, scale, nullable, immutable);
		this.Add(property);
		return property;
	}

	public DataEntityComplexProperty Complex(string name, string port, DataEntityComplexPropertyBehaviors behaviors = DataEntityComplexPropertyBehaviors.None) => this.Complex(name, port, true, behaviors);
	public DataEntityComplexProperty Complex(string name, string port, bool immutable, DataEntityComplexPropertyBehaviors behaviors = DataEntityComplexPropertyBehaviors.None)
	{
		var property = new DataEntityComplexProperty(name, port, immutable, behaviors);
		this.Add(property);
		return property;
	}

	public DataEntityComplexProperty Complex(string name, string port, bool immutable, DataAssociationMultiplicity multiplicity, params DataAssociationLink[] links) =>
		this.Complex(name, port, immutable, DataEntityComplexPropertyBehaviors.None, multiplicity, links);
	public DataEntityComplexProperty Complex(string name, string port, DataEntityComplexPropertyBehaviors behaviors, DataAssociationMultiplicity multiplicity, params DataAssociationLink[] links) =>
		this.Complex(name, port, true, behaviors, multiplicity, links);
	public DataEntityComplexProperty Complex(string name, string port, bool immutable, DataEntityComplexPropertyBehaviors behaviors, DataAssociationMultiplicity multiplicity, params DataAssociationLink[] links)
	{
		var property = new DataEntityComplexProperty(name, port, immutable, behaviors, multiplicity, links);
		this.Add(property);
		return property;
	}
	#endregion

	#region 私有方法
	private void RemoveKey(IDataEntityProperty property)
	{
		var keys = _entity.Key;
		if(keys is { Length: > 0 } && keys.Contains(property, ReferenceEqualityComparer.Instance))
			_entity.SetKey([.. keys.Where(key => !ReferenceEquals(key, property)).Select(static key => key.Name)]);
	}

	private IDataEntityProperty Register(IDataEntityProperty property, out bool added)
	{
		bool inserted = false;
		DataEntityBase previous = null;
		var result = _dictionary.GetOrAdd(property.Name, _ =>
		{
			if(!ReferenceEquals(_entity, property.Entity))
			{
				if(_entity is not DataEntityBase entity || property is not DataEntityPropertyBase member)
					throw new InvalidOperationException(Properties.Resources.DataEntityProperty_OwnerReadOnly_Message);

				//仅允许转移尚未绑定到映射的临时定义
				lock(member)
				{
					if(member.Entity?.Mapping != null)
						throw new InvalidOperationException(Properties.Resources.DataEntityProperty_OwnerReadOnly_Message);

					previous = member.Entity;
					member.Entity = entity;
				}
			}

			inserted = true;
			return property;
		});

		// 离开当前集合的写锁后再更新原实体的主键。
		previous?.Properties.RemoveKey(property);
		added = inserted;
		return result;
	}
	#endregion

	#region 显式实现
	bool ICollection<IDataEntityProperty>.IsReadOnly => false;
	bool ICollection<IDataEntityProperty>.Contains(IDataEntityProperty property) =>
		property != null && _dictionary.TryGetValue(property.Name, out var member) && ReferenceEquals(property, member);
	bool ICollection<IDataEntityProperty>.Remove(IDataEntityProperty property) =>
		((ICollection<IDataEntityProperty>)this).Contains(property) && this.Remove(property.Name);
	void ICollection<IDataEntityProperty>.CopyTo(IDataEntityProperty[] array, int arrayIndex)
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
	public IEnumerator<IDataEntityProperty> GetEnumerator() => _dictionary.Values.GetEnumerator();
	#endregion
}
