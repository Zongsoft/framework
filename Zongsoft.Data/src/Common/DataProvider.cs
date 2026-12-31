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

using Zongsoft.Configuration;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Common;

public class DataProvider : IDataProvider
{
	#region 事件声明
	public event Func<object, DataAccessErrorEventArgs, CancellationToken, ValueTask> Error;
	public event Func<object, DataAccessEventArgs<IDataAccessContext>, CancellationToken, ValueTask> Executing;
	public event Func<object, DataAccessEventArgs<IDataAccessContext>, CancellationToken, ValueTask> Executed;
	#endregion

	#region 成员字段
	private IDataExecutor _executor;
	private IDataMultiplexer _multiplexer;
	#endregion

	#region 构造函数
	public DataProvider(string name, IEnumerable<IConnectionSettings> settings) : this(name, new DataSourceProvider(settings)) { }
	private DataProvider(string name, IDataSourceProvider sourceProvider)
	{
		if(string.IsNullOrWhiteSpace(name))
			throw new ArgumentNullException(nameof(name));
		if(sourceProvider == null)
			throw new ArgumentNullException(nameof(sourceProvider));

		this.Name = name.Trim();

		_executor = DataExecutor.Instance;
		_multiplexer = new DataMultiplexer(this.Name, sourceProvider);
	}
	#endregion

	#region 静态方法
	/// <summary>使用指定的数据源提供程序创建数据提供程序。</summary>
	/// <param name="name">指定数据提供程序的名称。</param>
	/// <param name="sourceProvider">指定的数据源提供程序。</param>
	/// <returns>返回创建的数据提供程序。</returns>
	public static DataProvider Create(string name, IDataSourceProvider sourceProvider) => new(name, sourceProvider);

	//校验事务中已选定的数据源，不重复触发加权选择。
	internal static bool CanUse(IDataMultiplexer multiplexer, IDataAccessContextBase context, IDataSource source) =>
		multiplexer is DataMultiplexer standard ?
			standard.Selector is DataSourceSelector selector && selector.CanUse(context, source) :
			ReferenceEquals(multiplexer.GetSource(context), source);
	#endregion

	#region 公共属性
	public string Name { get; }

	public IDataExecutor Executor
	{
		get => _executor;
		set => _executor = value ?? throw new ArgumentNullException();
	}

	public IDataMultiplexer Multiplexer
	{
		get => _multiplexer;
		set => _multiplexer = value ?? throw new ArgumentNullException();
	}
	#endregion

	#region 执行方法
	public async ValueTask ExecuteAsync(IDataAccessContext context, CancellationToken cancellation)
	{
		try
		{
			await this.OnExecutingAsync(context, cancellation);

			switch(context)
			{
				case DataSelectContextBase select:
					DataAccessContextUtility.ValidateSchema(select.Schema, select.Entity);
					break;
				case DataDeleteContextBase delete:
					DataAccessContextUtility.ValidateSchema(delete.Schema, delete.Entity);
					break;
				case DataInsertContextBase insert:
					DataAccessContextUtility.ValidateSchema(insert.Schema, insert.Entity);
					break;
				case DataUpdateContextBase update:
					DataAccessContextUtility.ValidateSchema(update.Schema, update.Entity);
					break;
				case DataUpsertContextBase upsert:
					DataAccessContextUtility.ValidateSchema(upsert.Schema, upsert.Entity);
					break;
			}
		}
		catch(Exception exception)
		{
			await AbortAsync(context.Session, exception);
			throw;
		}

		try
		{
			object data = null;
			var mutation = context as IDataMutateContextBase;

			//保存当前操作的原始值
			if(mutation != null)
				data = mutation.Data;

			//合并返回列并准备暂存区，执行前验证当前操作的返回请求。
			DataReturning.Prepare(context);

			//进行具体的执行处理
			await this.OnExecuteAsync(context, cancellation);

			//提交之前确认操作所需的返回行完整。
			DataReturning.Validate(context);

			//确认操作是否已被取消
			cancellation.ThrowIfCancellationRequested();

			//尝试提交当前数据会话
			await context.Session.CommitAsync(cancellation);

			//会话提交完成后，将暂存的返回行分别追加到调用方与当前操作的结果。
			DataReturning.Complete(context);

			//还原当前操作的原始值
			if(mutation != null)
				mutation.Data = data;
		}
		catch(Exception ex)
		{
			//丢弃本次操作暂存的返回行，结束返回值收集。
			DataReturning.Discard(context);

			if(context is IDataMutateContext mutation)
				mutation.Count = 0;
			else if(context is DataExecuteContext execution)
				execution.Result = null;

			// 已接受的独立提交不能再次回滚，也不能让操作级错误处理忽略提交故障。
			if(!context.Session.InTransaction && context.Session.IsCompletionRequested)
				throw;

			await RollbackAsync(context.Session, ex);

			//激发“Error”事件
			var handledException = await this.OnErrorAsync(context, ex, CancellationToken.None);

			//如果“Error”事件处理完异常则退出
			if(handledException == null)
				return;

			//如果“Error”事件没有处理异常，则重抛以尽量避免异常过多嵌套
			if(object.ReferenceEquals(ex, handledException))
				throw;

			// 仅直接传播本次命令由引擎合并的故障，驱动或事件处理器替换的异常仍按原规则包装。
			if(handledException is DataException || context is DataExecuteContext command && ReferenceEquals(handledException, command.ExecutionFailure?.Error))
				throw handledException;

			throw new DataException(Properties.Resources.DataProvider_ExecutionFailed_Message, handledException);
		}
		finally
		{
			if(context is DataExecuteContext execution)
				execution.ExecutionFailure = null;
		}

		//激发“Executed”事件
		await this.OnExecutedAsync(context, cancellation);
	}
	#endregion

