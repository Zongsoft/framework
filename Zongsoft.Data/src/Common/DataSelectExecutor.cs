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
		var command = context.Session.Build(context, statement);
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
		var command = context.Session.Build(context, statement);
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

		private async ValueTask<LazyIterator> OpenAsync(CancellationToken cancellation)
		{
			var command = _context.Session.Build(_context, _statement);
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
				using var scope = new DataSession.Reading(reader);

				//如果启用了分页，则先获取分页信息
				if(_paging != null && _paging.IsPaged())
				{
					//首先执行分页查询
					if(await scope.ReadAsync(cancellation).ConfigureAwait(false))
						_paging.Total = (long)Convert.ChangeType(reader.GetValue(0), typeof(long));

					//将读取器移到数据查询
					await scope.NextResultAsync(cancellation).ConfigureAwait(false);

					//激发分页完成事件
					var handlers = this.Paginated;
					if(handlers != null)
					{
						var args = new PagingEventArgs(_context.Name, _paging);
						foreach(Func<object, PagingEventArgs, CancellationToken, ValueTask> handler in handlers.GetInvocationList())
							await handler(this, args, cancellation).ConfigureAwait(false);
					}
				}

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
			private readonly SelectStatement _statement;
			private readonly CancellationToken _cancellation;
			private readonly IDictionary<string, SlaveToken> _slaves;
			#endregion

			#region 构造函数
			public LazyIterator(DataSelectContext context, SelectStatement statement, DbCommand command, DbDataReader reader, int skip, CancellationToken cancellation = default)
			{
				var entity = context.Entity;

				if(!string.IsNullOrEmpty(statement.Alias))
				{
					var complex = (IDataEntityComplexProperty)context.Entity.Find(statement.Alias);

					if(complex.ForeignProperty == null || complex.ForeignProperty.IsSimplex)
						entity = complex.Foreign;
					else
						entity = ((IDataEntityComplexProperty)complex.ForeignProperty).Foreign;
				}

				_context = context;
				_statement = statement;
				_command = command;
				_reader = reader;
				_skip = skip;
				_cancellation = cancellation;
				_slaves = GetSlaves(_context, _statement, _reader);

				if(Zongsoft.Common.TypeExtension.IsNullable(typeof(T), out var underlyingType))
					_populator = DataEnvironment.Populators.GetPopulator(context.Source.Driver, underlyingType, _reader, entity);
				else
					_populator = DataEnvironment.Populators.GetPopulator(context.Source.Driver, typeof(T), _reader, entity);
			}
			#endregion

			#region 公共成员
			public T Current => _current;

			public ValueTask<bool> MoveNextAsync() => this.ReadAsync(null);

			// 流式枚举一次只取一行，集合成员在同一保护范围内读完，均不把保护带到调用方。
			[System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder<>))]
			public async ValueTask<bool> ReadAsync(List<T> items)
			{
				var reader = _reader;

				if(reader == null)
					return false;

				try
				{
					using var scope = new DataSession.Reading(reader);

					while(true)
					{
						_cancellation.ThrowIfCancellationRequested();

						if(!await scope.ReadAsync(_cancellation).ConfigureAwait(false))
							break;

						var model = _populator.Populate<T>(reader);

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
				foreach(var slave in DataExecutorUtility.Unwrap(_statement.Slaves))
				{
					if(slave is SelectStatement selection && _slaves.TryGetValue(selection.Alias, out var token))
					{
						if(token.Schema.Token.MemberType == null)
							continue;

						object container = GetCurrentContainer(model, token, _skip);

						if(container == null)
							continue;

						//先保存父记录的关联参数，子结果可在父读取器前进后再枚举。
						var parameters = new List<KeyValuePair<string, object>>();
						foreach(var parameter in token.Parameters)
							parameters.Add(new(parameter.Name, _reader.GetValue(parameter.Ordinal)));

						var memberType = token.Schema.Token.MemberType;
						var elementType = Zongsoft.Common.TypeExtension.GetElementType(memberType);

						if(elementType == null)
						{
							Zongsoft.Common.TypeExtension.IsAssignableFrom(typeof(IAsyncEnumerable<>), memberType, type =>
							{
								elementType = type.GetGenericArguments()[0];
								return true;
							});
						}

						var results = (ILazyCollection)CreateResults(elementType, _context, selection, _skip + 1, null, parameters.ToArray());
						object value = results;

						//集合成员必须异步物化，避免在异步查询路径中同步读取数据库
						if(typeof(IEnumerable).IsAssignableFrom(token.Schema.Token.MemberType))
							value = await results.MaterializeAsync(token.Schema.Token.MemberType.IsArray, _cancellation).ConfigureAwait(false);

						token.Schema.Token.SetValue(ref container, value);
					}
				}
			}

			private static object GetCurrentContainer(object model, SlaveToken token, int skipCount)
			{
				if(token.Schema.Parent == null || token.Schema.Parent.Token.IsMultiple)
					return model;

				var stack = new Stack<SchemaMember>();
				var member = token.Schema.Parent;
				var container = model;

				while(member != null)
				{
					stack.Push(member);
					member = member.Parent;
				}

				int skipped = 0;

				while(stack.TryPop(out member))
				{
					if(skipped++ < skipCount)
						continue;

					container = member.Token.GetValue(container);

					if(container == null)
						return null;
				}

				return container;
			}

			private static Dictionary<string, SlaveToken> GetSlaves(DataSelectContext context, IStatementBase statement, IDataReader reader)
			{
				if(statement.HasSlaves)
				{
					var tokens = new Dictionary<string, SlaveToken>(statement.Slaves.Count);

					foreach(var slave in DataExecutorUtility.Unwrap(statement.Slaves))
					{
						if(slave is SelectStatementBase selection && !string.IsNullOrEmpty(selection.Alias))
						{
							var schema = context.Schema.Find(selection.Alias);

							if(schema != null)
								tokens.Add(selection.Alias, new SlaveToken(schema, GetParameters(reader, selection.Alias)));
						}
					}

					if(tokens.Count > 0)
						return tokens;
				}

				return null;

				static IEnumerable<ParameterToken> GetParameters(IDataReader reader, string path)
				{
					if(string.IsNullOrEmpty(path))
						yield break;

					for(int i = 0; i < reader.FieldCount; i++)
					{
						var name = reader.GetName(i);

						if(name.StartsWith("$" + path + ":"))
							yield return new ParameterToken(name.Substring(path.Length + 2), i);
					}
				}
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

	private readonly struct SlaveToken(SchemaMember schema, IEnumerable<DataSelectExecutor.ParameterToken> parameters)
	{
		public readonly SchemaMember Schema = schema;
		public readonly IEnumerable<ParameterToken> Parameters = parameters;
	}

	private readonly struct ParameterToken(string name, int ordinal)
	{
		public readonly string Name = name;
		public readonly int Ordinal = ordinal;
	}
	#endregion
}
