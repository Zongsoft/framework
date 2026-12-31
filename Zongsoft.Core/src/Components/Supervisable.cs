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

namespace Zongsoft.Components;

/// <summary>维护一个观察者。报告直接交给本轮观察者，并发调用可能同时到达。</summary>
public abstract class Supervisable<T> : ISupervisable<T>
{
	#region 成员字段
	private readonly Lock _sync;
	private Subscriber _subscriber;
	#endregion

	#region 构造函数
	protected Supervisable(SupervisableOptions options = null)
	{
		_sync = new();
		this.Options = options;
	}
	#endregion

	#region 公共属性
	public SupervisableOptions Options { get; set; }
	#endregion

	#region 保护属性
	/// <summary>获取本轮通知入口。异步工作应在开始时保存此入口，订阅结束后旧入口自动失效。</summary>
	protected IObserver<T> Observer
	{
		get
		{
			lock(_sync)
				return _subscriber;
		}
	}
	#endregion

	#region 订阅方法
	IDisposable IObservable<T>.Subscribe(IObserver<T> observer)
	{
		ArgumentNullException.ThrowIfNull(observer);
		Subscriber subscriber;

		lock(_sync)
		{
			if(_subscriber != null)
			{
				if(ReferenceEquals(_subscriber.Target, observer))
					return _subscriber;

				throw new InvalidOperationException();
			}

			_subscriber = subscriber = new(this);
		}

		try
		{
			this.OnSubscribed(subscriber);
		}
		catch
		{
			subscriber.Dispose();
			throw;
		}

		lock(_sync)
		{
			//初始化期间不缓存报告。若对象已经关闭，订阅成功后只通知完成
			if(!subscriber.EndedEarly)
			{
				if(_subscriber == subscriber)
					subscriber.Target = observer;

				return subscriber;
			}
		}

		subscriber.Dispose();
		observer.OnCompleted();

		return subscriber;
	}

	protected virtual void OnSubscribed(IObserver<T> observer) { }
	protected virtual void OnUnsupervised(ISuperviser<T> superviser, SupervisableReason reason) { }
	void ISupervisable<T>.OnUnsupervised(ISuperviser<T> superviser, SupervisableReason reason) => this.OnUnsupervised(superviser, reason);
	#endregion

	#region 嵌套子类
	private sealed class Subscriber(Supervisable<T> source) : IObserver<T>, IDisposable
	{
		public volatile IObserver<T> Target;
		public bool EndedEarly { get; private set; }

		public void OnNext(T value) => this.Target?.OnNext(value);
		public void OnError(Exception error)
		{
			ArgumentNullException.ThrowIfNull(error);
			this.Target?.OnError(error);
		}

		public void OnCompleted() => this.Detach(true)?.OnCompleted();
		public void Dispose() => this.Detach(false);

		private IObserver<T> Detach(bool completed)
		{
			var owner = Volatile.Read(ref source);
			if(owner == null)
				return null;

			lock(owner._sync)
			{
				if(owner._subscriber != this)
					return null;

				var target = this.Target;
				if(completed && target == null)
				{
					this.EndedEarly = true;
					return null;
				}

				this.Target = null;
				owner._subscriber = null;
				Volatile.Write(ref source, null);
				return target;
			}
		}
	}
	#endregion
}
