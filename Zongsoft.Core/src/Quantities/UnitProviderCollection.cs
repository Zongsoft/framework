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

namespace Zongsoft.Quantities;

/// <summary>保存显式注册的单位提供程序，并枚举当前宿主的有效服务。</summary>
public sealed class UnitProviderCollection : IReadOnlyCollection<IUnitProvider>
{
	#region 成员字段
	private readonly List<(IServiceProvider Owner, IUnitProvider Item)> _items = [];
	#endregion

	#region 公共属性
	/// <summary>获取当前有效的单位提供程序数量。</summary>
	public int Count => this.GetSnapshot(Unit.ServiceProvider).Length;
	#endregion

	#region 公共方法
	/// <summary>注册一个单位提供程序，同一实例只添加一次。</summary>
	/// <param name="item">要注册的实例。</param>
	public void Add(IUnitProvider item) => Unit.AddExtension(_items, item);

	/// <summary>移除一个已显式注册的单位提供程序。</summary>
	/// <param name="item">要移除的实例。</param>
	/// <returns>成功移除时返回真。</returns>
	public bool Remove(IUnitProvider item) => Unit.RemoveExtension(_items, item);
	#endregion

	#region 枚举遍历
	public IEnumerator<IUnitProvider> GetEnumerator() => ((IEnumerable<IUnitProvider>)this.GetSnapshot(Unit.ServiceProvider)).GetEnumerator();
	IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();
	#endregion

	#region 内部方法
	internal void RemoveOwned(IServiceProvider owner) => Unit.RemoveOwnedExtensions(_items, owner);
	internal IUnitProvider[] GetSnapshot(IServiceProvider services) => Unit.GetExtensionSnapshot(_items, services);
	#endregion
}
