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

namespace Zongsoft.Components;

/// <summary>表示一轮监视的共享凭证。任一持有者释放此凭证都会取消该轮监视。</summary>
public interface ISupervision<out T> : IDisposable
{
	/// <summary>获取占用注册键的对象，注册失效后返回 <c>null</c>。取得凭证时订阅可能仍在初始化。</summary>
	IObservable<T> Observable { get; }
}
