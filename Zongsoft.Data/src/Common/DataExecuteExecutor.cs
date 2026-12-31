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
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Common;

public class DataExecuteExecutor : IDataExecutor<ExecutionStatement>
{
	#region 异步执行
	public ValueTask<bool> ExecuteAsync(IDataAccessContext context, ExecutionStatement statement, CancellationToken cancellation)
	{
		if(context is DataExecuteContext ctx)
			return this.OnExecuteAsync(ctx, statement, cancellation);

		throw new DataException(string.Format(Properties.Resources.DataExecutor_UnsupportedContext_Message, this.GetType().Name, context.GetType().Name));
	}

	protected virtual async ValueTask<bool> OnExecuteAsync(DataExecuteContext context, ExecutionStatement statement, CancellationToken cancellation)
	{
		// 非查询的结果类型为空，object 和其他泛型参数一样表示结果集。
		if(!context.IsScalar && context.ResultType != null)
		{
			// 写命令必须在提供程序提交前读完并归还租约，后置回调枚举结果也不能重放写入。
			var results = (IResultCollection)Activator.CreateInstance(typeof(ResultCollection<>).MakeGenericType(context.ResultType), [context, statement]);
			context.Result = results.Deferred ? results : await results.BufferAsync(cancellation).ConfigureAwait(false);
			return false;
		}

		DbCommand command = null;
		var executing = false;

		try
		{
			command = context.Session.BuildCommand(context, statement);
			if(statement.IsProcedure)
				command.CommandType = CommandType.StoredProcedure;

			executing = true;
			if(context.IsScalar)
				context.Result = await command.ExecuteScalarAsync(cancellation).ConfigureAwait(false);
			else
				context.Result = await command.ExecuteNonQueryAsync(cancellation).ConfigureAwait(false);
		}
		catch(Exception exception)
		{
			await DataSession.ReleaseReaderAsync(null, command, exception, execution: context, executing: executing).ConfigureAwait(false);
			throw;
		}

		await DataSession.ReleaseReaderAsync(null, command, outputs: statement, execution: context).ConfigureAwait(false);
		return false;
	}
	#endregion

	#region 内部方法
	internal static void SetOutputs(DataExecuteContext context, ExecutionStatement statement, DbCommand command)
	{
		if(command == null)
			return;

		Utility.ForEachParameter(statement.Outputs ?? context.Parameters, (Statement: statement, Command: command), static (state, parameter) =>
		{
			if(parameter?.Direction is not (ParameterDirection.Output or ParameterDirection.InputOutput or ParameterDirection.ReturnValue))
				return;

			var name = state.Statement.GetParameterName(parameter.Name);
			if(name != null && state.Command.Parameters.Contains(name))
			{
				var value = state.Command.Parameters[name].Value;
				parameter.Value = Convert.IsDBNull(value) ? null : value;
			}
		});
	}
	#endregion

	#region 嵌套子类
	private interface IResultCollection
	{
		bool Deferred { get; }
		ValueTask<object> BufferAsync(CancellationToken cancellation);
	}

	private sealed class ResultCollection<T> : IAsyncEnumerable<T>, IResultCollection
	{
		#region 成员字段
		private readonly DataExecuteContext _context;
		private readonly ExecutionStatement _statement;
		private readonly List<T> _items;
		#endregion

		#region 构造函数
		public ResultCollection(DataExecuteContext context, ExecutionStatement statement)
		{
			_context = context;
			_statement = statement;

			if(statement.Command.Mutability != Metadata.DataCommandMutability.None)
				_items = new List<T>();
		}
		#endregion

		#region 遍历迭代
		public bool Deferred => _items == null;

		public async ValueTask<object> BufferAsync(CancellationToken cancellation)
		{
			var iterator = await this.OpenAsync(cancellation).ConfigureAwait(false);

			await using(iterator.ConfigureAwait(false))
				await iterator.ReadAsync().ConfigureAwait(false);

			return Collections.Enumerable.Asynchronize(_items);
		}

