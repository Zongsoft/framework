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
using System.Threading.Tasks;
using System.Collections.Generic;

namespace Zongsoft.Quantities;

/// <summary>提供由同一来源维护的单位定义。</summary>
public interface IUnitProvider
{
	/// <summary>获取本提供方拥有的单位。返回的数据属于此次查询。</summary>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>可异步枚举的单位序列。</returns>
	IAsyncEnumerable<IUnit> GetAsync(CancellationToken cancellation = default);
}
