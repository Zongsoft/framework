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
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Common;

namespace Zongsoft.Components;

/// <summary>在调用环境允许时执行事件；拥有有界的延期工作及其生命周期。</summary>
/// <remarks>启动后才能调度。停止时放弃尚未就绪的工作，等待已就绪的投递结束。延期数据只保存在内存中。</remarks>
public partial class EventDispatcher : WorkerBase, IEventDispatcher
{
	#region 成员字段
	private Session _session;
	private IFeaturePipeline<EventContext> _pipeline;
	private readonly IFeatureProvider _provider;
	#endregion

	#region 构造函数
	/// <summary>使用 <see cref="FeatureProvider.Default"/> 创建调度器。</summary>
	public EventDispatcher() : this(null) { }

	/// <summary>创建具有指定特性提供者和容量的调度器。</summary>
	/// <param name="provider">捕获运行时特性的提供者；<see langword="null"/> 使用 <see cref="FeatureProvider.Default"/>。显式指定的提供者负责全部特性来源。</param>
	/// <param name="capacity">未完成工作数上限，必须大于零。</param>
	public EventDispatcher(IFeatureProvider provider, int capacity = 1024)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);

		_provider = provider ?? FeatureProvider.Default;
		this.Capacity = capacity;
	}
	#endregion

	#region 公共属性
	/// <summary>获取尚未结束的工作数量上限；达到上限时拒绝接收，不等待环境释放容量。</summary>
	public int Capacity { get; }

	/// <summary>获取或设置环境允许后用于实际投递的策略管线；仅允许在停止时设置。</summary>
	/// <value>可选的投递策略管线；<see langword="null"/> 表示直接执行投递。</value>
	/// <remarks>管线实例在多次投递及启停之间复用，必须支持并发执行；其资源由装配方管理。等待环境的时间不计入管线，运行时环境特性不会用于构建策略。</remarks>
	/// <exception cref="InvalidOperationException">调度器未停止。</exception>
	public IFeaturePipeline<EventContext> Pipeline
	{
		get => _pipeline;
		set
		{
			if(this.State != WorkerState.Stopped)
				throw new InvalidOperationException();

			_pipeline = value;
		}
	}
	#endregion

	#region 公共方法
	/// <summary>捕获调用环境的特性，并立即执行或接收延期事件。</summary>
	/// <param name="argument">待调度的事件上下文。</param>
	/// <param name="executor">环境允许后执行远程投递的执行器。</param>
	/// <param name="cancellation">取消本次等待及投递的令牌。</param>
	/// <returns>立即执行完成或延期接收完成的任务。</returns>
	/// <remarks>停止和释放会等待本次投递。条件、策略管线和执行器不得在回调内等待所属调度器停止或释放。</remarks>
	public ValueTask DispatchAsync(EventContext argument, IExecutor<EventContext> executor, CancellationToken cancellation = default)
	{
		ArgumentNullException.ThrowIfNull(argument);
		ArgumentNullException.ThrowIfNull(executor);
		cancellation.ThrowIfCancellationRequested();

		var session = Volatile.Read(ref _session) ?? throw new InvalidOperationException(Properties.Resources.EventDispatcher_Closed_Message);

		//必须在原调用流捕获环境，后台工作只使用绑定后的特性。
		var features = _provider is FeatureProvider provider ?
			provider.Capture() :
			(_provider.GetFeatures() ?? []).Distinct<IFeature>(ReferenceEqualityComparer.Instance).ToArray();

		return session.DispatchAsync(argument, executor, features, cancellation);
	}
	#endregion

	#region 扩展方法
	/// <summary>取得共享条件结果或通过 <see cref="IPredication"/> 求值执行条件。</summary>
	/// <param name="feature">已捕获的运行时特性。</param>
	/// <param name="argument">待调度的事件上下文，其参数集同时传给条件求值方法。</param>
	/// <param name="cancellation">条件求值的取消令牌；调度器使用 <see cref="CancellationToken.None"/>，单次事件的取消作用于结果等待。</param>
	/// <returns>允许执行返回 <see langword="true"/>，放弃执行返回 <see langword="false"/>。</returns>
	/// <remarks>派生类应将未完成的条件交给调度器等待，避免在产生结果的调用流中等待该条件。</remarks>
	protected virtual ValueTask<bool> PredicateAsync(IFeature feature, EventContext argument, CancellationToken cancellation) => feature switch
	{
		//只有显式包装的共享条件才交给投递会话稍后等待。直接求值仍检查反向等待。
		Feature.Condition condition => new(condition.Operation.WaitAsync(cancellation)),
		IPredication predicate => predicate.PredicateAsync(argument, argument.Parameters, cancellation),
		_ => throw new NotSupportedException(string.Format(Properties.Resources.EventDispatcher_FeatureUnsupported_Message, feature?.GetType())),
	};

	/// <summary>创建用于接收事件的调度会话。</summary>
	/// <param name="args">启动参数。</param>
	/// <param name="cancellation">启动操作的取消令牌。</param>
	/// <returns>调度会话初始化完成的任务。</returns>
	protected override Task OnStartAsync(string[] args, CancellationToken cancellation)
	{
		Volatile.Write(ref _session, new Session(this, _pipeline));
		return Task.CompletedTask;
	}

	/// <summary>关闭接收入口，放弃尚未就绪的事件并等待允许投递的事件结束。</summary>
	/// <param name="args">停止参数。</param>
	/// <param name="cancellation">停止操作的取消令牌；会话清理开始后等待其完整结束。</param>
	/// <returns>当前调度会话结束的任务。</returns>
	protected override async Task OnStopAsync(string[] args, CancellationToken cancellation)
	{
		var session = Volatile.Read(ref _session);

		if(session != null)
		{
			await session.StopAsync().ConfigureAwait(false);
			Interlocked.CompareExchange(ref _session, null, session);
		}
	}
	#endregion
}
