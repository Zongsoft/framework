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
using System.Diagnostics;
using System.Collections.Generic;

namespace Zongsoft.Components;

public partial class Superviser<T> : ISuperviser<T>, IEnumerable<IObservable<T>>
{
	#region 事件声明
	private EventHandler<SupervisedEventArgs> _supervised;
	private EventHandler<UnsupervisedEventArgs> _unsupervised;

	/// <summary>在成功订阅并开始监视时发生。</summary>
	public event EventHandler<SupervisedEventArgs> Supervised
	{
		add => this.AddHandler(ref _supervised, value);
		remove => this.RemoveHandler(ref _supervised, value);
	}

	/// <summary>在取消监视并处理订阅凭证后发生。</summary>
	public event EventHandler<UnsupervisedEventArgs> Unsupervised
	{
		add => this.AddHandler(ref _unsupervised, value);
		remove => this.RemoveHandler(ref _unsupervised, value);
	}
	#endregion

	#region 成员字段
	private readonly Lock _sync;
	private readonly Dictionary<object, Supervision> _supervisions;
	private readonly Common.Timer _timer;
	private volatile int _disposing;
	private int _subscriptions; //从开始发布到取消通知返回，包含已摘除但仍在通知的订阅
	#endregion

	#region 构造函数
	public Superviser(SupervisableOptions options = null) : this(TimeSpan.FromSeconds(1), options) { }
	public Superviser(TimeSpan frequency, SupervisableOptions options = null)
	{
		_sync = new();
		_supervisions = new();
		this.Options = options ?? new();
		_timer = new(Common.TimeSpanUtility.Clamp(frequency, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(60)), this.Scan);

		using var flow = ExecutionContext.IsFlowSuppressed() ? default : ExecutionContext.SuppressFlow();
		_timer.Start();
	}
	#endregion

	#region 公共属性
	public int Count
	{
		get
		{
			lock(_sync)
				return _supervisions.Count;
		}
	}

	public bool IsDisposed => _disposing < 0;
	public bool IsDisposing => _disposing > 0;

	/// <summary>获取或设置默认监测选项。</summary>
	public SupervisableOptions Options
	{
		get;
		set => field = value ?? throw new ArgumentNullException(nameof(value));
	}

	public IObservable<T> this[object key]
	{
		get
		{
			lock(_sync)
				return key == null ? null : _supervisions.GetValueOrDefault(key)?.Source;
		}
	}
	#endregion

	#region 公共方法
	public bool Contains(object key) => this[key] != null;
	#endregion

	#region 注册监视
	public ISupervision<T> Supervise(IObservable<T> observable) => this.Supervise(null, observable);
	public ISupervision<T> Supervise(object key, IObservable<T> observable)
	{
		ArgumentNullException.ThrowIfNull(observable);
		var lookup = key ?? observable;
		Supervision supervision;

		while(true)
		{
			lock(_sync)
			{
				ObjectDisposedException.ThrowIf(_disposing != 0, this);
				if(!_supervisions.TryGetValue(lookup, out supervision))
				{
					supervision = new(this, key, observable);
					_supervisions.Add(lookup, supervision);
					break;
				}

				if(!supervision.Expired(Stopwatch.GetTimestamp()))
					return supervision;
				supervision.Detach(SupervisableReason.Inactived);
			}

			//清理可能重新注册同一个键，回到字典重新确认
			this.Cleanup(supervision);
		}

		return this.Subscribe(supervision, observable);
	}

	private Supervision Subscribe(Supervision supervision, IObservable<T> source)
	{
		TimeSpan lifecycle;

		try
		{
			lifecycle = this.GetOptions(source).Lifecycle;
			ObjectDisposedException.ThrowIf(_disposing != 0, this);

			if(supervision.Owner != null)
				supervision.Subscription = source.Subscribe(supervision);
		}
		catch
		{
			lock(_sync)
				supervision.Detach(SupervisableReason.Manual);

			supervision.Release();
			throw;
		}

		lock(_sync)
		{
			if(supervision.Owner != null)
			{
				supervision.Lifecycle = lifecycle;
				supervision.Timestamp = Stopwatch.GetTimestamp();
				_subscriptions++;
			}
		}

		//订阅返回前已经取消，只释放迟到的凭证
		if(!supervision.Lifecycle.HasValue)
		{
			Notify(supervision.Release);
			return supervision;
		}

		Notify(() => this.OnSupervised(supervision.Key, source));

		lock(_sync)
		{
			if(supervision.Owner != null)
			{
				supervision.Published = true;
				return supervision;
			}
		}

		//注册通知期间发生的取消，由注册方在通知退出后完成
		Notify(() => this.Unsubscribe(supervision));
		return supervision;
	}
	#endregion

	#region 取消监视
	public bool Unsupervise(object key) => this.Unsupervise(key, out _);
	public bool Unsupervise(object key, out IObservable<T> observable)
	{
		Supervision supervision;

		lock(_sync)
		{
			if(key == null || !_supervisions.TryGetValue(key, out supervision))
			{
				observable = null;
				return false;
			}

			observable = supervision.Source;
			supervision.Detach(SupervisableReason.Manual);
		}

		this.Cleanup(supervision);
		return true;
	}

	private ValueTask Scan(object state, CancellationToken cancellation)
	{
		this.RemoveAll(true);
		return ValueTask.CompletedTask;
	}

