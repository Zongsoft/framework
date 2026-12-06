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

using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Features;

/// <summary>提供语句执行单元的执行前和成功完成回调。</summary>
/// <remarks>同一注册实例在一个执行单元内只调用一次，接收声明该实例的全部语句；实例不得保存单次操作的可变状态。</remarks>
public interface IStatementExecutionFeature
{
	/// <summary>在执行单元内任何语句执行之前应用特性。</summary>
	/// <param name="context">当前数据访问上下文。</param>
	/// <param name="statements">声明当前特性的语句快照，包括计划中的从属语句，不表示实际执行结果。</param>
	/// <param name="cancellation">操作的取消令牌。</param>
	/// <returns>表示异步执行前回调的任务。</returns>
	ValueTask OnExecutingAsync(IDataAccessContext context, IReadOnlyList<IStatementBase> statements, CancellationToken cancellation = default);

	/// <summary>在执行单元的所有执行器成功返回之后应用特性。</summary>
	/// <param name="context">当前数据访问上下文。</param>
	/// <param name="statements">与执行前回调相同的声明语句快照。</param>
	/// <param name="cancellation">操作的取消令牌。</param>
	/// <returns>表示异步成功完成回调的任务。</returns>
	/// <remarks>不表示事务已提交或延迟查询已枚举；失败及取消不触发本回调，不应借此释放资源。</remarks>
	ValueTask OnExecutedAsync(IDataAccessContext context, IReadOnlyList<IStatementBase> statements, CancellationToken cancellation = default);
}

/// <summary>按声明顺序应用执行前特性，并按相反顺序通知成功完成。</summary>
public sealed partial class StatementExecutionFeature : IStatementExecutionFeature
{
	private readonly IStatementExecutionFeature[] _features;

	/// <summary>初始化组合执行特性。</summary>
	/// <param name="features">按执行前回调顺序排列的特性，不能包含空值。</param>
	public StatementExecutionFeature(params IStatementExecutionFeature[] features)
	{
		ArgumentNullException.ThrowIfNull(features);
		if(Array.Exists(features, feature => feature == null))
			throw new ArgumentException(null, nameof(features));

		_features = (IStatementExecutionFeature[])features.Clone();
	}

	/// <summary>应用组合中的执行特性。</summary>
	/// <param name="context">当前数据访问上下文。</param>
	/// <param name="statements">声明当前组合特性的语句快照。</param>
	/// <param name="cancellation">操作的取消令牌。</param>
	/// <returns>表示异步特性回调的任务。</returns>
	public async ValueTask OnExecutingAsync(IDataAccessContext context, IReadOnlyList<IStatementBase> statements, CancellationToken cancellation = default)
	{
		foreach(var feature in _features)
		{
			cancellation.ThrowIfCancellationRequested();
			await feature.OnExecutingAsync(context, statements, cancellation).ConfigureAwait(false);
		}
	}

	/// <summary>应用组合中的执行特性。</summary>
	/// <param name="context">当前数据访问上下文。</param>
	/// <param name="statements">声明当前组合特性的语句快照。</param>
	/// <param name="cancellation">操作的取消令牌。</param>
	/// <returns>表示异步特性回调的任务。</returns>
	public async ValueTask OnExecutedAsync(IDataAccessContext context, IReadOnlyList<IStatementBase> statements, CancellationToken cancellation = default)
	{
		for(var i = _features.Length - 1; i >= 0; i--)
		{
			cancellation.ThrowIfCancellationRequested();
			await _features[i].OnExecutedAsync(context, statements, cancellation).ConfigureAwait(false);
		}
	}
}
