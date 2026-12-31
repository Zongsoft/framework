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
using System.Collections;
using System.Collections.Generic;

using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Common;

public class DataSelectExecutor : IDataExecutor<SelectStatement>
{
	#region 异步执行
	public ValueTask<bool> ExecuteAsync(IDataAccessContext context, SelectStatement statement, CancellationToken cancellation)
	{
		switch(context)
		{
			case DataSelectContext selection:
				return this.OnExecuteAsync(selection, statement, cancellation);
			case DataInsertContext insertion:
				return this.OnExecuteAsync(insertion, statement, cancellation);
			case DataUpsertContext upsertion:
				return this.OnExecuteAsync(upsertion, statement, cancellation);
			case DataUpdateContext updation:
				return this.OnExecuteAsync(updation, statement, cancellation);
		}

		throw new DataException(string.Format(Properties.Resources.DataExecutor_UnsupportedContext_Message, this.GetType().Name, context.GetType().Name));
	}

	protected virtual ValueTask<bool> OnExecuteAsync(DataSelectContext context, SelectStatement statement, CancellationToken cancellation)
	{
		context.Result = CreateResults(context.ModelType, context, statement, 0, context.Paging);
		return ValueTask.FromResult(false);
	}

	protected virtual ValueTask<bool> OnExecuteAsync(DataInsertContext context, SelectStatement statement, CancellationToken cancellation) =>
		RetrieveSequenceAsync(context, context.Schema, statement, cancellation);

	protected virtual ValueTask<bool> OnExecuteAsync(DataUpsertContext context, SelectStatement statement, CancellationToken cancellation) =>
		RetrieveSequenceAsync(context, context.Schema, statement, cancellation);

	protected virtual async ValueTask<bool> OnExecuteAsync(DataUpdateContext context, SelectStatement statement, CancellationToken cancellation)
	{
		var command = context.Session.BuildCommand(context, statement);
		DbDataReader reader = null;

		try
		{
			StatementSlotter.Evaluate(context, statement, command);
			await statement.BindAsync(context, command, cancellation).ConfigureAwait(false);
			reader = await command.ExecuteReaderAsync(cancellation).ConfigureAwait(false);

			if(context.Options.HasReturning(out _))
			{
				using var scope = new DataSession.Reading(reader);
				while(await scope.ReadAsync(cancellation).ConfigureAwait(false))
				{
					cancellation.ThrowIfCancellationRequested();
					DataReturning.Populate(context, reader);
				}
			}
		}
		catch(Exception exception)
		{
			await DataSession.ReleaseReaderAsync(reader, command, exception).ConfigureAwait(false);
			throw;
		}

		await DataSession.ReleaseReaderAsync(reader, command).ConfigureAwait(false);
		return true;
	}
	#endregion

	#region 私有方法
	private static async ValueTask<bool> RetrieveSequenceAsync(IDataMutateContext context, Schema schema, SelectStatement statement, CancellationToken cancellation)
	{
		var command = context.Session.BuildCommand(context, statement);
		DbDataReader reader = null;

		try
		{
			StatementSlotter.Evaluate(context, statement, command);
			await statement.BindAsync(context, command, cancellation).ConfigureAwait(false);
			reader = await command.ExecuteReaderAsync(cancellation).ConfigureAwait(false);

			using var scope = new DataSession.Reading(reader);
			if(await scope.ReadAsync(cancellation).ConfigureAwait(false))
			{
				for(int i = 0; i < reader.FieldCount; i++)
				{
					var member = string.IsNullOrEmpty(statement.Alias) ? schema.Find(reader.GetName(i)) : schema.Find(statement.Alias);

					if(member != null)
					{
						if(member.Token.Property.IsComplex && member.Children.TryGetValue(reader.GetName(i), out var child))
							member = child;

						var data = context.Data;
						SetSequenceValue(data, member, reader, i);
						context.Data = data;
					}
				}
			}
		}
		catch(Exception exception)
		{
			await DataSession.ReleaseReaderAsync(reader, command, exception).ConfigureAwait(false);
			throw;
		}

		await DataSession.ReleaseReaderAsync(reader, command).ConfigureAwait(false);
		return true;
	}

