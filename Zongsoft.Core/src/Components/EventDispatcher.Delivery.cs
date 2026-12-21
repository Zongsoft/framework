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
using System.Runtime.CompilerServices;

namespace Zongsoft.Components;

partial class EventDispatcher
{
	#region 嵌套子类
	/// <summary>保存一次投递的条件、队列进度和事件快照。</summary>
	private sealed class Delivery(Session session, IExecutor<EventContext> executor, IFeaturePipeline<EventContext> pipeline, IFeature[] features, CancellationToken cancellation) : IDisposable
	{
		#region 静态字段
		// 多次投递可能共享同一未决条件。弱键仅标记已经挂接观察器的任务，不延长其生命周期。
		private static readonly ConditionalWeakTable<Task, object> _observed = new();
		#endregion

		#region 成员字段
		private int _pending;
		private TaskCompletionSource _ready;
		private EventContext _context;
		private EventRegistryBase _registry;
		private string _name;
		private byte[] _data;
		private Task<bool> _decision;
		private bool _stopping;
		private CancellationTokenSource _waiting;
		private CancellationTokenRegistration _registration;
		private readonly List<Task<bool>> _conditions = new(features.Length);
		#endregion

		#region 公共属性
		public IFeature[] Features => features;
		public bool Deferred { get; private set; }
		public TaskCompletionSource Finished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
		#endregion

		#region 公共方法
		//会话锁内按特性登记前序依赖，只有全部队列均已晋升至队首才允许投递。
		public void Block()
		{
			if(_pending++ == 0)
				_ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
		}

		public void Advance()
		{
			if(--_pending == 0)
				_ready.SetResult();
		}

		public async ValueTask EvaluateAsync(EventDispatcher owner, EventContext argument)
		{
			//在调用流中求值，取消只作用于本次投递对共享结果的等待。
			foreach(var feature in features)
				_conditions.Add(owner.PredicateAsync(feature, argument, CancellationToken.None).AsTask());

			// 与停止请求同步，未决条件交给后台后才允许停止取消本次等待。
			lock(_conditions)
			{
				_decision = this.DecideAsync();

				if(!_decision.IsCompleted)
				{
					this.Deferred = true;
					_registration = cancellation.UnsafeRegister(static state => ((Delivery)state).CancelWaiting(), this);
					return;
				}
			}

			this.Deferred = await _decision.ConfigureAwait(false) && _ready is { Task.IsCompleted: false };
		}

		//延期时仅保存还原快照所需的注册表和事件名，避免长期持有调用方的实参。
		public void Capture(EventContext argument)
		{
			if(this.Deferred)
			{
				_registry = argument.Registry;
				_name = argument.Name;
				_data = Events.Marshaler.Marshal(argument);
			}
			else
				_context = argument;
		}

		public void CancelWaiting()
		{
			lock(_conditions)
			{
				_stopping = true;

				if(_waiting == null || _decision.IsCompleted)
					return;

				// 停止和调用方取消都只能放弃未决的等待，不能覆盖条件已有的结果。
				var pending = false;

				foreach(var condition in _conditions)
				{
					if(!condition.IsCompleted)
						pending = true;
					else if(!condition.IsCompletedSuccessfully || !condition.Result)
						return;
				}

				if(pending)
					_waiting.Cancel();
			}
		}

		public async Task ExecuteAsync()
		{
			try
			{
				if(!await _decision.ConfigureAwait(false))
					return;

				if(_ready != null)
					await _ready.Task.WaitAsync(cancellation).ConfigureAwait(false);

				cancellation.ThrowIfCancellationRequested();
				var context = _context;

				if(this.Deferred)
				{
					var (argumentType, value, eventParameters) = Events.Marshaler.Unmarshal(_registry[_name], _data);
					context = _registry.GetContext(argumentType, _name, value, eventParameters);
				}

				var parameters = new Collections.Parameters();

				if(pipeline == null)
					await InvokeAsync(context, parameters, cancellation).ConfigureAwait(false);
				else
					await pipeline.ExecuteAsync(InvokeAsync, context, parameters, cancellation).ConfigureAwait(false);
			}
			catch(OperationCanceledException exception) when(this.Deferred && this.IsCanceled(exception.CancellationToken)) { }
			catch(Exception exception) when(this.Deferred)
			{
				Report(exception);
			}
			finally
			{
				session.Release(this);
			}

			ValueTask InvokeAsync(EventContext context, Collections.Parameters parameters, CancellationToken token)
			{
				var invocation = new ExecutorContext<EventContext>(executor, context, parameters, features);
				return this.Deferred && token != cancellation && cancellation.CanBeCanceled && token.CanBeCanceled ?
					this.InvokePipelineAsync(invocation, token) :
					((IExecutor)executor).ExecuteAsync(invocation, token);
			}
		}
		#endregion

