using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.Extensions.Primitives;

using Zongsoft.Components;

namespace Zongsoft.Caching.Tests;

public class MemoryCacheScannerTest
{
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Start_IdleCache_RaisesExpirationWithoutTouchingEntries(bool sliding)
	{
		using var cache = new MemoryCache(TimeSpan.FromSeconds(1));
		using var scanner = new MemoryCacheScanner(cache);
		var evicted = new TaskCompletionSource<CacheEvictedEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
		cache.Evicted += (_, args) => evicted.TrySetResult(args);
		cache.SetValue("permanent", "retained");
		cache.SetValue("expiring", "value", sliding ? new MemoryCache.Expiration(TimeSpan.FromMilliseconds(1500)) : new MemoryCache.Expiration(DateTimeOffset.UtcNow.AddMilliseconds(1500)));

		scanner.Start();
		//不读取缓存条目，由定时器独立触发过期通知。
		var args = await evicted.Task.WaitAsync(_timeout);
		Assert.Equal("expiring", args.Key);
		Assert.Equal("value", args.Value);
		Assert.Equal(CacheEvictedReason.Expired, args.Reason);
		Assert.Equal(1, cache.Count);
		Assert.Equal("retained", cache.GetValue<string>("permanent"));
	}

	[Fact]
	public async Task Stop_ThenStart_ResumesPassiveTokenExpiration()
	{
		using var cache = new MemoryCache(TimeSpan.FromSeconds(1));
		using var scanner = new MemoryCacheScanner(cache);
		var token = new ScanToken();
		cache.SetValue("probe", "value", token);
		var scanned = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var evicted = new TaskCompletionSource<CacheEvictedEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
		token.Callback = () => scanned.TrySetResult();
		cache.Evicted += (_, args) => evicted.TrySetResult(args);

		scanner.Start();
		await scanned.Task.WaitAsync(_timeout);
		scanner.Stop();
		//停止不等待已经触发的后台检查，重启后验证被动令牌的逐出通知。
		token.Callback = token.Expire;
		scanner.Start();
		var args = await evicted.Task.WaitAsync(_timeout);
		Assert.Equal("probe", args.Key);
		Assert.Equal("value", args.Value);
		Assert.Equal(CacheEvictedReason.Depended, args.Reason);
		Assert.Equal(0, cache.Count);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Start_TimerDoesNotCaptureCallerContext(bool restart)
	{
		using var cache = new MemoryCache(TimeSpan.FromMinutes(1));
		var token = ObserveTicks(cache);
		var observed = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
		var marker = new object();
		var local = new AsyncLocal<object> { Value = marker };
		using var scanner = new MemoryCacheScanner(cache);

		if(restart)
			scanner.Stop();

		token.Callback = () => observed.TrySetResult(local.Value);
		scanner.Start();
		Assert.False(ExecutionContext.IsFlowSuppressed());
		Assert.Same(marker, local.Value);
		Assert.Null(await observed.Task.WaitAsync(_timeout));
	}

	[Fact]
	public void Start_PreservesExistingFlowSuppression()
	{
		using var cache = new MemoryCache();

		using(ExecutionContext.SuppressFlow())
		{
			using var scanner = new MemoryCacheScanner(cache);
			Assert.True(ExecutionContext.IsFlowSuppressed());
			scanner.Start();
			scanner.Stop();
			scanner.Start();
			Assert.True(ExecutionContext.IsFlowSuppressed());
		}

		Assert.False(ExecutionContext.IsFlowSuppressed());
	}

	[Fact]
	public void InvalidPeriod_RestoresFlowAndAllowsRetry()
	{
		using var cache = new MemoryCache();
		using var scanner = new MemoryCacheScanner(cache);
		scanner.Stop();
		cache.Options.ScanFrequency = TimeSpan.FromDays(50);

		Assert.Throws<ArgumentOutOfRangeException>("period", () => new MemoryCacheScanner(cache));
		Assert.False(ExecutionContext.IsFlowSuppressed());
		Assert.Throws<ArgumentOutOfRangeException>("period", scanner.Start);
		Assert.False(ExecutionContext.IsFlowSuppressed());
		Assert.Null(GetField<Timer>(scanner, "_timer"));

		cache.Options.ScanFrequency = TimeSpan.FromMinutes(1);
		scanner.Start();
		Assert.NotNull(GetField<Timer>(scanner, "_timer"));
	}

	[Fact]
	public async Task Start_RepeatedCallsRescheduleTheSameTimer()
	{
		using var cache = new MemoryCache(TimeSpan.FromMinutes(1));
		using var scanner = new MemoryCacheScanner(cache);
		var token = ObserveTicks(cache);
		var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		token.Callback = () => first.TrySetResult();
		scanner.Start();
		await first.Task.WaitAsync(_timeout);
		var timer = GetField<Timer>(scanner, "_timer");

		var next = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		token.Callback = () => next.TrySetResult();
		scanner.Start();
		await next.Task.WaitAsync(_timeout);
		Assert.Same(timer, GetField<Timer>(scanner, "_timer"));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task StopOrDispose_WhileTickIsBlocked_ReleasesTimerWithoutWaiting(bool dispose)
	{
		using var resume = new ManualResetEventSlim();
		using var cache = new MemoryCache(TimeSpan.FromMinutes(1));
		using var scanner = new MemoryCacheScanner(cache);
		var token = ObserveTicks(cache);
		var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var finished = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		token.Callback = () =>
		{
			entered.TrySetResult();
			finished.TrySetResult(resume.Wait(_timeout));
		};

		scanner.Start();
		await entered.Task.WaitAsync(_timeout);
		var timer = GetField<Timer>(scanner, "_timer");
		var control = Task.Run(() =>
		{
			if(dispose)
				scanner.Dispose();
			else
				scanner.Stop();
		});

		try
		{
			await control.WaitAsync(_timeout);
			Assert.False(finished.Task.IsCompleted);
			Assert.False(timer.Change(Timeout.Infinite, Timeout.Infinite));
			Assert.Null(GetField<Timer>(scanner, "_timer"));

			if(dispose)
				Assert.Throws<ObjectDisposedException>(scanner.Start);
			else
				scanner.Start();
		}
		finally
		{
			resume.Set();
			await control.WaitAsync(_timeout);
			Assert.True(await finished.Task.WaitAsync(_timeout));
		}
	}

	[Fact]
	public async Task Stop_QueuedTickIsIgnoredEvenAfterRestart()
	{
		using var cache = new MemoryCache(TimeSpan.FromMinutes(1));
		using var scanner = new MemoryCacheScanner(cache);

		var token = ObserveTicks(cache);
		var tick = typeof(MemoryCacheScanner).GetMethod("OnTick", BindingFlags.Instance | BindingFlags.NonPublic).CreateDelegate<Action<object>>(scanner);

		var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		token.Callback = () => started.TrySetResult();
		scanner.Start();
		await started.Task.WaitAsync(_timeout);
		var previous = GetField<Timer>(scanner, "_timer");
		scanner.Stop();
		Assert.False(previous.Change(Timeout.Infinite, Timeout.Infinite));

		var triggered = false;
		token.Callback = () => triggered = true;
		tick(previous);
		Assert.False(triggered);

		var restarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		token.Callback = () => restarted.TrySetResult();
		scanner.Start();
		await restarted.Task.WaitAsync(_timeout);

		token.Callback = () => triggered = true;
		tick(previous);
		Assert.False(triggered);
		var current = GetField<Timer>(scanner, "_timer");
		tick(current);
		Assert.True(triggered);

		scanner.Dispose();
		Assert.False(current.Change(Timeout.Infinite, Timeout.Infinite));
		Assert.Null(GetField<MemoryCache>(scanner, "_cache"));
		triggered = false;
		token.Callback = () => triggered = true;
		tick(previous);
		tick(current);
		Assert.False(triggered);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Dispose_BlockedScan_ReturnsBeforeScanFinishes(bool supervised)
	{
		using var resume = new ManualResetEventSlim();
		using var superviser = supervised ? new Superviser<string>() : null;
		using var cache = supervised ? GetField<MemoryCache>(superviser, "_cache") : new MemoryCache(TimeSpan.FromSeconds(1));
		using var scanner = supervised ? GetField<MemoryCacheScanner>(superviser, "_scanner") : new MemoryCacheScanner(cache);
		scanner.Stop();
		var token = new ScanToken();
		cache.SetValue("probe", "value", token);
		var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		token.Callback = () =>
		{
			entered.TrySetResult();
			resume.Wait(_timeout);
			finished.TrySetResult();
		};
		Task disposal = null;

		try
		{
			scanner.Start();
			await entered.Task.WaitAsync(_timeout);
			disposal = Task.Run(() =>
			{
				if(supervised)
					superviser.Dispose();
				else
					scanner.Dispose();
			});

			//扫描仍被信号阻塞，释放调用必须先返回。
			await disposal.WaitAsync(TimeSpan.FromSeconds(3));
			Assert.False(finished.Task.IsCompleted);
			Assert.Throws<ObjectDisposedException>(scanner.Start);

			if(supervised)
			{
				Assert.True(superviser.IsDisposed);
				Assert.Null(GetField<MemoryCache>(superviser, "_cache"));
			}
			else
				Assert.Equal("value", cache.GetValue<string>("probe"));
		}
		finally
		{
			resume.Set();
			if(disposal != null)
				await disposal.WaitAsync(_timeout);

			await finished.Task.WaitAsync(_timeout);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Dispose_FromScanCallback_DoesNotWaitForItself(bool supervised)
	{
		using var superviser = supervised ? new Superviser<string>() : null;
		using var cache = supervised ? GetField<MemoryCache>(superviser, "_cache") : new MemoryCache(TimeSpan.FromSeconds(1));
		using var scanner = supervised ? GetField<MemoryCacheScanner>(superviser, "_scanner") : new MemoryCacheScanner(cache);
		scanner.Stop();
		var token = new ScanToken();
		cache.SetValue("probe", "value", token);
		var returned = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		token.Callback = () =>
		{
			try
			{
				if(supervised)
					superviser.Dispose();
				else
					scanner.Dispose();

				returned.TrySetResult();
			}
			catch(Exception exception)
			{
				returned.TrySetException(exception);
			}
		};

		scanner.Start();
		await returned.Task.WaitAsync(_timeout);
		Assert.Throws<ObjectDisposedException>(scanner.Start);

		if(supervised)
			Assert.Null(GetField<MemoryCache>(superviser, "_cache"));
		else
			Assert.Equal("value", cache.GetValue<string>("probe"));
	}

	[Fact]
	public async Task StartStopDispose_ConcurrentCalls_LeaveScannerDisposed()
	{
		using var cache = new MemoryCache(TimeSpan.FromSeconds(1));
		using var scanner = new MemoryCacheScanner(cache);
		var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var disposed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var workers = new Task[5];

		for(int index = 0; index < workers.Length - 1; index++)
		{
			workers[index] = Task.Run(async () =>
			{
				await start.Task;
				for(int iteration = 0; iteration < 100; iteration++)
				{
					try
					{
						scanner.Start();
					}
					catch(ObjectDisposedException)
					{
						//释放后不能重新启动。
					}

					scanner.Stop();
				}

				//所有工作线程都在释放完成后再次尝试启动，不能把此阶段的异常吞掉。
				await disposed.Task;
				Assert.Throws<ObjectDisposedException>(scanner.Start);
				scanner.Stop();
			});
		}

		workers[^1] = Task.Run(async () =>
		{
			await start.Task;
			cache.Dispose();
			scanner.Dispose();
			disposed.SetResult();
		});
		start.SetResult();
		await Task.WhenAll(workers).WaitAsync(_timeout);
		Assert.Throws<ObjectDisposedException>(scanner.Start);
		scanner.Stop();
		scanner.Dispose();
	}

	[Fact]
	public void Scan_DisposedCache_IsHarmless()
	{
		using var cache = new MemoryCache();
		var scan = typeof(MemoryCache).GetMethod("Scan", BindingFlags.Instance | BindingFlags.NonPublic).CreateDelegate<Action>(cache);
		cache.Dispose();
		scan();
	}

	//在扫描键上安装被动令牌，同步观测定时器的实际访问，不依赖后台逐出通知。
	private static ScanToken ObserveTicks(MemoryCache cache)
	{
		var key = typeof(MemoryCache).GetField("_ScanKey_", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
		var token = new ScanToken();
		cache.SetValue(key, "probe", token);
		return token;
	}

	private static TValue GetField<TValue>(object instance, string name) =>
		(TValue)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(instance);

	private sealed class ScanToken : IChangeToken
	{
		private Action _callback;
		private bool _expired;
		public Action Callback { set => Volatile.Write(ref _callback, value); }
		public bool ActiveChangeCallbacks => false;
		public bool HasChanged
		{
			get
			{
				Interlocked.Exchange(ref _callback, null)?.Invoke();
				return Volatile.Read(ref _expired);
			}
		}

		public void Expire() => Volatile.Write(ref _expired, true);
		public IDisposable RegisterChangeCallback(Action<object> callback, object state) => throw new NotSupportedException();
	}
}
