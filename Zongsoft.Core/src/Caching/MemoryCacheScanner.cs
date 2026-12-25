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

namespace Zongsoft.Caching;

public class MemoryCacheScanner : IDisposable
{
	#region 成员字段
	private readonly Lock _sync;
	private Timer _timer;
	private MemoryCache _cache;
	#endregion

	#region 构造函数
	public MemoryCacheScanner(MemoryCache cache)
	{
		_sync = new();
		_cache = cache ?? throw new ArgumentNullException(nameof(cache));
		_timer = this.CreateTimer(Timeout.InfiniteTimeSpan);
	}
	#endregion

	#region 公共方法
	public void Start()
	{
		lock(_sync)
		{
			ObjectDisposedException.ThrowIf(_cache == null, this);

			if(_timer == null)
				_timer = this.CreateTimer(TimeSpan.Zero);
			else
				_timer.Change(TimeSpan.Zero, _cache.Options.ScanFrequency);
		}
	}

	public void Stop()
	{
		lock(_sync)
			this.ReleaseTimer();
	}
	#endregion

	#region 私有方法
	private Timer CreateTimer(TimeSpan dueTime)
	{
		//后台扫描不应持有创建或重启扫描器时的请求上下文。
		using var flow = ExecutionContext.IsFlowSuppressed() ? default : ExecutionContext.SuppressFlow();
		var timer = new Timer(this.OnTick);

		try
		{
			timer.Change(dueTime, _cache.Options.ScanFrequency);
			return timer;
		}
		catch
		{
			timer.Dispose();
			throw;
		}
	}

	private void ReleaseTimer()
	{
		_timer?.Dispose();
		_timer = null;
	}

	private void OnTick(object state)
	{
		MemoryCache cache;

		lock(_sync)
		{
			//定时器以自身作为回调状态，停止或重启后忽略上一轮已排队的回调。
			if(!ReferenceEquals(state, _timer))
				return;

			cache = _cache;
		}

		cache.Scan();
	}
	#endregion

	#region 处置方法
	public void Dispose()
	{
		lock(_sync)
		{
			_cache = null;
			this.ReleaseTimer();
		}

		//禁止垃圾回收期调用终结方法
		GC.SuppressFinalize(this);
	}
	#endregion
}
