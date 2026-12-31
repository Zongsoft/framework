using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Collections.Concurrent;

namespace Zongsoft.Components.Tests;

public class SuperviserTest : IDisposable
{
	#region 基本操作
	private static readonly TimeSpan _timeout;
	private readonly Superviser<string> _superviser;

	static SuperviserTest() => _timeout = TimeSpan.FromSeconds(10);
	public SuperviserTest() => _superviser = new();

	public void Dispose() => _superviser.Dispose();

	private void Initialize(int count = 2)
	{
		for(int i = 0; i < count; i++)
		{
			var name = $"S{i + 1}";
			_superviser.Supervise(name, new MySupervisable(name));
			_superviser.Supervise(name, new MySupervisable(name));
		}
	}

	[Fact]
	public void TestContains()
	{
		this.Initialize(2);

		Assert.Equal(2, _superviser.Count);
		Assert.True(_superviser.Contains("S1"));
		Assert.True(_superviser.Contains("S2"));
		Assert.False(_superviser.Contains("Not Existed!"));

		Assert.NotNull(_superviser["S1"]);
		Assert.NotNull(_superviser["S2"]);
		Assert.Null(_superviser["Not Existed!"]);
	}

	[Fact]
	public void TestUnsupervise()
	{
		this.Initialize(2);

		Assert.True(_superviser.Unsupervise("S1", out var observable));
		Assert.NotNull(observable);
		Assert.IsType<MySupervisable>(observable);
		Assert.Equal("S1", ((MySupervisable)observable).Name);
		Assert.True(((MySupervisable)observable).IsUnsupervised(TimeSpan.FromSeconds(10)));
		Assert.False(_superviser.Contains("S1"));

		Assert.True(_superviser.Unsupervise("S2", out observable));
		Assert.NotNull(observable);
		Assert.IsType<MySupervisable>(observable);
		Assert.Equal("S2", ((MySupervisable)observable).Name);
		Assert.True(((MySupervisable)observable).IsUnsupervised(TimeSpan.FromSeconds(10)));
		Assert.False(_superviser.Contains("S2"));

		Assert.Equal(0, _superviser.Count);
	}

	[Fact]
	public void TestEventRaises()
	{
		const int COUNT = 100;
		var supervised = 0;
		var unsupervised = 0;

		_superviser.Supervised += (_, _) => Interlocked.Increment(ref supervised);

		Parallel.For(0, COUNT, index =>
		{
			_superviser.Supervise($"S{index + 1}", new MySupervisable($"S{index + 1}"));
		});

		Assert.Equal(COUNT, supervised);

		_superviser.Unsupervised += (_, _) => Interlocked.Increment(ref unsupervised);

		Parallel.For(0, COUNT, index =>
		{
			_superviser.Unsupervise($"S{index + 1}");
		});

		Assert.Equal(COUNT, unsupervised);
	}

	[Fact]
	public void TestConcurrentSuperviseSameKey()
	{
		const int COUNT = 100;
		var observables = new MySupervisable[COUNT];
		var handles = new ISupervision<string>[COUNT];
		var supervised = 0;

		_superviser.Supervised += (_, _) => Interlocked.Increment(ref supervised);

		Parallel.For(0, COUNT, index =>
		{
			var observable = new MySupervisable("S");
			observables[index] = observable;
			handles[index] = _superviser.Supervise("S", observable);
		});

		var current = _superviser["S"];

		Assert.Equal(1, _superviser.Count);
		Assert.Equal(1, supervised);
		Assert.NotNull(current);
		Assert.Contains(observables, item => ReferenceEquals(current, item));
		Assert.Same(current, handles[0].Observable);
		Assert.All(handles, handle => Assert.Same(handles[0], handle));

		Assert.True(_superviser.Unsupervise("S", out var removed));
		Assert.Null(handles[0].Observable);
		Assert.Same(current, removed);
		Assert.True(((MySupervisable)removed).IsUnsupervised(TimeSpan.FromSeconds(10)));
		Assert.False(_superviser.Contains("S"));
	}