	#region 导入方法
	public async ValueTask ImportAsync(DataImportContext context, CancellationToken cancellation)
	{
		try
		{
			await this.OnExecutingAsync(context, cancellation);
		}
		catch(Exception exception)
		{
			await AbortAsync(context.Session, exception);
			throw;
		}

		try
		{
			await context.Session.ImportAsync(context, importer: null, cancellation);

			//尝试提交当前数据会话
			await context.Session.CommitAsync(cancellation);
		}
		catch(Exception ex)
		{
			context.Count = 0;

			// 已接受的独立提交不能再次回滚，也不能让操作级错误处理忽略提交故障。
			if(!context.Session.InTransaction && context.Session.IsCompletionRequested)
				throw;

			await RollbackAsync(context.Session, ex);

			//激发“Error”事件
			var handledException = await this.OnErrorAsync(context, ex, CancellationToken.None);

			//如果“Error”事件处理完异常则退出
			if(handledException == null)
				return;

			//如果“Error”事件没有处理异常，则重抛以尽量避免异常过多嵌套
			if(object.ReferenceEquals(ex, handledException))
				throw;

			throw handledException is DataException ? handledException :
				new DataException(Properties.Resources.DataProvider_ExecutionFailed_Message, handledException);
		}

		//激发“Executed”事件
		await this.OnExecutedAsync(context, cancellation);
	}
	#endregion

	#region 虚拟方法
	protected virtual async ValueTask OnExecuteAsync(IDataAccessContext context, CancellationToken cancellation)
	{
		if(context is IDataMutateContext mutation && mutation.IsMultiple())
		{
			var data = mutation.Data;

			try
			{
				await this.ExecuteBatchesAsync(mutation, cancellation).ConfigureAwait(false);
			}
			finally
			{
				mutation.Data = data;
			}
		}
		else
			await this.ExecuteStatementsAsync(context, cancellation);
	}
	#endregion

