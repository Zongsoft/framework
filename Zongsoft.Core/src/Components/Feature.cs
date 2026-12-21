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

using Zongsoft.Common;
using Zongsoft.Collections;

namespace Zongsoft.Components;

/// <summary>提供创建运行时特性的方法。</summary>
public static class Feature
{
	#region 静态方法
	/// <summary>将共享的布尔结果包装为运行时条件特性。</summary>
	/// <param name="completion">允许投递时结果为真，放弃投递时结果为假。</param>
	/// <returns>实现 <see cref="IPredication"/> 的新特性。同一条件应复用返回的实例，以保持投递顺序。</returns>
	/// <remarks>直接求值会检查当前作用域。事件调度器可以接收延期事件，稍后等待共享结果。</remarks>
	/// <exception cref="InvalidOperationException">指定的结果未初始化。</exception>
	public static IFeature Defer(Completion<bool> completion)
	{
		_ = completion.Operation;
		return new Condition(completion);
	}
	#endregion

	#region 嵌套子类
	internal sealed class Condition(Completion<bool> completion) : IFeature, IPredication
	{
		internal Task<bool> Operation => completion.Operation;

		ValueTask<bool> IPredication.PredicateAsync(object argument, CancellationToken cancellation) => new(completion.WaitAsync(cancellation));
		ValueTask<bool> IPredication.PredicateAsync(object argument, Parameters parameters, CancellationToken cancellation) => new(completion.WaitAsync(cancellation));
	}
	#endregion
}