	[Fact]
	public void TestConcurrentUnsuperviseSameKey()
	{
		const int COUNT = 100;
		var observable = new MySupervisable("S");
		var removed = new ConcurrentBag<IObservable<string>>();
		var successes = 0;

		_superviser.Supervise("S", observable);

		Parallel.For(0, COUNT, _ =>
		{
			if(_superviser.Unsupervise("S", out var result))
			{
				Interlocked.Increment(ref successes);
				removed.Add(result);
			}
		});

		Assert.Equal(1, successes);
		Assert.Single(removed);
		Assert.Same(observable, removed.Single());
		Assert.True(observable.IsUnsupervised(TimeSpan.FromSeconds(10)));
		Assert.False(_superviser.Contains("S"));
		Assert.Equal(0, _superviser.Count);
	}
	#endregion

	#region 监视注册
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task PendingRegistration_ProtectsRetry(bool fail)
	{
		using var beforeFirstSubscribeReturns = new BlockingPoint();
		var first = new TrackingObservable(() =>
		{
			beforeFirstSubscribeReturns.Wait();
			if(fail)
				throw new InvalidOperationException();
		});
		var other = new TrackingObservable();
		var retry = new TrackingObservable();
		var registration = Task.Run(() => _superviser.Supervise("key", first));
		IDisposable shared;

		try
		{
			await beforeFirstSubscribeReturns.Reached;
			shared = await Task.Run(() => _superviser.Supervise("key", other)).WaitAsync(_timeout);
			Assert.NotNull(shared);
			Assert.Same(first, _superviser["key"]);
			Assert.Equal(0, other.Subscriptions);

			if(!fail)
			{
				shared.Dispose();
				Assert.False(_superviser.Contains("key"));
				_superviser.Supervise("key", retry);
			}
		}
		finally
		{
			beforeFirstSubscribeReturns.Resume();
		}

		if(fail)
		{
			await Assert.ThrowsAsync<InvalidOperationException>(() => registration.WaitAsync(_timeout));
			Assert.False(_superviser.Contains("key"));
			_superviser.Supervise("key", retry);
		}
		else
			Assert.Same(shared, await registration.WaitAsync(_timeout));

		shared.Dispose();
		Assert.Same(retry, _superviser["key"]);
		Assert.Equal(1, _superviser.Count);
		_superviser.Dispose();
		Assert.Equal(fail ? 0 : 1, first.Disposals);
		Assert.Equal(1, retry.Disposals);
	}