	public void Clear() => this.RemoveAll(false);
	private void RemoveAll(bool expiredOnly)
	{
		List<Supervision> removed = null;

		lock(_sync)
		{
			var now = Stopwatch.GetTimestamp();
			var reason = expiredOnly ? SupervisableReason.Inactived : SupervisableReason.Manual;

			foreach(var supervision in _supervisions.Values)
			{
				if(expiredOnly && !supervision.Expired(now))
					continue;

				supervision.Detach(reason);
				if(supervision.Published)
					(removed ??= []).Add(supervision);
			}
		}

		if(removed == null)
			return;

		foreach(var supervision in removed)
			Notify(() => this.Unsubscribe(supervision));
	}

	private void Remove(Supervision supervision, SupervisableReason reason)
	{
		lock(_sync)
		{
			if(!supervision.Detach(reason))
				return;
		}

		this.Cleanup(supervision);
	}

	private void Cleanup(Supervision supervision)
	{
		if(supervision.Published)
			this.Unsubscribe(supervision);
	}

	private void Unsubscribe(Supervision supervision)
	{
		var source = supervision.Source;
		var key = supervision.Key;

		try
		{
			supervision.Release();
		}
		finally
		{
			if(source is ISupervisable<T> target)
				Notify(() => target.OnUnsupervised(this, supervision.Reason));

			Notify(() => this.OnUnsupervised(key, source, supervision.Reason));

			lock(_sync)
			{
				_subscriptions--;
				this.ReleaseEvents();
			}
		}
	}
	#endregion

	#region 活动报告
	private SupervisableOptions GetOptions(IObservable<T> source) => (source as ISupervisable<T>)?.Options ?? this.Options;
	private void Report(Supervision supervision, Exception error)
	{
		bool expired;
		uint count = 0;
		object key = null;
		IObservable<T> source = null;

		lock(_sync)
		{
			if(supervision.Owner == null || !supervision.Lifecycle.HasValue)
				return;

			var now = Stopwatch.GetTimestamp();
			expired = supervision.Expired(now);

			if(expired)
				supervision.Detach(SupervisableReason.Inactived);
			else
			{
				supervision.Timestamp = now;
				if(error == null)
				{
					supervision.Errors = 0;
					return;
				}

				//在锁内保存本次报告的信息，在锁外判断故障
				key = supervision.Key;
				source = supervision.Source;
				count = ++supervision.Errors;
			}
		}

		if(expired)
			this.Cleanup(supervision);
		else if(this.OnError(key, source, error, count))
			this.Remove(supervision, SupervisableReason.Failed);
	}

	/// <summary>判断是否因当前错误结束本轮监视。</summary>
	/// <param name="key">注册键，未指定时为空。</param>
	/// <param name="observable">报告错误的被监测对象。</param>
	/// <param name="exception">本次报告的错误。</param>
	/// <param name="count">包含本次在内的连续错误次数。</param>
	/// <returns>返回 <c>true</c> 表示因故障结束监视，否则继续监视。</returns>
	/// <remarks>可能并发调用，请根据本次计数快速判断。重连等耗时操作由业务方另行调度。</remarks>
	protected virtual bool OnError(object key, IObservable<T> observable, Exception exception, uint count) => this.GetOptions(observable).HasErrorLimit(out var limit) && count > limit;
	#endregion

	#region 事件触发
	protected virtual void OnSupervised(object key, IObservable<T> observable) => Volatile.Read(ref _supervised)?.Invoke(this, new(key, observable));
	protected virtual void OnUnsupervised(object key, IObservable<T> observable, SupervisableReason reason) => Volatile.Read(ref _unsupervised)?.Invoke(this, new(key, observable, reason));

	//通知失败不改变监测关系，也不影响后续清理。
	private static void Notify(Action action)
	{
		try
		{
			action();
		}
		catch(Exception error)
		{
			try
			{
				Trace.TraceError(error.ToString());
			}
			catch
			{
				// 诊断监听器不能阻止后续清理。
			}
		}
	}

	private void AddHandler<TArgs>(ref EventHandler<TArgs> handlers, EventHandler<TArgs> handler)
	{
		lock(_sync)
		{
			ObjectDisposedException.ThrowIf(_disposing != 0, this);
			handlers += handler;
		}
	}

	private void RemoveHandler<TArgs>(ref EventHandler<TArgs> handlers, EventHandler<TArgs> handler)
	{
		lock(_sync)
			handlers -= handler;
	}

	private void ReleaseEvents()
	{
		//释放时仍在发布的监视关系需要保留配对的取消通知
		if(this.IsDisposed && _subscriptions == 0)
		{
			_supervised = null;
			_unsupervised = null;
		}
	}
	#endregion

	#region 重写方法
	public override string ToString() => $"[{this.GetType().Name}] {this.Options}";
	#endregion

	#region 枚举遍历
	System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => this.GetEnumerator();
	public IEnumerator<IObservable<T>> GetEnumerator()
	{
		lock(_sync)
			return _supervisions.Values.Select(supervision => supervision.Source).ToList().GetEnumerator();
	}
	#endregion

	#region 处置方法
	protected virtual void Dispose(bool disposing) { }
	public void Dispose()
	{
		lock(_sync)
		{
			if(_disposing != 0)
				return;

			_disposing = 1;
		}

		try
		{
			_timer.Dispose();
			this.Clear();
			this.Dispose(true);
		}
		finally
		{
			lock(_sync)
			{
				_disposing = -1;
				this.ReleaseEvents();
			}

			GC.SuppressFinalize(this);
		}
	}
	#endregion
}
