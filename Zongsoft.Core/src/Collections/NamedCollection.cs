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

namespace Zongsoft.Collections;

/// <summary>表示按名称和位置访问的有序集合。</summary>
/// <remarks>名称在添加或替换元素时取得，元素在集合中时应保持名称不变。集合不提供并发写入保护。</remarks>
/// <typeparam name="T">集合的元素类型。</typeparam>
public class NamedCollection<T> : IList<T>, IReadOnlyList<T>
{
	#region 成员字段
	private readonly Func<T, string> _nameSelector;
	private readonly OrderedDictionary<string, T> _items;
	#endregion

	#region 构造函数
	/// <summary>使用指定的名称选择器创建空集合。默认按序号忽略大小写比较名称。</summary>
	/// <param name="nameSelector">获取元素名称的函数。</param>
	/// <param name="comparer">名称比较器，默认为 <see cref="StringComparer.OrdinalIgnoreCase"/>。</param>
	public NamedCollection(Func<T, string> nameSelector, IEqualityComparer<string> comparer = null) : this([], nameSelector, comparer) { }

	/// <summary>按枚举顺序添加初始元素。名称不能为空或重复，默认按序号忽略大小写比较名称。</summary>
	/// <param name="items">初始元素序列。</param>
	/// <param name="nameSelector">获取元素名称的函数。</param>
	/// <param name="comparer">名称比较器，默认为 <see cref="StringComparer.OrdinalIgnoreCase"/>。</param>
	public NamedCollection(IEnumerable<T> items, Func<T, string> nameSelector, IEqualityComparer<string> comparer = null)
	{
		_items = Create(items, nameSelector, comparer);
		_nameSelector = nameSelector;
	}
	#endregion

	#region 公共属性
	/// <summary>获取集合中的元素数量。</summary>
	public int Count => _items.Count;
	/// <summary>获取或替换指定位置的元素。替换时同时更新名称索引。</summary>
	public T this[int index]
	{
		get => _items.GetAt(index).Value;
		set => _items.SetAt(index, GetName(value, _nameSelector), value);
	}
	/// <summary>获取指定名称的元素。</summary>
	public T this[string name] => _items[name];
	#endregion

	#region 公共方法
	/// <summary>判断是否存在指定名称的元素。</summary>
	/// <param name="name">元素名称。</param>
	/// <returns>找到指定名称的元素返回真，否则返回假。</returns>
	public bool Contains(string name) => _items.ContainsKey(name);
	/// <summary>获取指定名称的位置，未找到则返回 -1。</summary>
	/// <param name="name">元素名称。</param>
	/// <returns>从零开始的位置，未找到则返回 -1。</returns>
	public int IndexOf(string name) => _items.IndexOf(name);
	/// <summary>尝试获取指定名称的元素。</summary>
	/// <param name="name">元素名称。</param>
	/// <param name="value">找到的元素，未找到时为默认值。</param>
	/// <returns>找到指定名称的元素返回真，否则返回假。</returns>
	public bool TryGetValue(string name, out T value) => _items.TryGetValue(name, out value);
	/// <summary>尝试获取指定名称的元素及其位置。</summary>
	/// <param name="name">元素名称。</param>
	/// <param name="value">找到的元素，未找到时为默认值。</param>
	/// <param name="index">从零开始的位置，未找到时为 -1。</param>
	/// <returns>找到指定名称的元素返回真，否则返回假。</returns>
	public bool TryGetValue(string name, out T value, out int index) => _items.TryGetValue(name, out value, out index);

	/// <summary>将元素添加到集合末尾。</summary>
	/// <param name="item">要添加的元素。</param>
	public void Add(T item) => _items.Add(GetName(item, _nameSelector), item);
	/// <summary>尝试将元素添加到集合末尾，名称已存在则返回假。</summary>
	/// <param name="item">要添加的元素。</param>
	/// <returns>成功添加返回真，名称已存在则返回假。</returns>
	public bool TryAdd(T item) => _items.TryAdd(GetName(item, _nameSelector), item);
	/// <summary>在指定位置插入元素。</summary>
	/// <param name="index">从零开始的位置。</param>
	/// <param name="item">要添加的元素。</param>
	public void Insert(int index, T item) => _items.Insert(index, GetName(item, _nameSelector), item);
	/// <summary>移除指定名称的元素。</summary>
	/// <param name="name">元素名称。</param>
	/// <returns>成功移除返回真，否则返回假。</returns>
	public bool Remove(string name) => _items.Remove(name);
	/// <summary>移除指定名称的元素并返回被移除的元素。</summary>
	/// <param name="name">元素名称。</param>
	/// <param name="value">被移除的元素，未找到时为默认值。</param>
	/// <returns>成功移除返回真，否则返回假。</returns>
	public bool Remove(string name, out T value) => _items.Remove(name, out value);
	/// <summary>移除指定位置的元素。</summary>
	/// <param name="index">从零开始的位置。</param>
	public void RemoveAt(int index) => _items.RemoveAt(index);
	/// <summary>清空集合。</summary>
	public void Clear() => _items.Clear();
	/// <summary>将集合中的元素按顺序复制到数组中。</summary>
	/// <param name="array">目标数组。</param>
	/// <param name="arrayIndex">目标数组中开始复制的位置。</param>
	public void CopyTo(T[] array, int arrayIndex) => _items.Values.CopyTo(array, arrayIndex);
	#endregion

	#region 显式实现
	bool ICollection<T>.IsReadOnly => false;
	bool ICollection<T>.Contains(T item) => ((ICollection<T>)_items.Values).Contains(item);
	int IList<T>.IndexOf(T item) => ((IList<T>)_items.Values).IndexOf(item);
	bool ICollection<T>.Remove(T item)
	{
		var index = ((IList<T>)this).IndexOf(item);
		if(index < 0)
			return false;

		_items.RemoveAt(index);
		return true;
	}
	#endregion

	#region 内部方法
	internal static OrderedDictionary<string, T> Create(IEnumerable<T> items, Func<T, string> nameSelector, IEqualityComparer<string> comparer)
	{
		ArgumentNullException.ThrowIfNull(items);
		ArgumentNullException.ThrowIfNull(nameSelector);

		var result = new OrderedDictionary<string, T>(comparer ?? StringComparer.OrdinalIgnoreCase);
		foreach(var item in items)
			result.Add(GetName(item, nameSelector), item);

		return result;
	}
	#endregion

	#region 私有方法
	private static string GetName(T item, Func<T, string> nameSelector)
	{
		ArgumentNullException.ThrowIfNull(item);
		var name = nameSelector(item);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		return name;
	}
	#endregion

	#region 枚举遍历
	IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();
	public IEnumerator<T> GetEnumerator() => _items.Values.GetEnumerator();
	#endregion
}