	private static void SetSequenceValue(object data, SchemaMember member, DbDataReader reader, int ordinal)
	{
		var value = reader.GetValue(ordinal);
		if(data == null || value == null || Convert.IsDBNull(value))
			return;

		if(Utility.IsMultiple(data, out var enumerable))
		{
			var builtin = member.Token.Property.IsSimplex(out var simplex) && simplex.Sequence.IsBuiltin;
			var id = builtin ? Zongsoft.Common.Convert.ConvertValue<long>(value) : 0;
			var input = enumerable.GetEnumerator();

			try
			{
				while(input.MoveNext())
				{
					var current = input.Current;
					member.Token.SetValue(ref current, builtin ? id++ : value);
				}
			}
			catch(Exception exception)
			{
				DataSession.ReleaseInputAfterFailure(input, exception, reader);
				throw;
			}

			(input as IDisposable)?.Dispose();
		}
		else
			member.Token.SetValue(ref data, value);
	}

	private static object CreateResults(Type elementType, DataSelectContext context, SelectStatement statement, int skip, Paging paging = null, KeyValuePair<string, object>[] parameters = null)
	{
		return System.Activator.CreateInstance(
			typeof(LazyCollection<>).MakeGenericType(elementType),
			[context, statement, skip, paging, parameters]);
	}
	#endregion

	#region 嵌套子类
	private interface ILazyCollection
	{
		ValueTask<IEnumerable> MaterializeAsync(bool array, CancellationToken cancellation);
	}

	private sealed class LazyCollection<T> : ILazyCollection, IPageable, IAsyncEnumerable<T>
	{
		#region 事件定义
		public event Func<object, PagingEventArgs, CancellationToken, ValueTask> Paginated;
		#endregion

		#region 成员变量
		private readonly int _skip;
		private readonly Paging _paging;
		private readonly KeyValuePair<string, object>[] _parameters;
		private readonly DataSelectContext _context;
		private readonly SelectStatement _statement;
		#endregion

		#region 构造函数
		public LazyCollection(DataSelectContext context, SelectStatement statement, int skip, Paging paging, KeyValuePair<string, object>[] parameters)
		{
			_skip = skip;
			_context = context ?? throw new ArgumentNullException(nameof(context));
			_statement = statement ?? throw new ArgumentNullException(nameof(statement));
			_parameters = parameters;
			_paging = paging;
		}
		#endregion

		#region 公共属性
		public bool Suppressed => _context.Paging == null || !_context.Paging.IsPaged();
		#endregion

		#region 遍历迭代
		public async IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellation)
		{
			var iterator = await this.OpenAsync(cancellation).ConfigureAwait(false);

			await using(iterator.ConfigureAwait(false))
			{
				while(await iterator.MoveNextAsync().ConfigureAwait(false))
					yield return iterator.Current;
			}
		}

		public async ValueTask<IEnumerable> MaterializeAsync(bool array, CancellationToken cancellation)
		{
			var items = new List<T>();
			var iterator = await this.OpenAsync(cancellation).ConfigureAwait(false);

			await using(iterator.ConfigureAwait(false))
				await iterator.ReadAsync(items).ConfigureAwait(false);

			return array ? items.ToArray() : items;
		}

		// 延迟枚举时独立会话可能已经结束。总数与当页均通过只读读取器借用连接。
		private async ValueTask<long> GetTotalAsync(CancellationToken cancellation)
		{
			var count = _statement.CreateCount();
			var command = _context.Session.BuildCommand(_context, count);

			long total;
			DbDataReader reader = null;

			try
			{
				StatementSlotter.Evaluate(_context, count, command);
				reader = await command.ExecuteReaderAsync(cancellation).ConfigureAwait(false);
				using var scope = new DataSession.Reading(reader);
				total = await scope.ReadAsync(cancellation).ConfigureAwait(false) ? Convert.ToInt64(reader.GetValue(0)) : 0;
			}
			catch(Exception exception)
			{
				await DataSession.ReleaseReaderAsync(reader, command, exception).ConfigureAwait(false);
				throw;
			}

			await DataSession.ReleaseReaderAsync(reader, command).ConfigureAwait(false);
			return total;
		}