		#region 私有方法
		// 管线可能为每次尝试派生独立令牌。只在本次执行和调用方都已取消时还原调用方令牌。
		private async ValueTask InvokePipelineAsync(ExecutorContext<EventContext> context, CancellationToken token)
		{
			try
			{
				await ((IExecutor)executor).ExecuteAsync(context, token).ConfigureAwait(false);
			}
			catch(OperationCanceledException exception) when(exception.CancellationToken == token && token.IsCancellationRequested && cancellation.IsCancellationRequested)
			{
				throw new OperationCanceledException(null, exception, cancellation);
			}
		}

		private bool IsCanceled(CancellationToken token) => token.IsCancellationRequested && (token == cancellation || token == _waiting?.Token);

		private static void Report(Exception exception)
		{
			try { Diagnostics.Logging.GetLogging(typeof(EventDispatcher)).Error(exception); }
			catch { /* 日志后端失败不能产生未观察的后台异常。 */ }
		}

		private Task<bool> DecideAsync()
		{
			Task<bool> first = null;
			List<Task<bool>> pending = null;

			foreach(var condition in _conditions)
			{
				if(condition.IsCompleted)
				{
					if(!condition.IsCompletedSuccessfully || !condition.Result)
						return condition;
				}
				else if(first == null)
					first = condition;
				else if(!ReferenceEquals(first, condition))
					(pending ??= [first]).Add(condition);
			}

			if(first == null)
				return Task.FromResult(true);

			// 接收期间的取消直接传回原令牌。只有确实要等待条件时才创建独立的取消源。
			cancellation.ThrowIfCancellationRequested();
			if(_stopping)
				return Task.FromResult(false);

			_waiting = new();
			if(pending == null)
				return first.WaitAsync(_waiting.Token);

			// 只有多个条件未决时才组合等待。保留原始条件集合供停止和观察迟到故障使用。
			using var flow = ExecutionContext.IsFlowSuppressed() ? default : ExecutionContext.SuppressFlow();
			return WaitAsync(pending, _waiting.Token);
		}

		private static async Task<bool> WaitAsync(List<Task<bool>> pending, CancellationToken cancellation)
		{
			// 让取消直接结束 WhenAny，并撤销其它条件上的等待。
			var canceled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			using var registration = cancellation.UnsafeRegister(static (state, token) => ((TaskCompletionSource<bool>)state).TrySetCanceled(token), canceled);
			pending.Insert(0, canceled.Task);

			while(pending.Count > 1)
			{
				var completed = await Task.WhenAny(pending).ConfigureAwait(false);

				if(!await completed.ConfigureAwait(false))
					return false;

				// 同一次唤醒可以放行多个条件。按各自的完成状态移除，避免使用任务自定义的相等性。
				pending.RemoveAll(static condition => condition.IsCompletedSuccessfully && condition.Result);
			}

			// 停止可能在本轮唤醒后、其余条件全部放行前取消等待。
			cancellation.ThrowIfCancellationRequested();
			return true;
		}
		#endregion

		#region 处置方法
		public void Dispose()
		{
			// 不等待已开始的取消回调，回调与释放在同一把锁下检查等待源。
			_registration.Unregister();

			lock(_conditions)
			{
				_waiting?.Cancel();
				_waiting?.Dispose();
				_waiting = null;
			}

			//否决、取消或准备失败时，尚未消费的共享条件仍可能失败。观察器不能保留本次事件的调用环境。
			if(_decision is { IsCompletedSuccessfully: true, Result: true })
				return;

			using var flow = ExecutionContext.IsFlowSuppressed() ? default : ExecutionContext.SuppressFlow();

			if(_decision != null)
				Observe(_decision);

			foreach(var condition in _conditions)
				Observe(condition);

			static void Observe(Task task)
			{
				if(task.IsCompleted)
				{
					_ = task.Exception;
					return;
				}

				if(!_observed.TryAdd(task, null))
					return;

				_ = task.ContinueWith(static failed => _ = failed.Exception,
					CancellationToken.None,
					TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
			}
		}
		#endregion
	}
	#endregion
}