	#region 激发事件
	protected virtual async ValueTask<Exception> OnErrorAsync(IDataAccessContext context, Exception exception, CancellationToken cancellation)
	{
		//通知数据驱动器发生了一个异常
		if(context is DataExecuteContext execution)
			exception = await MapExecutionErrorAsync(execution, exception, cancellation);
		else if(!DataSession.IsInterceptorError(context, exception))
		{
			try
			{
				exception = await context.Source.Driver.OnErrorAsync(context, exception, cancellation);
			}
			catch(Exception mapping) when(!ReferenceEquals(mapping, exception))
			{
				throw new AggregateException(exception, mapping);
			}
		}

		//如果驱动器已经处理了异常则返回空
		if(exception == null)
			return null;

		var error = this.Error;

		if(error != null)
		{
			//构建错误事件参数对象
			var args = new DataAccessErrorEventArgs(context, exception);

			try
			{
				await this.RaiseAsync(error, args, cancellation);
			}
			catch(Exception notification) when(!ReferenceEquals(notification, exception))
			{
				// 处理器可能重抛本次命令已合并的执行或清理异常。保留原组，不展开第三方聚合。
				if(context is DataExecuteContext command && command.ExecutionFailure?.Match(exception)?.Group is { } group &&
					group.InnerExceptions.Contains(notification, ReferenceEqualityComparer.Instance))
					System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(group);

				// 保留通知前的驱动转换结果及其清理故障，通知异常独立列在后面。
				throw new AggregateException(exception, notification);
			}

			//如果异常处理已经完成则返回空，否则返回处理后的异常
			return args.ExceptionHandled ? null : args.Exception;
		}

		return exception;
	}

	protected virtual ValueTask OnExecutingAsync(IDataAccessContext context, CancellationToken cancellation) => this.RaiseAsync(this.Executing, new DataAccessEventArgs(context), cancellation);
	protected virtual ValueTask OnExecutedAsync(IDataAccessContext context, CancellationToken cancellation) => this.RaiseAsync(this.Executed, new DataAccessEventArgs(context), cancellation);
	#endregion

	#region 私有方法
	private static async ValueTask<Exception> MapExecutionErrorAsync(DataExecuteContext context, Exception exception, CancellationToken cancellation)
	{
		// 独立会话回滚后驱动才能另取连接查询元数据。仅拆开本次命令在释放资源时合并的故障。
		var failure = context.ExecutionFailure?.Match(exception);

		if(exception is OperationCanceledException || failure is { Original: null })
			return exception;

		var group = failure?.Group;
		var cause = failure?.Original ?? exception;

		try
		{
			var mapped = await context.Source.Driver.OnErrorAsync(context, cause, cancellation);
			if(group == null)
				return mapped;

			if(mapped == null || group.InnerExceptions.Contains(mapped, ReferenceEqualityComparer.Instance))
				return group;

			var errors = group.InnerExceptions.ToArray();
			var index = Array.FindIndex(errors, error => ReferenceEquals(error, cause));
			if(index < 0)
				return group;

			errors[index] = mapped;
			group = new AggregateException(errors);
		}
		catch(Exception mapping)
		{
			if(ReferenceEquals(mapping, cause) || group?.InnerExceptions.Contains(mapping, ReferenceEqualityComparer.Instance) == true)
				return exception;

			group = group == null ? new AggregateException(cause, mapping) : new AggregateException(group.InnerExceptions.Append(mapping));
		}

		context.ExecutionFailure = new(group, null);
		return group;
	}

	// 在原调用流中调用前置方法，仅共享失败清理。前置故障不进入操作级错误转换。
	private static ValueTask AbortAsync(DataSession session, Exception cause) =>
		session.InTransaction || session.IsCompletionRequested ? ValueTask.CompletedTask : RollbackAsync(session, cause);

	private static async ValueTask RollbackAsync(DataSession session, Exception cause)
	{
		try
		{
			await session.RollbackAsync(CancellationToken.None);
		}
		catch(Exception error) when(!ReferenceEquals(error, cause))
		{
			//保留原始操作故障及独立的回滚故障。
			throw new AggregateException(cause, error);
		}
	}

	private async ValueTask ExecuteBatchesAsync(IDataMutateContext context, CancellationToken cancellation)
	{
		const int CAPACITY = 256;

		var batch = Utility.CreateList(context.Data);
		var input = Utility.EnumerateAsync(context.Data).GetAsyncEnumerator(cancellation);

		try
		{
			while(await input.MoveNextAsync().ConfigureAwait(false))
			{
				cancellation.ThrowIfCancellationRequested();
				batch.Add(input.Current);
				if(batch.Count < CAPACITY)
					continue;

				context.Data = batch;
				await this.ExecuteStatementsAsync(context, cancellation).ConfigureAwait(false);
				batch = Utility.CreateList(batch);
			}
		}
		catch(Exception exception)
		{
			await DataSession.ReleaseAfterFailureAsync(input, exception).ConfigureAwait(false);
			throw;
		}

		await input.DisposeAsync().ConfigureAwait(false);
		if(batch.Count > 0)
		{
			context.Data = batch;
			await this.ExecuteStatementsAsync(context, cancellation).ConfigureAwait(false);
		}
	}

