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
using System.Diagnostics;

namespace Zongsoft.Components;

partial class Superviser<T>
{
	// 每轮监测独占一个观察者，旧报告和旧凭证只能操作原来的注册。
	private sealed class Supervision(Superviser<T> owner, object key, IObservable<T> source) : ISupervision<T>, IObserver<T>
	{
		#region 成员字段
		public IDisposable Subscription;
		public TimeSpan? Lifecycle;
		public long Timestamp;
		public uint Errors;
		public bool Published;
		public SupervisableReason Reason;
		#endregion

		#region 公共属性
		public object Key => key;
		public IObservable<T> Source => source;
		public Superviser<T> Owner => Volatile.Read(ref owner);
		public IObservable<T> Observable => this.Owner == null ? null : this.Source;
		#endregion

		#region 监测方法
		public bool Expired(long now) => this.Lifecycle is TimeSpan duration && duration > TimeSpan.Zero && Stopwatch.GetElapsedTime(this.Timestamp, now) >= duration;
		public void OnNext(T value) => this.Owner?.Report(this, null);
		public void OnError(Exception error) => this.Owner?.Report(this, error);
		public void OnCompleted() => this.Owner?.Remove(this, SupervisableReason.Completed);
		public void Dispose() => this.Owner?.Remove(this, SupervisableReason.Manual);
		#endregion

		#region 取消监测
		//调用方持有监测器锁，只有首次摘除才负责清理。
		public bool Detach(SupervisableReason reason)
		{
			if(owner == null)
				return false;

			owner._supervisions.Remove(key ?? source);
			this.Reason = reason;
			Volatile.Write(ref owner, null);
			return true;
		}

		public void Release()
		{
			var subscription = this.Subscription;
			this.Subscription = null;
			source = null;
			key = null;
			subscription?.Dispose();
		}
		#endregion
	}
}
