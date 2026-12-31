using System;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.Extensions.Primitives;

namespace Zongsoft.Caching.Tests;

public class MemoryCacheTest
{
	[Fact]
	public void Test()
	{
		object value;

		var cache = new MemoryCache();
		Assert.Equal(0, cache.Count);
		Assert.False(cache.Contains("KEY"));
		Assert.False(cache.Remove("KEY", out _));
		Assert.False(cache.TryGetValue("KEY", out _));

		value = cache.GetOrCreate("K1", () => "V1");
		Assert.NotNull(value);
		Assert.True(cache.Contains("K1"));
		Assert.Equal("V1", value);
		Assert.True(cache.Remove("K1", out value));
		Assert.Equal("V1", value);
		Assert.Equal(0, cache.Count);

		const int COUNT = 10000;
		Parallel.For(0, COUNT, index => cache.SetValue($"KEY#{index}", $"Value#{index}@{Environment.CurrentManagedThreadId}"));
		Assert.Equal(COUNT, cache.Count);
	}

	[Fact]
	public void TestDependency()
	{
		var cache = new MemoryCache();
		cache.Evicted += this.Cache_Evicted;

		var cancellation = new CancellationTokenSource();
		var value = cache.GetOrCreate("KEY", key =>
		{
			return ("Value1", new CancellationChangeToken(cancellation.Token));
		});

		Assert.NotNull(value);
		Assert.Equal("Value1", value);
		Assert.Equal(1, cache.Count);

		//通知缓存项过期
		cancellation.Cancel();
		Assert.False(cache.Contains("KEY"));
		Assert.Equal(0, cache.Count);

		//清理缓存
		cache.Compact();

		//等待缓存项过期事件的触发
		Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref _reason) >= 0, 10_000), "等待缓存项过期事件回调超时。");

		//确认缓存过期的原因
		Assert.Equal(CacheEvictedReason.Depended, (CacheEvictedReason)Volatile.Read(ref _reason));

		//创建一个已经过期的缓存项
		value = cache.GetOrCreate("KEY", key =>
		{
			return ("Value2", new CancellationChangeToken(cancellation.Token));
		});

		Assert.NotNull(value);
		Assert.Equal("Value2", value);
		Assert.False(cache.Contains("KEY"));
		Assert.Equal(0, cache.Count);

		//创建一个依赖失效的缓存项
		value = cache.GetOrCreate("KEY", key =>
		{
			return ("Value3", Common.Notification.GetToken());
		});

		Assert.NotNull(value);
		Assert.Equal("Value3", value);
		Assert.False(cache.Contains("KEY"));
		Assert.Equal(0, cache.Count);
	}

	[Fact]
	public void TestOptions()
	{
		Assert.NotNull(MemoryCache.Shared.Options);
		Assert.Throws<InvalidOperationException>(() => MemoryCache.Shared.Options.CountLimit = 100);
		Assert.Throws<InvalidOperationException>(() => MemoryCache.Shared.Options.ScanFrequency = TimeSpan.Zero);

		var cache = new MemoryCache();
		Assert.NotNull(cache.Options);
		cache.Options.CountLimit = 100;
		Assert.Equal(100, cache.Options.CountLimit);
		cache.Options.ScanFrequency = TimeSpan.FromSeconds(10);
		Assert.Equal(TimeSpan.FromSeconds(10), cache.Options.ScanFrequency);
	}

	[Fact]
	public void Dispose_ReleasesSubscribers()
	{
		using var cache = new MemoryCache();
		var target = Subscribe(cache);
		cache.Dispose();
		GC.Collect();
		Assert.False(target.IsAlive);
		GC.KeepAlive(cache);

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		static WeakReference Subscribe(MemoryCache cache)
		{
			var subscriber = new object();
			cache.Limited += (_, _) => GC.KeepAlive(subscriber);
			cache.Evicted += (_, _) => GC.KeepAlive(subscriber);
			return new WeakReference(subscriber);
		}
	}

	[Fact]
	public void Dispose_RejectsNewSubscriptions()
	{
		using var cache = new MemoryCache();
		EventHandler<CacheLimitedEventArgs> limited = (_, _) => { };
		EventHandler<CacheEvictedEventArgs> evicted = (_, _) => { };
		Parallel.Invoke(() => Subscribe(() => cache.Limited += limited), () => Subscribe(() => cache.Evicted += evicted), cache.Dispose, cache.Dispose);

		Assert.Throws<ObjectDisposedException>(() => cache.Limited += limited);
		Assert.Throws<ObjectDisposedException>(() => cache.Evicted += evicted);
		cache.Limited -= limited;
		cache.Evicted -= evicted;
		Assert.Equal(0, cache.Count);
		Assert.Empty(cache.Keys);
		Assert.Throws<ObjectDisposedException>(() => cache.Remove("key", out _));
		Assert.Throws<ObjectDisposedException>(() => cache.GetOrCreate("key", () => 1));
		Assert.Throws<ObjectDisposedException>(() => cache.SetValue("key", 1));

		static void Subscribe(Action subscribe)
		{
			try
			{
				subscribe();
			}
			catch(ObjectDisposedException)
			{
				// 释放先取得锁时，订阅应当失败。
			}
		}
	}

	[Fact]
	public async Task Dispose_BeforeEvictionNotification_SkipsHandlers()
	{
		using var cache = new DisposingCache();
		var calls = 0;
		cache.Evicted += (_, _) => Interlocked.Increment(ref calls);
		cache.SetValue("key", "value", state: new object());
		cache.Remove("key");
		await cache.Finished.Task.WaitAsync(TimeSpan.FromSeconds(10));
		Assert.Equal(0, calls);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Dispose_DuringFactory_SkipsLimitCheck(bool asynchronous)
	{
		using var cache = new MemoryCache(new MemoryCacheOptions(1));
		cache.SetValue("first", 1);
		cache.Limited += (_, _) => Assert.Fail("已释放的缓存不应发送超限通知。");

		if(asynchronous)
		{
			var result = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
			var pending = cache.GetOrCreateAsync("second", () => result.Task);
			cache.Dispose();
			result.SetResult(2);
			Assert.Equal(2, await pending);
		}
		else
			Assert.Equal(2, cache.GetOrCreate("second", () =>
			{
				cache.Dispose();
				return 2;
			}));
	}

	[Fact]
	public void Limited_CanClearBeforeCommit()
	{
		using var cache = new MemoryCache(new MemoryCacheOptions(1));
		var token = new ChangeToken();
		cache.SetValue("first", 1, token);
		cache.Limited += (_, args) =>
		{
			Assert.Equal(2, args.Count);
			Assert.False(cache.Contains("second"));
			cache.Clear();
		};

		cache.SetValue("second", 2);
		Assert.Equal(1, token.Disposals);
		Assert.Equal(1, cache.Count);
		Assert.Equal(2, cache.GetValue("second"));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Dispose_DoesNotWaitForEventHandlers(bool eviction)
	{
		using var cache = new MemoryCache(new MemoryCacheOptions(1));
		using var resume = new ManualResetEventSlim();
		var timeout = TimeSpan.FromSeconds(10);
		var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		cache.SetValue("first", 1, state: new object());

		if(eviction)
		{
			cache.Evicted += (_, _) => Block();
			cache.Evicted += (_, _) => finished.TrySetResult();
		}
		else
		{
			cache.Limited += (_, _) => Block();
			cache.Limited += (_, _) => finished.TrySetResult();
		}

		var operation = Task.Run(() =>
		{
			if(eviction)
				cache.Remove("first");
			else
				cache.SetValue("second", 2);
		});

		try
		{
			await entered.Task.WaitAsync(timeout);
			await Task.Run(cache.Dispose).WaitAsync(timeout);
			Assert.False(finished.Task.IsCompleted);
		}
		finally
		{
			resume.Set();
			await operation.WaitAsync(timeout);
		}

		await finished.Task.WaitAsync(timeout);

		void Block()
		{
			entered.TrySetResult();
			if(!resume.Wait(timeout))
				finished.TrySetException(new TimeoutException());

			cache.Dispose();
		}
	}

	[Fact]
	public void EarlyEviction_ReleasesLateRegistration()
	{
		using var cache = new MemoryCache();
		var previous = new ChangeToken();
		var current = new ChangeToken();
		previous.Registering = state =>
		{
			//仅模拟逐出回调先于注册返回，不实际删除底层条目。
			var entry = Assert.IsAssignableFrom<Microsoft.Extensions.Caching.Memory.ICacheEntry>(state);
			var registration = Assert.Single(entry.PostEvictionCallbacks);
			registration.EvictionCallback(entry.Key, entry.Value, Microsoft.Extensions.Caching.Memory.EvictionReason.Capacity, registration.State);
		};

		cache.SetValue("key", 1, previous);
		Assert.Equal(1, previous.Registrations);
		Assert.Equal(1, previous.Disposals);

		cache.SetValue("key", 2, current);
		Assert.Equal(2, cache.GetValue<int>("key"));
		Assert.Equal(1, previous.Disposals);
		Assert.Equal(1, current.Registrations);
		Assert.Equal(0, current.Disposals);

		cache.Dispose();
		Assert.Equal(1, previous.Disposals);
		Assert.Equal(1, current.Disposals);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Eviction_ReleasesOnlyItsOwnRegistration(bool replace)
	{
		using var cache = new MemoryCache();
		var evicted = new TaskCompletionSource<CacheEvictedEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
		cache.Evicted += (_, args) => evicted.TrySetResult(args);
		var previous = new ChangeToken();
		var current = new ChangeToken();
		cache.SetValue("key", 1, previous, "state");

		if(replace)
			cache.SetValue("key", 2, current);
		else
			cache.Remove("key");

		var args = await evicted.Task.WaitAsync(TimeSpan.FromSeconds(10));
		Assert.Equal(replace ? CacheEvictedReason.Replaced : CacheEvictedReason.Removed, args.Reason);
		Assert.Equal(1, args.Value);
		Assert.Equal("state", args.State);
		Assert.Equal(1, previous.Disposals);
		Assert.Equal(0, current.Disposals);

		cache.Dispose();
		Assert.Equal(1, previous.Disposals);
		Assert.Equal(replace ? 1 : 0, current.Disposals);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Cleanup_ContinuesAfterUnregistrationFailure(bool dispose)
	{
		using var cache = new MemoryCache();
		var first = new ChangeToken(failOnDispose: true);
		var second = new ChangeToken(failOnDispose: true);
		var third = new ChangeToken();
		cache.GetOrCreate("first", _ => (1, first));
		await cache.GetOrCreateAsync("second", _ => (Task.FromResult(2), second));
		cache.SetValue("third", 3, third);

		if(dispose)
			cache.Dispose();
		else
			cache.Clear();

		Assert.Equal(0, cache.Count);
		Assert.Equal(1, first.Disposals);
		Assert.Equal(1, second.Disposals);
		Assert.Equal(1, third.Disposals);
		cache.Dispose();
	}

	[Fact]
	public async Task ConcurrentReplacement_ReleasesRegistrations()
	{
		using var cache = new MemoryCache();
		const int COUNT = 1000;
		var tokens = new ChangeToken[COUNT];
		var remaining = COUNT;
		var evicted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		cache.Evicted += (_, _) =>
		{
			if(Interlocked.Decrement(ref remaining) == 0)
				evicted.TrySetResult();
		};

		Parallel.For(0, COUNT, index =>
		{
			tokens[index] = new ChangeToken();
			cache.SetValue("key", index, tokens[index]);

			switch(index % 5)
			{
				case 0:
					cache.Remove("key");
					break;
				case 1:
					cache.Compact(1);
					break;
				case 2:
					cache.Clear();
					break;
			}
		});

		cache.Clear();
		await evicted.Task.WaitAsync(TimeSpan.FromSeconds(10));
		Assert.Contains(tokens, token => token.Registrations > 0);
		Assert.All(tokens, token => Assert.Equal(token.Registrations, token.Disposals));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Remove_RechecksValueIdentity(bool same)
	{
		using var cache = new MemoryCache();
		using var resume = new ManualResetEventSlim();
		var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var timeout = TimeSpan.FromSeconds(10);
		var token = new ChangeToken();
		var original = new string('x', 1);
		var replacement = same ? original : new string('x', 1);
		cache.SetValue("key", original, token);
		token.Reading = () =>
		{
			reading.TrySetResult();
			Assert.True(resume.Wait(timeout));
		};

		var removing = Task.Run(() => (cache.Remove("key", out var value), value));

		try
		{
			await reading.Task.WaitAsync(timeout);
			cache.SetValue("key", replacement);
		}
		finally
		{
			resume.Set();
		}

		var (removed, previous) = await removing.WaitAsync(timeout);
		Assert.Equal(same, removed);
		Assert.Same(same ? original : null, previous);
		Assert.Same(same ? null : replacement, cache.GetValue("key"));
		Assert.Equal(1, token.Disposals);
	}

	private int _reason = -1;
	private void Cache_Evicted(object sender, CacheEvictedEventArgs args) => Interlocked.Exchange(ref _reason, (int)args.Reason);

	private sealed class DisposingCache : MemoryCache
	{
		public TaskCompletionSource Finished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		protected override void OnEvicted(CacheEvictedEventArgs args)
		{
			this.Dispose();
			base.OnEvicted(args);
			this.Finished.TrySetResult();
		}
	}

	private sealed class ChangeToken(bool failOnDispose = false) : IChangeToken, IDisposable
	{
		public int Registrations;
		public int Disposals;

		public bool ActiveChangeCallbacks => true;
		public Action Reading { get; set; }
		public Action<object> Registering { get; set; }
		public bool HasChanged
		{
			get
			{
				this.Reading?.Invoke();
				return false;
			}
		}

		public IDisposable RegisterChangeCallback(Action<object> callback, object state)
		{
			Interlocked.Increment(ref this.Registrations);
			this.Registering?.Invoke(state);
			return this;
		}

		public void Dispose()
		{
			Interlocked.Increment(ref this.Disposals);

			if(failOnDispose)
				throw new InvalidOperationException();
		}
	}
}