		public async IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellation)
		{
			var iterator = await this.OpenAsync(cancellation).ConfigureAwait(false);

			await using(iterator.ConfigureAwait(false))
			{
				while(await iterator.ReadAsync().ConfigureAwait(false))
					yield return iterator.Current;
			}
		}

		private async ValueTask<ResultIterator> OpenAsync(CancellationToken cancellation)
		{
			DbCommand command = null;
			DbDataReader reader = null;
			var executing = false;

			try
			{
				command = _context.Session.BuildCommand(_context, _statement);
				if(_statement.IsProcedure)
					command.CommandType = CommandType.StoredProcedure;

				executing = true;
				reader = await command.ExecuteReaderAsync(cancellation).ConfigureAwait(false);
				executing = false;

				await DataSession.FetchAsync(command, reader).ConfigureAwait(false);
				using var scope = new DataSession.Reading(reader);
				return new ResultIterator(this, command, reader, cancellation);
			}
			catch(Exception exception)
			{
				await this.ReleaseAsync(reader, command, exception, executing).ConfigureAwait(false);
				throw;
			}
		}

		private ValueTask ReleaseAsync(DbDataReader reader, DbCommand command, Exception exception, bool executing, bool outputs = false) =>
			DataSession.ReleaseReaderAsync(reader, command, exception,
				outputs && _context.Parameters != null ? _statement : null,
				_context, this.Deferred, executing: executing);
		#endregion

		#region 嵌套子类
		private sealed class ResultIterator : IAsyncDisposable
		{
			private DbDataReader _reader;
			private readonly DbCommand _command;
			private readonly ResultCollection<T> _results;
			private readonly IDataPopulator _populator;
			private readonly CancellationToken _cancellation;

			public ResultIterator(ResultCollection<T> results, DbCommand command, DbDataReader reader, CancellationToken cancellation)
			{
				_reader = reader ?? throw new ArgumentNullException(nameof(reader));
				_command = command;
				_results = results;
				_cancellation = cancellation;
				_populator = DataEnvironment.Populators.GetPopulator(results._context.Source.Driver, typeof(T), _reader);
			}

			public T Current { get; private set; }

			[System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder<>))]
			public async ValueTask<bool> ReadAsync()
			{
				var reader = _reader;
				if(reader == null)
					return false;

				var executing = false;

				try
				{
					// 填充首个结果集后先退出读取保护，回调中的查询可能触发缓冲。
					using(var scope = new DataSession.Reading(reader))
					{
						while(true)
						{
							_cancellation.ThrowIfCancellationRequested();

							executing = true;
							if(!await scope.ReadAsync(_cancellation).ConfigureAwait(false))
								break;

							// 填充器可能访问其它连接，其异常不得交给当前驱动转换。
							executing = false;
							this.Current = _populator.Populate<T>(reader);
							if(_results.Deferred)
								return true;

							_results._items.Add(this.Current);
						}
					}

					// 流式查询在释放读取器时统一通知。写命令还要排空后续结果。
					if(!_results.Deferred)
					{
						executing = false;
						await DataSession.FetchedAsync(_command).ConfigureAwait(false);

						using var scope = new DataSession.Reading(reader);
						executing = true;
						_cancellation.ThrowIfCancellationRequested();

						while(await scope.NextResultAsync(_cancellation).ConfigureAwait(false))
						{
							_cancellation.ThrowIfCancellationRequested();
							while(await scope.ReadAsync(_cancellation).ConfigureAwait(false))
								_cancellation.ThrowIfCancellationRequested();

							_cancellation.ThrowIfCancellationRequested();
						}
					}
				}
				catch(Exception exception)
				{
					await this.DisposeAsync(exception, executing).ConfigureAwait(false);
					throw;
				}

				await this.DisposeAsync().ConfigureAwait(false);
				return false;
			}

			public ValueTask DisposeAsync() => this.DisposeAsync(null);
			private ValueTask DisposeAsync(Exception exception, bool executing = false)
			{
				var reader = Interlocked.Exchange(ref _reader, null);
				return reader == null ? ValueTask.CompletedTask : _results.ReleaseAsync(reader, _command, exception, executing, true);
			}
		}
		#endregion
	}
	#endregion
}