		private async ValueTask<LazyIterator> OpenAsync(CancellationToken cancellation)
		{
			var paged = _paging != null && _paging.IsPaged();
			var separate = paged && _statement.Paging?.IsLimited() == true;

			if(separate)
				_paging.Total = await this.GetTotalAsync(cancellation).ConfigureAwait(false);

			var command = _context.Session.BuildCommand(_context, _statement);
			DbDataReader reader = null;

			try
			{
				if(_parameters == null)
					StatementSlotter.Evaluate(_context, _statement, command);
				else
				{
					foreach(var parameter in _parameters)
						command.Parameters[parameter.Key].Value = parameter.Value;
				}

				reader = await command.ExecuteReaderAsync(cancellation).ConfigureAwait(false);

				if(paged && !separate)
				{
					using var scope = new DataSession.Reading(reader);

					if(await scope.ReadAsync(cancellation).ConfigureAwait(false))
						_paging.Total = Convert.ToInt64(reader.GetValue(0));

					if(!await scope.NextResultAsync(cancellation).ConfigureAwait(false))
						throw new DataException(Properties.Resources.Paging_MissingResult_Message);
				}

				if(_skip == 0)
					await DataSession.FetchAsync(command, reader).ConfigureAwait(false);

				// 回调可以发起下一条命令并触发缓冲，但不能等待本次枚举终结。
				if(paged && this.Paginated is { } handlers)
				{
					using var guard = DataSession.GuardReader(reader);
					var args = new PagingEventArgs(_context.Name, _paging);

					foreach(Func<object, PagingEventArgs, CancellationToken, ValueTask> handler in handlers.GetInvocationList())
						await handler(this, args, cancellation).ConfigureAwait(false);
				}

				using var reading = new DataSession.Reading(reader);
				return new LazyIterator(_context, _statement, command, reader, _skip, cancellation);
			}
			catch(Exception exception)
			{
				await DataSession.ReleaseReaderAsync(reader, command, exception).ConfigureAwait(false);
				throw;
			}
		}
		#endregion

		#region 数据迭代
		private sealed class LazyIterator : IAsyncEnumerator<T>
		{
			#region 成员变量
			private T _current;
			private DbDataReader _reader;
			private readonly DbCommand _command;
			private readonly int _skip;
			private readonly IDataPopulator _populator;
			private readonly DataSelectContext _context;
			private readonly CancellationToken _cancellation;
			private readonly List<SlaveToken> _slaves;
			#endregion

			#region 构造函数
			public LazyIterator(DataSelectContext context, SelectStatement statement, DbCommand command, DbDataReader reader, int skip, CancellationToken cancellation = default)
			{
				var entity = context.Entity;

				if(!string.IsNullOrEmpty(statement.Alias))
				{
					var complex = (IDataEntityComplexProperty)context.Entity.Find(statement.Alias);
					entity = complex.GetTarget();
				}

				_context = context;
				_command = command;
				_reader = reader;
				_skip = skip;
				_cancellation = cancellation;
				_slaves = GetSlaves(context, statement, reader);

				if(Zongsoft.Common.TypeExtension.IsNullable(typeof(T), out var underlyingType))
					_populator = DataEnvironment.Populators.GetPopulator(context.Source.Driver, underlyingType, _reader, entity);
				else
					_populator = DataEnvironment.Populators.GetPopulator(context.Source.Driver, typeof(T), _reader, entity);
			}
			#endregion

			#region 公共成员
			public T Current => _current;
			public ValueTask<bool> MoveNextAsync() => this.ReadAsync(null);