	[Fact]
	public async Task Dispose_WhileReadingOptions_RejectsLateRegistration()
	{
		using var readingOptions = new BlockingPoint();
		var observable = new TrackingObservable(read: readingOptions.Wait);
		var registration = Task.Run(() => _superviser.Supervise("key", observable));

		try
		{
			await readingOptions.Reached;
			await Task.WhenAll(Task.Run(_superviser.Dispose), Task.Run(_superviser.Dispose)).WaitAsync(_timeout);
			Assert.True(_superviser.IsDisposed);
		}
		finally
		{
			readingOptions.Resume();
		}

		await Assert.ThrowsAsync<ObjectDisposedException>(() => registration.WaitAsync(_timeout));
		Assert.Throws<ObjectDisposedException>(() => _superviser.Supervise(observable));
		Assert.Throws<ObjectDisposedException>(() => _superviser.Supervised += (_, _) => { });
		Assert.False(_superviser.Unsupervise("key"));
		Assert.Null(_superviser["key"]);
		Assert.False(_superviser.Contains("key"));
		Assert.Equal(0, observable.Subscriptions);
		Assert.True(_superviser.IsDisposed);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RegistrationFailure_AllowsRetry(bool options)
	{
		IObservable<string> broken = options ?
			new TrackingObservable(read: () => throw new InvalidOperationException()) :
			new TrackingObservable(() => throw new InvalidOperationException());

		Assert.Throws<InvalidOperationException>(() => _superviser.Supervise("key", broken));
		Assert.False(_superviser.Contains("key"));
		Assert.Equal(0, _superviser.Count);

		var next = new TrackingObservable();
		var token = _superviser.Supervise("key", next);
		Assert.Same(next, _superviser["key"]);
		Assert.Equal(1, next.Subscriptions);
		Assert.Same(token, _superviser.Supervise("key", broken));
		await Task.WhenAll(Task.Run(token.Dispose), Task.Run(token.Dispose), Task.Run(_superviser.Dispose)).WaitAsync(_timeout);
		Assert.True(_superviser.IsDisposed);
		Assert.Equal(1, next.Disposals);
	}

	[Fact]
	public void SupervisedFailure_KeepsRegistration()
	{
		var source = new TrackingObservable();
		_superviser.Supervised += (_, _) => throw new InvalidOperationException();
		var handle = _superviser.Supervise("key", source);

		Assert.Same(source, handle.Observable);
		Assert.Same(handle, _superviser.Supervise("key", source));
		Assert.Equal(0, source.Disposals);
		handle.Dispose();
		Assert.Equal(1, source.Disposals);
	}

	[Fact]
	public void Subscribe_ReportsActivityOnlyAfterRegistration()
	{
		TrackingObservable source = null;
		source = new TrackingObservable(() =>
		{
			source.Observer.OnNext("early");
			source.Observer.OnError(new TimeoutException());
		});
		source.Options = new(0);

		var handle = _superviser.Supervise(source);
		Assert.Same(source, handle.Observable);
		source.Observer.OnError(new TimeoutException());
		Assert.Null(handle.Observable);
		Assert.Equal(1, source.Disposals);
	}

	[Fact]
	public void Subscribe_CompletesSynchronously_DisposesReturnedToken()
	{
		TrackingObservable source = null;
		source = new TrackingObservable(() => source.Observer.OnCompleted());
		var notifications = 0;
		_superviser.Supervised += (_, _) => Interlocked.Increment(ref notifications);
		var token = _superviser.Supervise("key", source);

		Assert.False(_superviser.Contains("key"));
		Assert.Equal(0, notifications);
		token.Dispose();
		_superviser.Dispose();
		Assert.Equal(1, source.Disposals);
	}

	[Fact]
	public async Task LateErrorAndCompletion_CannotRemoveReplacement()
	{
		using var handlingError = new BlockingPoint();
		using var superviser = new ErrorSuperviser(_ => handlingError.Wait());
		var old = new TrackingObservable { Options = new(0) };
		var token = superviser.Supervise("key", old);
		var error = Task.Run(() => old.Observer.OnError(new InvalidOperationException()));
		var next = new TrackingObservable();

		try
		{
			await handlingError.Reached;
			Assert.True(superviser.Unsupervise("key"));
			superviser.Supervise("key", next);
		}
		finally
		{
			handlingError.Resume();
		}

		await error.WaitAsync(_timeout);
		old.Observer.OnNext("late");
		old.Observer.OnCompleted();
		token.Dispose();
		Assert.Equal(1, superviser.Count);
		Assert.Same(next, superviser["key"]);
		superviser.Dispose();
		Assert.Equal(1, old.Disposals);
		Assert.Equal(1, next.Disposals);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task CancelDuringPublication(bool dispose)
	{
		using var publishing = new BlockingPoint();
		var source = new TrackingObservable();
		var events = new List<string>();
		_superviser.Supervised += (_, _) =>
		{
			publishing.Wait();
			events.Add("start");
		};
		_superviser.Unsupervised += (_, _) => events.Add("end");
		var registration = Task.Run(() => _superviser.Supervise("S", source));

		try
		{
			await publishing.Reached;
			if(dispose)
				_superviser.Dispose();
			else
				Assert.True(_superviser.Unsupervise("S"));

			Assert.Equal(0, _superviser.Count);
			Assert.Equal(0, source.Disposals);
			Assert.Empty(events);
		}
		finally
		{
			publishing.Resume();
		}

		Assert.Null((await registration.WaitAsync(_timeout)).Observable);
		Assert.Equal(["start", "end"], events);
		Assert.Equal(1, source.Disposals);
	}

	[Fact]
	public void Clear_PreservesNewRegistration()
	{
		var replacement = new TrackingObservable();
		var old = new TrackingObservable(dispose: () => _superviser.Supervise("S", replacement));
		var handle = _superviser.Supervise("S", old);
		_superviser.Clear();
		handle.Dispose();
		old.Observer.OnCompleted();
		Assert.Same(replacement, _superviser["S"]);
		Assert.Equal(1, old.Disposals);
	}
	#endregion

	#region 活动报告
	[Fact]
	public void Options()
	{
		Assert.Equal(TimeSpan.FromSeconds(60), new SupervisableOptions().Lifecycle);
		Assert.Equal(TimeSpan.Zero, new SupervisableOptions(TimeSpan.Zero).Lifecycle);
		Assert.Throws<ArgumentOutOfRangeException>(() => new SupervisableOptions(TimeSpan.FromTicks(-1)));
		Assert.Throws<ArgumentOutOfRangeException>(() => _superviser.Options.Lifecycle = TimeSpan.FromTicks(-1));
	}

	[Theory]
	[InlineData(-1)]
	[InlineData(0)]
	[InlineData(2)]
	public void ConsecutiveErrors(int limit)
	{
		var source = new MySupervisable("S") { Options = new(limit) };
		var reasons = new List<SupervisableReason>();
		_superviser.Unsupervised += (_, args) => reasons.Add(args.Reason);
		_superviser.Supervise(source);
		var observer = source.Current;

		for(int i = 0; i < limit; i++)
			observer.OnError(new TimeoutException());

		observer.OnNext("ok");

		for(int i = 0; i < (limit < 0 ? 10 : limit); i++)
			observer.OnError(new TimeoutException());

		Assert.Same(source, _superviser[source]);
		observer.OnError(new TimeoutException());
		observer.OnCompleted();
		Assert.Equal(limit < 0 ? SupervisableReason.Completed : SupervisableReason.Failed, Assert.Single(reasons));
		Assert.Null(source.Current);
	}

	[Theory]
	[InlineData("next")]
	[InlineData("error")]
	[InlineData("retry")]
	public void LateReports_CannotRenewExpiredRegistration(string operation)
	{
		using var superviser = new Superviser<string>(TimeSpan.FromMinutes(1));
		var source = new TrackingObservable { Options = new(TimeSpan.FromTicks(1)) };
		var reasons = new List<SupervisableReason>();
		superviser.Unsupervised += (_, args) => reasons.Add(args.Reason);
		var handle = superviser.Supervise("S", source);
		var elapsed = System.Diagnostics.Stopwatch.StartNew();
		Assert.True(SpinWait.SpinUntil(() => elapsed.Elapsed > TimeSpan.Zero, _timeout));

		if(operation == "next")
			source.Observer.OnNext("late");
		else if(operation == "error")
			source.Observer.OnError(new TimeoutException());

		var replacement = new TrackingObservable();
		Assert.Same(replacement, superviser.Supervise("S", replacement).Observable);
		Assert.Null(handle.Observable);
		Assert.Equal(SupervisableReason.Inactived, Assert.Single(reasons));
		Assert.Equal(1, source.Disposals);
	}

	[Fact]
	public async Task Activity_RenewsDeadline()
	{
		using var superviser = new Superviser<string>(TimeSpan.FromMinutes(1), new(TimeSpan.FromSeconds(2)));
		var normal = new MySupervisable("data");
		var fault = new MySupervisable("error");
		var idle = new MySupervisable("idle");
		var handle = superviser.Supervise("idle", idle);
		superviser.Supervise(normal);
		superviser.Supervise(fault);

		var elapsed = System.Diagnostics.Stopwatch.StartNew();

		while(elapsed.Elapsed < TimeSpan.FromMilliseconds(2200))
		{
			if(elapsed.Elapsed < TimeSpan.FromSeconds(1))
				Assert.Same(handle, superviser.Supervise("idle", normal));

			normal.Current.OnNext("ok");
			fault.Current.OnError(new TimeoutException());
			await Task.Delay(100);
		}

		normal.Current.OnNext("ok");
		fault.Current.OnNext("ok");
		idle.Current.OnNext("late");
		Assert.Null(handle.Observable);
		Assert.Equal(2, superviser.Count);
		Assert.Same(normal, superviser[normal]);
		Assert.Same(fault, superviser[fault]);
	}

	[Fact]
	public void ConcurrentErrors()
	{
		const int COUNT = 256;
		var counts = new ConcurrentBag<uint>();
		using var superviser = new ErrorSuperviser(counts.Add);
		var source = new MySupervisable("S");
		using var handle = superviser.Supervise(source);
		var entry = source.Current;

		Parallel.For(0, COUNT, _ => entry.OnError(new TimeoutException()));
		Assert.Equal(Enumerable.Range(1, COUNT).Select(n => (uint)n), counts.Order());

		counts.Clear();
		entry.OnNext("heartbeat");
		entry.OnError(new TimeoutException());
		Assert.Equal(1u, Assert.Single(counts));
	}

	[Fact]
	public async Task LateFailure()
	{
		using var deciding = new BlockingPoint();
		using var superviser = new ErrorSuperviser(count =>
		{
			if(count == 2)
				deciding.Wait();
		});
		var source = new MySupervisable("S") { Options = new(1) };
		var reasons = new List<SupervisableReason>();
		superviser.Unsupervised += (_, args) => reasons.Add(args.Reason);
		using var handle = superviser.Supervise(source);
		var entry = source.Current;
		entry.OnError(new TimeoutException());
		var second = Task.Run(() => entry.OnError(new TimeoutException()));

		try
		{
			await deciding.Reached;
			entry.OnNext("heartbeat");
			Assert.Same(source, handle.Observable);
		}
		finally
		{
			deciding.Resume();
			await second.WaitAsync(_timeout);
		}

		Assert.Null(handle.Observable);
		Assert.Equal(SupervisableReason.Failed, Assert.Single(reasons));
	}

	[Fact]
	public async Task ConcurrentReports_UseCurrentErrorCount()
	{
		using var busy = new BlockingPoint();
		var counts = new ConcurrentQueue<uint>();
		using var superviser = new ErrorSuperviser(count =>
		{
			counts.Enqueue(count);
			if(counts.Count == 1)
				busy.Wait();
		});

		var source = new MySupervisable("S");
		using var handle = superviser.Supervise(source);
		var entry = source.Current;
		var first = Task.Run(() => entry.OnError(new TimeoutException()));

		try
		{
			await busy.Reached;
			entry.OnError(new TimeoutException());
			entry.OnNext("heartbeat");
			entry.OnError(new TimeoutException());
			Assert.Equal<uint>([1, 2, 1], counts);
			entry.OnCompleted();
			Assert.Null(handle.Observable);
			Assert.Null(source.Current);
		}
		finally
		{
			busy.Resume();
			await first.WaitAsync(_timeout);
		}
	}

	[Fact]
	public async Task Scan_ExpiresInactiveSourcesAndContinuesAfterFailure()
	{
		var context = new AsyncLocal<string> { Value = "request" };
		using var superviser = new Superviser<string>(new SupervisableOptions(TimeSpan.FromMilliseconds(100)));
		var first = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
		var second = new TaskCompletionSource<SupervisableReason>(TaskCreationOptions.RunContinuationsAsynchronously);
		var source = new MySupervisable("S");
		var permanent = new MySupervisable("P") { Options = new(TimeSpan.Zero) };
		superviser.Unsupervised += (_, args) =>
		{
			if(ReferenceEquals(args.Observable, source))
			{
				first.TrySetResult(context.Value);
				throw new InvalidOperationException();
			}
			else if(!ReferenceEquals(args.Observable, permanent))
				second.TrySetResult(args.Reason);
		};

		superviser.Supervise("P", permanent);
		superviser.Supervise("S", source);

		var elapsed = System.Diagnostics.Stopwatch.StartNew();

		while(!first.Task.IsCompleted && elapsed.Elapsed < _timeout)
		{
			var snapshot = superviser.ToArray();
			_ = superviser["S"];
			_ = superviser.Contains("S");
			Assert.Contains(permanent, snapshot);
			await Task.Delay(30);
		}

		Assert.Null(await first.Task.WaitAsync(_timeout));
		Assert.Equal("request", context.Value);
		superviser.Supervise("T", new MySupervisable("T"));
		Assert.Equal(SupervisableReason.Inactived, await second.Task.WaitAsync(_timeout));
		Assert.Same(permanent, Assert.Single(superviser));
	}
	#endregion

	#region 订阅通知
	[Fact]
	public void SingleObserver()
	{
		var source = new MySupervisable("S");
		IObservable<string> observable = source;
		var observer = new TestObserver();
		var token = observable.Subscribe(observer);
		var first = source.Current;
		Assert.Same(token, observable.Subscribe(observer));
		Assert.Throws<InvalidOperationException>(() => observable.Subscribe(new TestObserver()));
		token.Dispose();
		Assert.Null(source.Current);
		Assert.Equal(0, observer.CompletionCount);

		using var next = observable.Subscribe(observer);
		first.OnCompleted();
		token.Dispose();
		Assert.NotSame(first, source.Current);
		Assert.Equal(0, observer.CompletionCount);
		source.Current.OnCompleted();
		Assert.Null(source.Current);
		Assert.Equal(1, observer.CompletionCount);
	}

	[Fact]
	public async Task Initialization_RejectsOverlapAndRollsBack()
	{
		using var initializing = new BlockingPoint();
		var source = new MySupervisable("S");
		IObservable<string> observable = source;
		var observer = new TestObserver();
		source.Subscribed = entry =>
		{
			Assert.Same(source.Current, entry);
			Assert.Throws<InvalidOperationException>(() => observable.Subscribe(observer));
			entry.OnCompleted();
			initializing.Wait();
			throw new FormatException();
		};
		var pending = Task.Run(() => observable.Subscribe(observer));

		try
		{
			await initializing.Reached;
			Assert.Throws<InvalidOperationException>(() => observable.Subscribe(observer));
		}
		finally
		{
			initializing.Resume();
		}

		await Assert.ThrowsAsync<FormatException>(() => pending.WaitAsync(_timeout));
		Assert.Null(source.Current);
		Assert.Equal(0, observer.CompletionCount);
		source.Subscribed = null;
		using var retry = observable.Subscribe(observer);
		Assert.NotNull(source.Current);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Subscribe_IgnoresEarlyReports(bool completed)
	{
		var source = new MySupervisable("S");
		var reports = 0;
		var observer = new TestObserver { Next = _ => reports++, Error = _ => reports++ };
		source.Subscribed = entry =>
		{
			entry.OnNext("early");
			entry.OnError(new TimeoutException());
			if(completed)
				entry.OnCompleted();
		};

		using var token = ((IObservable<string>)source).Subscribe(observer);
		Assert.Equal(0, reports);
		Assert.Equal(completed ? 1 : 0, observer.CompletionCount);
		Assert.Equal(completed, source.Current == null);
		source.Current?.OnNext("active");
		Assert.Equal(completed ? 0 : 1, reports);
	}

	[Fact]
	public void ReentrantCompletion_IsImmediate()
	{
		var source = new MySupervisable("S");
		var observer = new TestObserver();
		var failure = new InvalidOperationException();
		observer.Next = _ =>
		{
			source.Current.OnCompleted();
			Assert.Equal(1, observer.CompletionCount);
			Assert.Null(source.Current);
			throw failure;
		};

		using var token = ((IObservable<string>)source).Subscribe(observer);
		Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => source.Current.OnNext("one")));
		Assert.Equal(1, observer.CompletionCount);
	}

	[Fact]
	public void ConcurrentCompletionAndCancellation()
	{
		var source = new MySupervisable("S");
		var notifications = 0;
		_superviser.Unsupervised += (_, _) => Interlocked.Increment(ref notifications);

		for(int i = 1; i <= 50; i++)
		{
			var handle = _superviser.Supervise("S", source);
			var entry = source.Current;
			Parallel.Invoke(entry.OnCompleted, handle.Dispose, () => _superviser.Unsupervise("S"));
			Assert.Null(handle.Observable);
			Assert.Null(source.Current);
			Assert.Equal(i, notifications);
		}
	}

	[Fact]
	public void Completion_AllowsNewRegistration()
	{
		var source = new MySupervisable("S");
		var events = new List<SupervisableReason>();
		_superviser.Unsupervised += (_, args) => events.Add(args.Reason);
		var handle = _superviser.Supervise("S", source);
		var first = source.Current;
		first.OnCompleted();
		Assert.Null(handle.Observable);
		var next = _superviser.Supervise("S", source);
		first.OnCompleted();
		handle.Dispose();
		Assert.Same(source, next.Observable);
		next.Dispose();
		Assert.Equal([SupervisableReason.Completed, SupervisableReason.Manual], events);
	}
	#endregion

	#region 资源释放
	[Theory]
	[InlineData("manual")]
	[InlineData("deferred")]
	[InlineData("clear")]
	[InlineData("dispose")]
	public void Cleanup_ContinuesAfterFailure(string mode)
	{
		var failure = new InvalidOperationException();
		var order = new List<string>();
		var source = new TrackingObservable(dispose: () =>
		{
			order.Add("token");
			throw failure;
		})
		{
			Unsupervised = () =>
			{
				order.Add("source");
				throw new FormatException();
			},
		};
		var other = new TrackingObservable();
		_superviser.Unsupervised += (_, args) =>
		{
			if(ReferenceEquals(args.Observable, source))
			{
				order.Add("event");
				throw new ApplicationException();
			}
		};

		if(mode == "deferred")
			_superviser.Supervised += (_, _) => _superviser.Unsupervise("S");

		var handle = _superviser.Supervise("S", source);

		if(mode == "manual")
			Assert.Same(failure, Assert.Throws<InvalidOperationException>(handle.Dispose));
		else if(mode is "clear" or "dispose")
		{
			_superviser.Supervise("other", other);
			if(mode == "clear")
				_superviser.Clear();
			else
				_superviser.Dispose();

			Assert.Equal(1, other.Disposals);
		}

		Assert.Equal(["token", "source", "event"], order);
		Assert.Null(handle.Observable);
		Assert.Equal(1, source.Disposals);
		Assert.Equal(0, _superviser.Count);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Dispose_DoesNotWaitForScanCallback(bool inside)
	{
		using var callback = new BlockingPoint();
		var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var source = new TrackingObservable { Options = new(TimeSpan.FromMilliseconds(20)) };
		_superviser.Unsupervised += (_, args) =>
		{
			if(args.Reason != SupervisableReason.Inactived)
				return;

			if(inside)
				_superviser.Dispose();

			callback.Wait();
			finished.TrySetResult();
		};

		var handle = _superviser.Supervise(source);

		try
		{
			await callback.Reached;
			if(!inside)
				await Task.Run(_superviser.Dispose).WaitAsync(_timeout);

			Assert.True(_superviser.IsDisposed);
			Assert.Null(handle.Observable);
			Assert.Equal(1, source.Disposals);
			Assert.False(finished.Task.IsCompleted);
		}
		finally
		{
			callback.Resume();
		}

		await finished.Task.WaitAsync(_timeout);
	}

	[Fact]
	public async Task CancelDuringSubscription_ReleasesLateToken()
	{
		using var subscribing = new BlockingPoint();
		var source = new TrackingObservable(subscribing.Wait);
		var events = 0;
		_superviser.Supervised += (_, _) => events++;
		_superviser.Unsupervised += (_, _) => events++;
		var task = Task.Run(() => _superviser.Supervise(source));

		try
		{
			await subscribing.Reached;
			_superviser.Dispose();
			Assert.Equal(0, _superviser.Count);
		}
		finally
		{
			subscribing.Resume();
		}

		Assert.Null((await task.WaitAsync(_timeout)).Observable);
		Assert.Equal(0, events);
		Assert.Equal(1, source.Disposals);
	}
	#endregion

	#region 辅助类型
	private sealed class BlockingPoint : IDisposable
	{
		private readonly ManualResetEventSlim _resume;
		private readonly TaskCompletionSource _reached;

		public BlockingPoint()
		{
			_resume = new();
			_reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
		}

		public Task Reached => _reached.Task.WaitAsync(_timeout);

		public void Wait()
		{
			_reached.TrySetResult();
			if(!_resume.Wait(_timeout))
				throw new TimeoutException();
		}

		public void Resume() => _resume.Set();
		public void Dispose() => _resume.Dispose();
	}

	private sealed class ErrorSuperviser(Action<uint> onError) : Superviser<string>
	{
		protected override bool OnError(object key, IObservable<string> observable, Exception exception, uint count)
		{
			onError(count);
			return base.OnError(key, observable, exception, count);
		}
	}

	private sealed class TrackingObservable(Action subscribe = null, Action dispose = null, Action read = null) : ISupervisable<string>
	{
		public int Subscriptions;
		public int Disposals;
		public IObserver<string> Observer { get; private set; }
		public Action Unsupervised { get; set; }
		public SupervisableOptions Options
		{
			get
			{
				read?.Invoke();
				return field;
			}
			set;
		}

		public void OnUnsupervised(ISuperviser<string> superviser, SupervisableReason reason) => this.Unsupervised?.Invoke();

		public IDisposable Subscribe(IObserver<string> observer)
		{
			this.Observer = observer;
			Interlocked.Increment(ref this.Subscriptions);
			subscribe?.Invoke();

			return new CallbackDisposable(() =>
			{
				Interlocked.Increment(ref this.Disposals);
				dispose?.Invoke();
			});
		}
	}

	private sealed class CallbackDisposable(Action dispose) : IDisposable
	{
		public void Dispose() => dispose();
	}

	private sealed class TestObserver : IObserver<string>
	{
		public int CompletionCount;
		public Action<string> Next { get; set; }
		public Action<Exception> Error { get; set; }

		public void OnCompleted() => Interlocked.Increment(ref this.CompletionCount);

		public void OnNext(string value) => this.Next?.Invoke(value);
		public void OnError(Exception error) => this.Error?.Invoke(error);
	}

	private sealed class MySupervisable : Supervisable<string>, IEquatable<string>, IEquatable<MySupervisable>
	{
		#region 私有变量
		private bool _isUnsupervised;
		#endregion

		#region 构造函数
		public MySupervisable(string name) => this.Name = name;
		#endregion

		#region 公共属性
		public string Name { get; }
		public IObserver<string> Current => this.Observer;
		public Action<IObserver<string>> Subscribed { get; set; }
		protected override void OnSubscribed(IObserver<string> observer) => this.Subscribed?.Invoke(observer);
		#endregion

		#region 取消监视
		public bool IsUnsupervised(int milliseconds) => SpinWait.SpinUntil(() => _isUnsupervised, milliseconds);
		public bool IsUnsupervised(TimeSpan timeout) => SpinWait.SpinUntil(() => _isUnsupervised, timeout);
		protected override void OnUnsupervised(ISuperviser<string> superviser, SupervisableReason reason) => _isUnsupervised = true;
		#endregion

		#region 重写方法
		public bool Equals(string name) => string.Equals(this.Name, name, StringComparison.OrdinalIgnoreCase);
		public bool Equals(MySupervisable other) => other is not null && string.Equals(this.Name, other.Name, StringComparison.OrdinalIgnoreCase);
		public override bool Equals(object obj) => obj switch
		{
			string name => this.Equals(name),
			MySupervisable other => this.Equals(other),
			_ => false,
		};

		public override int GetHashCode() => this.Name.ToUpperInvariant().GetHashCode();
		public override string ToString() => this.Name;
		#endregion
	}
	#endregion
}
