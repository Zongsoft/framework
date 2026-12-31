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

/// <summary>表示按名称和位置访问的只读有序集合。</summary>
/// <remarks>构造时固定元素的名称与顺序，不复制元素对象。修改元素的属性不会重建名称索引。</remarks>
/// <typeparam name="T">集合的元素类型。</typeparam>
public class ReadOnlyNamedCollection<T> : IReadOnlyList<T>
{
	#region 成员字段
	private readonly OrderedDictionary<string, T> _items;
	#endregion

	#region 构造函数
	/// <summary>按枚举顺序创建集合。名称不能为空或重复，默认按序号忽略大小写比较名称。</summary>
	/// <param name="items">初始元素序列。</param>
	/// <param name="nameSelector">获取元素名称的函数。</param>
	/// <param name="comparer">名称比较器，默认为 <see cref="StringComparer.OrdinalIgnoreCase"/>。</param>
	public ReadOnlyNamedCollection(IEnumerable<T> items, Func<T, string> nameSelector, IEqualityComparer<string> comparer = null) =>
		_items = NamedCollection<T>.Create(items, nameSelector, comparer);
	#endregion

	#region 公共属性
	/// <summary>获取集合中的元素数量。</summary>
	public int Count => _items.Count;
	/// <summary>获取指定位置的元素。</summary>
	public T this[int index] => _items.GetAt(index).Value;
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
	#endregion

	#region 枚举遍历
	IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();
	public IEnumerator<T> GetEnumerator() => _items.Values.GetEnumerator();
	#endregion
}