	private async ValueTask ExecuteStatementsAsync(IDataAccessContext context, CancellationToken cancellation)
	{
		IAsyncEnumerator<IStatementBase> statements = null;
		var executing = false;

		try
		{
			statements = context.Source.Driver.Builder.BuildAsync(context, cancellation).GetAsyncEnumerator();

			while(await statements.MoveNextAsync().ConfigureAwait(false))
			{
				var statement = statements.Current;
				executing = true;
				await DataExecutorUtility.ExecuteAsync(context, statement,
					ReferenceEquals(_executor, DataExecutor.Instance) ? context.Source.Driver.Executor : _executor, cancellation).ConfigureAwait(false);
				executing = false;
			}
		}
		catch(Exception exception)
		{
			// 迭代器的 finally 也可能在最后一次 MoveNextAsync 中执行。
			var execution = context as DataExecuteContext;
			if(!executing && execution != null)
				execution.ExecutionFailure = new(exception);

			if(statements != null)
				await DataSession.ReleaseAfterFailureAsync(statements, exception, execution: execution).ConfigureAwait(false);

			throw;
		}

		try
		{
			await statements.DisposeAsync().ConfigureAwait(false);
		}
		catch(Exception cleanup) when(context is DataExecuteContext execution)
		{
			execution.ExecutionFailure = new(cleanup);
			throw;
		}
	}

	private async ValueTask RaiseAsync<TArgs>(Func<object, TArgs, CancellationToken, ValueTask> handlers, TArgs args, CancellationToken cancellation)
	{
		if(handlers != null)
		{
			foreach(Func<object, TArgs, CancellationToken, ValueTask> handler in handlers.GetInvocationList())
				await handler(this, args, cancellation);
		}
	}
	#endregion

	#region 嵌套子类
	private class DataAccessEventArgs(IDataAccessContext context) : DataAccessEventArgs<IDataAccessContext>(context)
	{
	}

	private sealed class DataExecutor : IDataExecutor
	{
		public static readonly DataExecutor Instance = new();

		public ValueTask ExecuteAsync(IDataAccessContext context, IStatementBase statement, CancellationToken cancellation = default) =>
			context.Source.Driver.Executor.ExecuteAsync(context, statement, cancellation);
	}

	private class DataMultiplexer : IDataMultiplexer
	{
		#region 成员字段
		private readonly string _name;
		private readonly IDataSourceProvider _provider;
		private Lazy<IDataSourceSelector> _selector;
		#endregion

		#region 构造函数
		public DataMultiplexer(string name, IDataSourceProvider sourceProvider)
		{
			_name = name;
			_provider = sourceProvider;
			_selector = this.CreateSelector();
		}
		#endregion

		#region 公共属性
		public IDataSourceProvider Provider => _provider;
		public IDataSourceSelector Selector
		{
			get
			{
				//尚未完成初始化时不应由该属性触发数据源解析。
				var selector = Volatile.Read(ref _selector);
				return selector.IsValueCreated ? selector.Value : null;
			}
		}
		#endregion

		#region 公共方法
		public IDataSource GetSource(IDataAccessContextBase context)
		{
			var initializer = Volatile.Read(ref _selector);
			IDataSourceSelector selector;

			try
			{
				selector = initializer.Value;
			}
			catch
			{
				//Lazy<T>会缓存初始化异常，故替换失败的实例以允许后续调用重试。
				Interlocked.CompareExchange(ref _selector, this.CreateSelector(), initializer);
				throw;
			}

			return selector.GetSource(context) ?? throw new DataException(Properties.Resources.DataProvider_SourceNotMatched_Message);
		}
		#endregion

		#region 私有方法
		private Lazy<IDataSourceSelector> CreateSelector() => new(() =>
		{
			var sources = this.Provider.GetSources(_name).ToArray();

			if(sources == null || sources.Length == 0)
				throw new DataException(string.Format(Properties.Resources.DataProvider_SourcesNotFound_Message, _name));

			return new DataSourceSelector(sources);
		}, LazyThreadSafetyMode.ExecutionAndPublication);
		#endregion
	}
	#endregion
}