			//只在读取并填充当前行时持有读取保护，从属查询和调用方可以触发按需缓冲
			[System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder<>))]
			public async ValueTask<bool> ReadAsync(List<T> items)
			{
				var reader = _reader;

				if(reader == null)
					return false;

				try
				{
					while(true)
					{
						_cancellation.ThrowIfCancellationRequested();
						T model;

						using(var scope = new DataSession.Reading(reader))
						{
							if(!await scope.ReadAsync(_cancellation).ConfigureAwait(false))
								break;

							model = _populator.Populate<T>(reader);
						}

						if(model != null && _slaves != null)
							await this.PopulateSlavesAsync(model).ConfigureAwait(false);

						if(items == null)
						{
							_current = model;
							return true;
						}

						items.Add(model);
					}
				}
				catch(Exception exception)
				{
					await this.DisposeAsync(exception).ConfigureAwait(false);
					throw;
				}

				await this.DisposeAsync().ConfigureAwait(false);
				return false;
			}
			#endregion

			#region 私有方法
			private async ValueTask PopulateSlavesAsync(T model)
			{
				foreach(var slave in _slaves)
				{
					var container = slave.GetContainer(model, _skip);

					if(container == null)
						continue;

					//每行只复制关联值，列序号和成员类型在打开读取器时解析一次
					var results = (ILazyCollection)CreateResults(slave.ElementType, _context, slave.Statement, _skip + 1, null, slave.GetParameters(_reader));
					object value = results;

					if(slave.Materialize)
						value = await results.MaterializeAsync(slave.Schema.Token.MemberType.IsArray, _cancellation).ConfigureAwait(false);

					slave.Schema.Token.SetValue(ref container, value);
				}
			}

			private static List<SlaveToken> GetSlaves(DataSelectContext context, SelectStatement statement, IDataReader reader)
			{
				if(!statement.HasSlaves)
					return null;

				List<SlaveToken> tokens = null;

				foreach(var slave in DataExecutorUtility.Unwrap(statement.Slaves))
				{
					if(slave is not SelectStatement selection || string.IsNullOrEmpty(selection.Alias))
						continue;

					var schema = context.Schema.Find(selection.Alias);

					if(schema?.Token.MemberType != null)
						(tokens ??= []).Add(new SlaveToken(selection, schema, reader));
				}

				return tokens;
			}
			#endregion

			#region 处置方法
			public ValueTask DisposeAsync() => this.DisposeAsync(null);
			private ValueTask DisposeAsync(Exception cause)
			{
				var reader = Interlocked.Exchange(ref _reader, null);
				return reader == null ? ValueTask.CompletedTask : DataSession.ReleaseReaderAsync(reader, _command, cause);
			}
			#endregion
		}
		#endregion
	}

	private sealed class SlaveToken
	{
		private readonly SchemaMember[] _path;
		private readonly List<(string Name, int Ordinal)> _parameters = [];

		public SlaveToken(SelectStatement statement, SchemaMember schema, IDataReader reader)
		{
			this.Statement = statement;
			this.Schema = schema;
			var type = schema.Token.MemberType;
			this.Materialize = typeof(IEnumerable).IsAssignableFrom(type);
			this.ElementType = Zongsoft.Common.TypeExtension.GetElementType(type);

			if(this.ElementType == null && Zongsoft.Common.TypeExtension.IsAssignableFrom(typeof(IAsyncEnumerable<>), type, out var matches))
				this.ElementType = matches[0].GetGenericArguments()[0];

			if(schema.Parent != null && !schema.Parent.Token.IsMultiple)
			{
				var path = new Stack<SchemaMember>();

				for(var member = schema.Parent; member != null; member = member.Parent)
					path.Push(member);

				_path = path.ToArray();
			}

			var prefix = "$" + statement.Alias + ":";

			for(int i = 0; i < reader.FieldCount; i++)
			{
				var name = reader.GetName(i);

				if(name.StartsWith(prefix, StringComparison.Ordinal))
					_parameters.Add((name[prefix.Length..], i));
			}
		}

		public SelectStatement Statement { get; }
		public SchemaMember Schema { get; }
		public Type ElementType { get; }
		public bool Materialize { get; }

		public object GetContainer(object model, int skip)
		{
			if(_path != null)
			{
				for(int i = skip; i < _path.Length && model != null; i++)
					model = _path[i].Token.GetValue(model);
			}

			return model;
		}

		public KeyValuePair<string, object>[] GetParameters(IDataReader reader)
		{
			var values = new KeyValuePair<string, object>[_parameters.Count];

			for(int i = 0; i < values.Length; i++)
				values[i] = new(_parameters[i].Name, reader.GetValue(_parameters[i].Ordinal));

			return values;
		}
	}
	#endregion
}
