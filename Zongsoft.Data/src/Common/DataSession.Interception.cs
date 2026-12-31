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
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace Zongsoft.Data.Common;

partial class DataSession
{
	#region 回调故障
	// 拦截器可能访问其他数据库。当前驱动不能转换或吞掉来自回调的异常。
	private static readonly ConditionalWeakTable<IDataAccessContextBase, Exception> _interceptorErrors = new();

	internal static bool IsInterceptorError(IDataAccessContextBase context, Exception error) =>
		_interceptorErrors.TryGetValue(context, out var failure) &&
		(ReferenceEquals(error, failure) || error is AggregateException group && group.InnerExceptions.Contains(failure, ReferenceEqualityComparer.Instance));
	#endregion

	#region 结果拦截
	internal static ValueTask FetchAsync(DbCommand command, DbDataReader reader) => command is SessionCommand { Interception: { } interception } ? interception.FetchAsync(reader) : default;
	internal static ValueTask FetchedAsync(DbCommand command) => command is SessionCommand { Interception: { } interception } ? interception.FetchedAsync() : default;
	#endregion

	//与一次命令执行绑定，不能在同一访问器或会话的多个命令间共享。
	private sealed class Interception(IDataAccessContextBase context, string driver, SessionCommand command, CancellationToken cancellation) : DataInterceptionContext(context, driver, command, DataEnvironment.Interceptors)
	{
		#region 成员字段
		private Action<DataInterceptionContext> _ready;
		private int _entered;
		private bool _registering;
		private bool _fetching;
		private long _execution;
		private long _reading;
		private long? _records;
		private bool _exhausted;
		#endregion

		#region 公共属性
		public int? Affected { get; set; }
		public bool Managed => ((SessionCommand)this.Command).Managed;
		public override DataInterceptionStatistics Statistics => new(this.Affected, _records, _exhausted,
			new(Stopwatch.GetElapsedTime(0, _execution), Stopwatch.GetElapsedTime(0, _reading)));
		#endregion

		#region 执行阶段
		public override void OnReady(Action<DataInterceptionContext> callback)
		{
			ArgumentNullException.ThrowIfNull(callback);

			if(!_registering)
				throw new InvalidOperationException(Properties.Resources.DataInterception_InvalidReadyRegistration_Message);

			_ready += callback;
		}

		public async ValueTask EnterAsync()
		{
			_registering = true;

			try
			{
				for(; _entered < this.Interceptors.Count; _entered++)
				{
					cancellation.ThrowIfCancellationRequested();
					await this.Interceptors[_entered].OnExecutingAsync(this, cancellation).ConfigureAwait(false);
				}
			}
			catch(Exception error)
			{
				this.SetError(error);
				throw;
			}
			finally { _registering = false; }
		}

		public void Ready()
		{
			var ready = _ready;
			_ready = null;

			try
			{
				cancellation.ThrowIfCancellationRequested();
				ready?.Invoke(this);
				cancellation.ThrowIfCancellationRequested();
			}
			catch(Exception error)
			{
				this.SetError(error);
				throw;
			}
		}
		#endregion

		#region 读取阶段
		public async ValueTask FetchAsync(DbDataReader reader)
		{
			using var guard = GuardReader(reader);
			this.Reader = reader;
			_records = 0;
			_exhausted = false;

			try
			{
				for(int i = 0; i < _entered; i++)
				{
					cancellation.ThrowIfCancellationRequested();
					await this.Interceptors[i].OnFetchingAsync(this, cancellation).ConfigureAwait(false);
				}

				_fetching = true;
			}
			catch(Exception error)
			{
				this.SetError(error);
				throw;
			}
		}

		public void Record(bool next, bool result)
		{
			if(next)
			{
				if(result && !this.Managed)
					_exhausted = false;

				return;
			}

			if(!_fetching && this.Context is not IDataMutateContextBase && this.Managed)
				return;

			_records ??= 0;
			if(result)
				_records++;
			else
				_exhausted = true;
		}

		public async ValueTask FetchedAsync()
		{
			if(!_fetching)
				return;

			_fetching = false;
			using var guard = GuardReader(this.Reader);
			var errors = await this.NotifyAsync(true).ConfigureAwait(false);
			this.Reader = null;

			if(errors is { Count: 1 })
				ExceptionDispatchInfo.Throw(errors[0]);
			else if(errors != null)
				throw new AggregateException(errors);
		}
		#endregion

		#region 终结阶段
		private void SetError(Exception error)
		{
			if(this.Context is DataExecuteContext)
				((SessionCommand)this.Command).ExecutionFailure = new(error);
			else
				_interceptorErrors.AddOrUpdate(this.Context, error);
		}

		public void Fail(Exception error) => this.Exception ??= error;
		public async ValueTask FinishAsync(Exception cause = null)
		{
			var failures = await this.CompleteAsync(cause == null ? null : [cause]).ConfigureAwait(false);

			if(failures is { Count: > 1 })
				throw new AggregateException(failures);

			if(failures != null && cause == null)
				ExceptionDispatchInfo.Throw(failures[0]);
		}

		public ValueTask<List<Exception>> CompleteAsync(List<Exception> failures)
		{
			this.Reader = null;
			this.Exception ??= failures == null ? null : failures.Count == 1 ? failures[0] : new AggregateException(failures);
			return this.NotifyAsync(false, failures);
		}

		// 逆序等待全部已进入的拦截器。终结通知自身的异常不能改变通知种类或覆盖原始错误。
		private async ValueTask<List<Exception>> NotifyAsync(bool fetched, List<Exception> failures = null)
		{
			for(int i = _entered - 1; i >= 0; i--)
			{
				try
				{
					if(fetched)
						await this.Interceptors[i].OnFetchedAsync(this, cancellation).ConfigureAwait(false);
					else if(this.Exception == null)
						await this.Interceptors[i].OnExecutedAsync(this, cancellation).ConfigureAwait(false);
					else
						await this.Interceptors[i].OnErrorAsync(this, CancellationToken.None).ConfigureAwait(false);
				}
				catch(Exception error)
				{
					if(this.Exception == null)
						this.SetError(error);

					if(!ReferenceEquals(error, this.Exception))
						AddFailure(ref failures, error);
				}
			}

			return failures;
		}
		#endregion

		#region 耗时统计
		public Measurement Measure(bool fetching = false) => new(this, fetching);
		public readonly struct Measurement(Interception owner, bool fetching) : IDisposable
		{
			private readonly long _started = Stopwatch.GetTimestamp();

			public void Dispose()
			{
				if(owner == null)
					return;

				var elapsed = Stopwatch.GetTimestamp() - _started;

				if(fetching)
					owner._reading += elapsed;
				else
					owner._execution += elapsed;
			}
		}
		#endregion
	}
}
