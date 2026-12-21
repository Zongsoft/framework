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
using System.Runtime.CompilerServices;

namespace Zongsoft.Common;

/// <summary>表示可供多个调用方独立等待的共享操作结果。</summary>
/// <typeparam name="T">操作的结果类型。</typeparam>
/// <remarks>
/// 等待前检查当前调用流是否进入了操作所依赖的作用域。结果已确定时可直接读取。
/// 取得等待任务或等待器后，跨作用域使用它不会重新检查。默认值未初始化，不能用于等待。
/// </remarks>
public readonly struct Completion<T>
{
	#region 成员字段
	private readonly Task<T> _operation;
	private readonly Scoper[] _scopers;
	#endregion

	#region 构造函数
	/// <summary>使用已有任务和可选的作用域创建共享结果。</summary>
	/// <param name="operation">提供结果的任务。</param>
	/// <param name="scopers">操作完成前不能反向等待它的作用域，构造时复制。</param>
	/// <exception cref="ArgumentNullException">任务或任一作用域为空。</exception>
	public Completion(Task<T> operation, params ReadOnlySpan<Scoper> scopers)
	{
		ArgumentNullException.ThrowIfNull(operation);

		_operation = operation;
		_scopers = scopers.ToArray();

		foreach(var scoper in _scopers)
			ArgumentNullException.ThrowIfNull(scoper, nameof(scopers));
	}
	#endregion

	#region 公共属性
	/// <summary>获取操作是否已经结束，包括成功、失败或取消。</summary>
	public bool IsCompleted => this.Operation.IsCompleted;
	#endregion

	#region 内部属性
	internal Task<T> Operation => _operation ?? throw new InvalidOperationException(Properties.Resources.Completion_Uninitialized_Message);
	#endregion

	#region 公共方法
	/// <summary>获取当前调用流等待共享结果的等待器。</summary>
	/// <returns>与 <see cref="WaitAsync"/> 使用相同作用域检查的等待器。</returns>
	public TaskAwaiter<T> GetAwaiter() => this.WaitAsync().GetAwaiter();

	/// <summary>配置等待共享结果时的延续行为。</summary>
	/// <param name="continueOnCapturedContext">是否尝试将延续调度到捕获的上下文。</param>
	/// <returns>使用指定延续行为的可等待对象。</returns>
	public ConfiguredTaskAwaitable<T> ConfigureAwait(bool continueOnCapturedContext) => this.WaitAsync().ConfigureAwait(continueOnCapturedContext);

	/// <summary>等待操作完成，取消本次等待不会影响共享任务或其他等待者。</summary>
	/// <param name="cancellation">本次等待的取消令牌。</param>
	/// <returns>表示本次等待的任务。操作已经结束时优先返回其原始结果。</returns>
	/// <exception cref="InvalidOperationException">结果未初始化，或当前作用域不能等待尚未完成的操作。</exception>
	/// <exception cref="OperationCanceledException">操作或本次等待已取消。</exception>
	public Task<T> WaitAsync(CancellationToken cancellation = default)
	{
		var operation = this.Operation;

		if(!operation.IsCompleted && Scoper.IsAnyEntered(_scopers))
			return Task.FromException<T>(new InvalidOperationException(Properties.Resources.Completion_SelfWait_Message));

		return operation.WaitAsync(cancellation);
	}
	#endregion
}
