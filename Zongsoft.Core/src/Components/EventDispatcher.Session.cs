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

namespace Zongsoft.Components;

partial class EventDispatcher
{
	#region 嵌套子类
	/// <summary>管理一次启动期间的接收、排队和停止。</summary>
	private sealed class Session(EventDispatcher owner, IFeaturePipeline<EventContext> pipeline)
	{
		#region 成员字段
		private bool _closed;
		private readonly HashSet<Delivery> _deliveries = [];
		private readonly Dictionary<IFeature, LinkedList<Delivery>> _queues = new(ReferenceEqualityComparer.Instance);
		#endregion

		#region 公共方法
		public async ValueTask DispatchAsync(EventContext argument, IExecutor<EventContext> executor, IFeature[] features, CancellationToken cancellation)
		{
			//队列只接受有效的特性实例，登记前完成校验以免留下无法释放的投递。
			foreach(var feature in features)
				ArgumentNullException.ThrowIfNull(feature);

			Delivery delivery;

			lock(_deliveries)
			{
				if(_closed)
					throw new InvalidOperationException(Properties.Resources.EventDispatcher_Closed_Message);

				if(_deliveries.Count >= owner.Capacity)
					throw new InvalidOperationException(Properties.Resources.EventDispatcher_CapacityExceeded_Message);

				//每项特性只允许队首投递。后继等待自己成为所有队列的队首，允许中间项独立退出。
				delivery = new Delivery(this, executor, pipeline, features, cancellation);
				_deliveries.Add(delivery);

				foreach(var feature in features)
				{
					if(!_queues.TryGetValue(feature, out var queue))
						_queues.Add(feature, queue = new());
					else
						delivery.Block();

					queue.AddLast(delivery);
				}
			}

			try
			{
				//求值方法返回后已恢复调用方的执行上下文，快照不继承条件回调对环境的修改。
				await delivery.EvaluateAsync(owner, argument).ConfigureAwait(false);
				delivery.Capture(argument);
			}
			catch
			{
				this.Release(delivery);
				throw;
			}

			if(!delivery.Deferred)
			{
				await delivery.ExecuteAsync().ConfigureAwait(false);
				return;
			}

			//不把原调用流的环境事务、请求服务等带入后台投递。
			using var flow = ExecutionContext.IsFlowSuppressed() ? default : ExecutionContext.SuppressFlow();
			_ = Task.Run(delivery.ExecuteAsync);
		}

		public async Task StopAsync()
		{
			Delivery[] deliveries;

			lock(_deliveries)
			{
				_closed = true;
				deliveries = [.. _deliveries];
			}

			foreach(var delivery in deliveries)
				delivery.CancelWaiting();

			await Task.WhenAll(deliveries.Select(delivery => delivery.Finished.Task)).ConfigureAwait(false);
		}

		public void Release(Delivery delivery)
		{
			delivery.Dispose();

			lock(_deliveries)
			{
				foreach(var feature in delivery.Features)
				{
					var queue = _queues[feature];

					if(queue.First.Value != delivery)
					{
						queue.Remove(delivery);
						continue;
					}

					queue.RemoveFirst();

					if(queue.First == null)
						_queues.Remove(feature);
					else
						queue.First.Value.Advance();
				}

				_deliveries.Remove(delivery);
				delivery.Finished.TrySetResult();
			}
		}
		#endregion
	}
	#endregion
}
