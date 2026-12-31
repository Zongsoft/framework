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
using System.Threading;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Zongsoft.Data;

/// <summary>按登记顺序保存拦截器。按实例引用去重，增删不影响已经开始的命令。</summary>
public sealed class DataInterceptorCollection : ICollection<IDataInterceptor>
{
	#region 成员字段
	private readonly Lock _sync = new();
	private volatile ReadOnlyCollection<IDataInterceptor> _items = ReadOnlyCollection<IDataInterceptor>.Empty;
	#endregion

	#region 公共属性
	/// <summary>获取已登记的拦截器数量。</summary>
	public int Count => _items.Count;
	#endregion

	#region 公共方法
	/// <summary>将拦截器登记在集合末尾。</summary>
	/// <param name="interceptor">要登记的拦截器。</param>
	/// <returns>登记成功返回 <c>true</c>，同一实例已登记时返回 <c>false</c>。</returns>
	/// <exception cref="ArgumentNullException"><paramref name="interceptor"/> 为空。</exception>
	public bool Add(IDataInterceptor interceptor)
	{
		ArgumentNullException.ThrowIfNull(interceptor);

		lock(_sync)
		{
			if(this.Contains(interceptor))
				return false;

			_items = Array.AsReadOnly<IDataInterceptor>([.. _items, interceptor]);
			return true;
		}
	}

	/// <summary>移除指定的拦截器，不释放该实例。</summary>
	/// <param name="interceptor">已登记的拦截器实例。</param>
	/// <returns>移除成功返回 <c>true</c>，未登记时返回 <c>false</c>。</returns>
	public bool Remove(IDataInterceptor interceptor)
	{
		lock(_sync)
		{
			var index = IndexOf(_items, interceptor);
			if(index < 0)
				return false;

			var items = new IDataInterceptor[_items.Count - 1];

			for(int i = 0; i < items.Length; i++)
				items[i] = _items[i < index ? i : i + 1];

			_items = Array.AsReadOnly(items);
			return true;
		}
	}

	/// <summary>移除所有拦截器，不释放这些实例。</summary>
	public void Clear()
	{
		lock(_sync)
			_items = ReadOnlyCollection<IDataInterceptor>.Empty;
	}

	/// <summary>判断指定的拦截器实例是否已登记。</summary>
	/// <param name="interceptor">要查找的拦截器实例。</param>
	/// <returns>已登记同一实例时返回 <c>true</c>，否则返回 <c>false</c>。</returns>
	public bool Contains(IDataInterceptor interceptor) => IndexOf(_items, interceptor) >= 0;
	#endregion

	#region 内部方法
	internal static IReadOnlyList<IDataInterceptor> Combine(DataInterceptorCollection global, DataInterceptorCollection local)
	{
		var first = global._items;
		var second = local._items;

		if(first.Count == 0)
			return second;
		if(second.Count == 0)
			return first;

		var items = new List<IDataInterceptor>(first.Count + second.Count);
		items.AddRange(first);

		foreach(var item in second)
		{
			if(IndexOf(first, item) < 0)
				items.Add(item);
		}

		return items.AsReadOnly();
	}
	#endregion

	#region 私有方法
	private static int IndexOf(ReadOnlyCollection<IDataInterceptor> items, IDataInterceptor interceptor)
	{
		for(int i = 0; i < items.Count; i++)
		{
			if(ReferenceEquals(items[i], interceptor))
				return i;
		}

		return -1;
	}
	#endregion

	#region 显式实现
	bool ICollection<IDataInterceptor>.IsReadOnly => false;
	void ICollection<IDataInterceptor>.Add(IDataInterceptor item) => this.Add(item);
	void ICollection<IDataInterceptor>.CopyTo(IDataInterceptor[] array, int arrayIndex) => _items.CopyTo(array, arrayIndex);
	#endregion

	#region 枚举遍历
	/// <summary>按登记顺序枚举当前的拦截器快照。</summary>
	/// <returns>不受后续登记或移除操作影响的枚举器。</returns>
	public IEnumerator<IDataInterceptor> GetEnumerator() => _items.GetEnumerator();
	IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();
	#endregion
}
