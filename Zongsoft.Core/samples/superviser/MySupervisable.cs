using System;
using System.Threading;

using Zongsoft.Terminals;
using Zongsoft.Components;

namespace Zongsoft.Samples;

public class MySupervisable : Supervisable<string>, IEquatable<MySupervisable>, IEquatable<string>, IDisposable
{
	#region 常量定义
	private const int INTERVAL = 2000;
	#endregion

	#region 成员字段
	private readonly Lock _sync;
	private Timer _timer;
	private bool _disposed;
	#endregion

	#region 构造函数
	public MySupervisable(string name, SupervisableOptions options = null) : base(options)
	{
		_sync = new();
		this.Name = name ?? throw new ArgumentNullException(nameof(name));
	}
	#endregion

	#region 公共属性
	public string Name { get; }
	public bool IsRunning => Volatile.Read(ref _timer) != null;
	public bool IsObserved => this.Observer != null;
	public DateTime Timestamp { get; private set; }
	#endregion

	#region 公共方法
	public void Open() => this.StartTimer(requireObserver: false);
	public void Resume() => this.StartTimer(requireObserver: true);

	public void Pause()
	{
		lock(_sync)
			this.StopTimer();
	}

	public void Close()
	{
		IObserver<string> observer;

		lock(_sync)
		{
			observer = this.Observer;
			this.StopTimer();
		}

		observer?.OnCompleted();
	}

	// 心跳只报告活动，不采样，也不改变最后采样时间。
	public void Heartbeat() => this.Observer?.OnNext(default);

	public void Error(string message = null)
	{
		if(string.IsNullOrEmpty(message))
			message = $"Err #{Random.Shared.NextInt64():X}";

		this.Observer?.OnError(new InvalidOperationException(message));
	}
	#endregion

	#region 私有方法
	private void StartTimer(bool requireObserver)
	{
		lock(_sync)
		{
			// 批量命令取得快照后，采集器可能已失活并正在等待重连。
			if(_disposed || _timer != null || (requireObserver && !this.IsObserved))
				return;

			using var flow = ExecutionContext.IsFlowSuppressed() ? default : ExecutionContext.SuppressFlow();
			_timer = new Timer(this.OnTick);
			_timer.Change(0, INTERVAL);
		}
	}

	private void StopTimer()
	{
		_timer?.Dispose();
		_timer = null;
	}

	private void OnTick(object state)
	{
		IObserver<string> observer;

		lock(_sync)
		{
			if(!ReferenceEquals(state, _timer))
				return;

			observer = this.Observer;
			this.Timestamp = DateTime.Now;
		}

		try
		{
			observer?.OnNext(Random.Shared.NextInt64().ToString("X"));
		}
		catch(Exception exception)
		{
			System.Diagnostics.Trace.TraceError(exception.ToString());
		}
	}
	#endregion

	#region 重写方法
	protected override void OnSubscribed(IObserver<string> observer)
	{
		lock(_sync)
			ObjectDisposedException.ThrowIf(_disposed, this);

		Terminal.WriteLine(
			CommandOutletContent.Create(CommandOutletColor.DarkGray, $"[{DateTime.Now:HH:mm:ss.fff}] ")
								.Append(CommandOutletColor.DarkGreen, $"{this.Name} Subscribed."));
	}

	protected override void OnUnsupervised(ISuperviser<string> superviser, SupervisableReason reason)
	{
		lock(_sync)
		{
			if(this.Observer == null)
				this.StopTimer();
		}

		Terminal.WriteLine(
			CommandOutletContent.Create(CommandOutletColor.DarkGray, $"[{DateTime.Now:HH:mm:ss.fff}] ")
								.Append(CommandOutletColor.DarkCyan, $"{this.Name} Unsupervised<{reason}>."));
	}

	public bool Equals(string name) => string.Equals(this.Name, name, StringComparison.OrdinalIgnoreCase);
	public bool Equals(MySupervisable other) => other is not null && string.Equals(this.Name, other.Name, StringComparison.OrdinalIgnoreCase);
	public override bool Equals(object obj) => obj switch
	{
		string name => this.Equals(name),
		MySupervisable supervisable => this.Equals(supervisable),
		_ => false,
	};

	public override int GetHashCode() => this.Name.ToUpperInvariant().GetHashCode();
	public override string ToString() => this.Options == null ?
		$"[{(this.IsRunning ? "Running" : "Stopped")} | {(this.IsObserved ? "Observed" : "Unobserved")}] {this.Name}@{this.Timestamp:HH:mm:ss.fff}" :
		$"[{(this.IsRunning ? "Running" : "Stopped")} | {(this.IsObserved ? "Observed" : "Unobserved")}] {this.Name}@{this.Timestamp:HH:mm:ss.fff}({this.Options})";
	#endregion

	#region 处置方法
	public void Dispose()
	{
		this.Dispose(true);
		GC.SuppressFinalize(this);
	}

	protected virtual void Dispose(bool disposing)
	{
		lock(_sync)
		{
			if(_disposed)
				return;

			_disposed = true;
		}

		if(disposing)
			this.Close();

		Terminal.WriteLine(CommandOutletColor.Magenta, $"The {this.Name} supervisable object was disposed.");
	}
	#endregion
}
