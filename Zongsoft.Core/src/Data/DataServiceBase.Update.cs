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
using System.Threading.Tasks;
using System.Collections;
using System.Collections.Generic;

namespace Zongsoft.Data;

partial class DataServiceBase<TModel>
{
	#region 公共方法
	public ValueTask<int> UpdateAsync(string key, object data, CancellationToken cancellation) => this.UpdateAsync(key, data, default(DataUpdateOptions), cancellation);
	public ValueTask<int> UpdateAsync(string key, object data, DataUpdateOptions options = null, CancellationToken cancellation = default) => this.UpdateAsync(key, data, null, options, cancellation);

	public ValueTask<int> UpdateAsync(string key, object data, string schema, CancellationToken cancellation) => this.UpdateAsync(key, data, schema, default(DataUpdateOptions), cancellation);
	public ValueTask<int> UpdateAsync(string key, object data, string schema, DataUpdateOptions options = null, CancellationToken cancellation = default) => this.UpdateAsync(data, this.ConvertKey(DataServiceMethod.Update(), key, options, out _), schema, options, cancellation);

	public ValueTask<int> UpdateManyAsync(string key, IEnumerable items, CancellationToken cancellation) => this.UpdateManyAsync(key, items, null, null, cancellation);
	public ValueTask<int> UpdateManyAsync(string key, IEnumerable items, DataUpdateOptions options = null, CancellationToken cancellation = default) => this.UpdateManyAsync(key, items, null, options, cancellation);

	public ValueTask<int> UpdateManyAsync(string key, IEnumerable items, string schema, CancellationToken cancellation) => this.UpdateManyAsync(key, items, schema, null, cancellation);
	public ValueTask<int> UpdateManyAsync(string key, IEnumerable items, string schema, DataUpdateOptions options = null, CancellationToken cancellation = default) =>
		this.UpdateManyAsync(key, items == null ? null : Collections.Enumerable.EnumerateAsync<object>(items), schema, options, cancellation);

	public ValueTask<int> UpdateAsync<TKey1>(TKey1 key1, object data, CancellationToken cancellation) where TKey1 : IEquatable<TKey1> => this.UpdateAsync<TKey1>(key1, data, default(DataUpdateOptions), cancellation);
	public ValueTask<int> UpdateAsync<TKey1>(TKey1 key1, object data, DataUpdateOptions options = null, CancellationToken cancellation = default)
		where TKey1 : IEquatable<TKey1> => this.UpdateAsync(key1, null, data, options, cancellation);

	public ValueTask<int> UpdateAsync<TKey1>(TKey1 key1, string schema, object data, CancellationToken cancellation) where TKey1 : IEquatable<TKey1> => this.UpdateAsync<TKey1>(key1, schema, data, default(DataUpdateOptions), cancellation);
	public ValueTask<int> UpdateAsync<TKey1>(TKey1 key1, string schema, object data, DataUpdateOptions options = null, CancellationToken cancellation = default)
		where TKey1 : IEquatable<TKey1> => this.UpdateAsync(data, this.ConvertKey(DataServiceMethod.Update(), key1, options, out _), schema, options, cancellation);

	public ValueTask<int> UpdateAsync<TKey1, TKey2>(TKey1 key1, TKey2 key2, object data, CancellationToken cancellation) where TKey1 : IEquatable<TKey1>
		where TKey2 : IEquatable<TKey2> => this.UpdateAsync<TKey1, TKey2>(key1, key2, data, default(DataUpdateOptions), cancellation);
	public ValueTask<int> UpdateAsync<TKey1, TKey2>(TKey1 key1, TKey2 key2, object data, DataUpdateOptions options = null, CancellationToken cancellation = default)
		where TKey1 : IEquatable<TKey1>
		where TKey2 : IEquatable<TKey2> => this.UpdateAsync(key1, key2, null, data, options, cancellation);

	public ValueTask<int> UpdateAsync<TKey1, TKey2>(TKey1 key1, TKey2 key2, string schema, object data, CancellationToken cancellation) where TKey1 : IEquatable<TKey1>
		where TKey2 : IEquatable<TKey2> => this.UpdateAsync<TKey1, TKey2>(key1, key2, schema, data, default(DataUpdateOptions), cancellation);
	public ValueTask<int> UpdateAsync<TKey1, TKey2>(TKey1 key1, TKey2 key2, string schema, object data, DataUpdateOptions options = null, CancellationToken cancellation = default)
		where TKey1 : IEquatable<TKey1>
		where TKey2 : IEquatable<TKey2> => this.UpdateAsync(data, this.ConvertKey(DataServiceMethod.Update(), key1, key2, options, out _), schema, options, cancellation);

	public ValueTask<int> UpdateAsync<TKey1, TKey2, TKey3>(TKey1 key1, TKey2 key2, TKey3 key3, object data, CancellationToken cancellation) where TKey1 : IEquatable<TKey1>
		where TKey2 : IEquatable<TKey2>
		where TKey3 : IEquatable<TKey3> => this.UpdateAsync<TKey1, TKey2, TKey3>(key1, key2, key3, data, default(DataUpdateOptions), cancellation);
	public ValueTask<int> UpdateAsync<TKey1, TKey2, TKey3>(TKey1 key1, TKey2 key2, TKey3 key3, object data, DataUpdateOptions options = null, CancellationToken cancellation = default)
		where TKey1 : IEquatable<TKey1>
		where TKey2 : IEquatable<TKey2>
		where TKey3 : IEquatable<TKey3> => this.UpdateAsync(key1, key2, key3, null, data, options, cancellation);

	public ValueTask<int> UpdateAsync<TKey1, TKey2, TKey3>(TKey1 key1, TKey2 key2, TKey3 key3, string schema, object data, CancellationToken cancellation) where TKey1 : IEquatable<TKey1>
		where TKey2 : IEquatable<TKey2>
		where TKey3 : IEquatable<TKey3> => this.UpdateAsync<TKey1, TKey2, TKey3>(key1, key2, key3, schema, data, default(DataUpdateOptions), cancellation);
	public ValueTask<int> UpdateAsync<TKey1, TKey2, TKey3>(TKey1 key1, TKey2 key2, TKey3 key3, string schema, object data, DataUpdateOptions options = null, CancellationToken cancellation = default)
		where TKey1 : IEquatable<TKey1>
		where TKey2 : IEquatable<TKey2>
		where TKey3 : IEquatable<TKey3> => this.UpdateAsync(data, this.ConvertKey(DataServiceMethod.Update(), key1, key2, key3, options, out _), schema, options, cancellation);

	public ValueTask<int> UpdateAsync<TKey1, TKey2, TKey3, TKey4>(TKey1 key1, TKey2 key2, TKey3 key3, TKey4 key4, object data, CancellationToken cancellation) where TKey1 : IEquatable<TKey1>
		where TKey2 : IEquatable<TKey2>
		where TKey3 : IEquatable<TKey3>
		where TKey4 : IEquatable<TKey4> => this.UpdateAsync<TKey1, TKey2, TKey3, TKey4>(key1, key2, key3, key4, data, default(DataUpdateOptions), cancellation);
	public ValueTask<int> UpdateAsync<TKey1, TKey2, TKey3, TKey4>(TKey1 key1, TKey2 key2, TKey3 key3, TKey4 key4, object data, DataUpdateOptions options = null, CancellationToken cancellation = default)
		where TKey1 : IEquatable<TKey1>
		where TKey2 : IEquatable<TKey2>
		where TKey3 : IEquatable<TKey3>
		where TKey4 : IEquatable<TKey4> => this.UpdateAsync(key1, key2, key3, key4, null, data, options, cancellation);

	public ValueTask<int> UpdateAsync<TKey1, TKey2, TKey3, TKey4>(TKey1 key1, TKey2 key2, TKey3 key3, TKey4 key4, string schema, object data, CancellationToken cancellation) where TKey1 : IEquatable<TKey1>
		where TKey2 : IEquatable<TKey2>
		where TKey3 : IEquatable<TKey3>
		where TKey4 : IEquatable<TKey4> => this.UpdateAsync<TKey1, TKey2, TKey3, TKey4>(key1, key2, key3, key4, schema, data, default(DataUpdateOptions), cancellation);
	public ValueTask<int> UpdateAsync<TKey1, TKey2, TKey3, TKey4>(TKey1 key1, TKey2 key2, TKey3 key3, TKey4 key4, string schema, object data, DataUpdateOptions options = null, CancellationToken cancellation = default)
		where TKey1 : IEquatable<TKey1>
		where TKey2 : IEquatable<TKey2>
		where TKey3 : IEquatable<TKey3>
		where TKey4 : IEquatable<TKey4> => this.UpdateAsync(data, this.ConvertKey(DataServiceMethod.Update(), key1, key2, key3, key4, options, out _), schema, options, cancellation);

	public ValueTask<int> UpdateAsync<TKey1, TKey2, TKey3, TKey4, TKey5>(TKey1 key1, TKey2 key2, TKey3 key3, TKey4 key4, TKey5 key5, object data, CancellationToken cancellation) where TKey1 : IEquatable<TKey1>
		where TKey2 : IEquatable<TKey2>
		where TKey3 : IEquatable<TKey3>
		where TKey4 : IEquatable<TKey4>
		where TKey5 : IEquatable<TKey5> => this.UpdateAsync<TKey1, TKey2, TKey3, TKey4, TKey5>(key1, key2, key3, key4, key5, data, default(DataUpdateOptions), cancellation);
	public ValueTask<int> UpdateAsync<TKey1, TKey2, TKey3, TKey4, TKey5>(TKey1 key1, TKey2 key2, TKey3 key3, TKey4 key4, TKey5 key5, object data, DataUpdateOptions options = null, CancellationToken cancellation = default)
		where TKey1 : IEquatable<TKey1>
		where TKey2 : IEquatable<TKey2>
		where TKey3 : IEquatable<TKey3>
		where TKey4 : IEquatable<TKey4>
		where TKey5 : IEquatable<TKey5> => this.UpdateAsync(key1, key2, key3, key4, key5, null, data, options, cancellation);

	public ValueTask<int> UpdateAsync<TKey1, TKey2, TKey3, TKey4, TKey5>(TKey1 key1, TKey2 key2, TKey3 key3, TKey4 key4, TKey5 key5, string schema, object data, CancellationToken cancellation) where TKey1 : IEquatable<TKey1>
		where TKey2 : IEquatable<TKey2>
		where TKey3 : IEquatable<TKey3>
		where TKey4 : IEquatable<TKey4>
		where TKey5 : IEquatable<TKey5> => this.UpdateAsync<TKey1, TKey2, TKey3, TKey4, TKey5>(key1, key2, key3, key4, key5, schema, data, default(DataUpdateOptions), cancellation);
	public ValueTask<int> UpdateAsync<TKey1, TKey2, TKey3, TKey4, TKey5>(TKey1 key1, TKey2 key2, TKey3 key3, TKey4 key4, TKey5 key5, string schema, object data, DataUpdateOptions options = null, CancellationToken cancellation = default)
		where TKey1 : IEquatable<TKey1>
		where TKey2 : IEquatable<TKey2>
		where TKey3 : IEquatable<TKey3>
		where TKey4 : IEquatable<TKey4>
		where TKey5 : IEquatable<TKey5> => this.UpdateAsync(data, this.ConvertKey(DataServiceMethod.Update(), key1, key2, key3, key4, key5, options, out _), schema, options, cancellation);

	public ValueTask<int> UpdateAsync(object data, CancellationToken cancellation) => this.UpdateAsync(data, default(DataUpdateOptions), cancellation);
	public ValueTask<int> UpdateAsync(object data, DataUpdateOptions options = null, CancellationToken cancellation = default) => this.UpdateAsync(data, (ICondition)null, string.Empty, options, cancellation);
	public ValueTask<int> UpdateAsync(object data, ICondition criteria, CancellationToken cancellation) => this.UpdateAsync(data, criteria, default(DataUpdateOptions), cancellation);
	public ValueTask<int> UpdateAsync(object data, ICondition criteria, DataUpdateOptions options = null, CancellationToken cancellation = default) => this.UpdateAsync(data, criteria, string.Empty, options, cancellation);

	public ValueTask<int> UpdateAsync(object data, string schema, CancellationToken cancellation) => this.UpdateAsync(data, schema, default(DataUpdateOptions), cancellation);
	public ValueTask<int> UpdateAsync(object data, string schema, DataUpdateOptions options = null, CancellationToken cancellation = default) => this.UpdateAsync(data, (ICondition)null, schema, options, cancellation);
	public ValueTask<int> UpdateAsync(object data, ICondition criteria, string schema, CancellationToken cancellation) => this.UpdateAsync(data, criteria, schema, default(DataUpdateOptions), cancellation);
	public async ValueTask<int> UpdateAsync(object data, ICondition criteria, string schema, DataUpdateOptions options = null, CancellationToken cancellation = default)
	{
		//确认是否可以执行该操作
		this.EnsureUpdate(options);

		if(data == null)
			return 0;

		//构建数据操作的选项对象
		if(options == null)
			options = new DataUpdateOptions();

		//进行授权验证
		await this.AuthorizeAsync(DataServiceMethod.Update(), options, cancellation);

		//将当前更新数据对象转换成数据字典
		var dictionary = DataDictionary.GetDictionary<TModel>(data);

		//只从条件中可以确定的等值常量回填主键
		if(criteria != null)
		{
			//获取当前数据服务的实体主键集
			var keys = this.DataAccess.Mapping.Entities[this.Name].Key;

			if(keys != null && keys.Length > 0)
			{
				foreach(var key in keys)
				{
					if(criteria.TryGetValue(key.Name, out var value))
						dictionary.TrySetValue(key.Name, value);
				}
			}
		}

		//修整过滤条件
		criteria = await this.OnValidateAsync(DataServiceMethod.Update(), criteria ?? this.GetUpdateKey(dictionary), options, cancellation);

		//解析数据模式表达式
		var schematic = this.GetSchema(schema, data.GetType());

		//验证待更新的数据
		await this.OnValidateAsync(DataServiceMethod.Update(), schematic, dictionary, options, cancellation);

		//如果缺少必须的更新条件则抛出异常
		if(criteria == null)
		{
			//再次从数据中获取主键条件
			criteria = this.GetUpdateKey(dictionary);

			if(criteria == null)
				throw new DataOperationException(string.Format(Properties.Resources.DataService_UpdateRequiresCriteria_Message, this.Name));
		}

		//执行更新操作
		return await this.OnUpdateAsync(dictionary, criteria, schematic, options, cancellation);
	}

	public ValueTask<int> UpdateAsync(object data, Data.Condition criteria, CancellationToken cancellation) => this.UpdateAsync(data, criteria, default(DataUpdateOptions), cancellation);
	public ValueTask<int> UpdateAsync(object data, Data.Condition criteria, DataUpdateOptions options = null, CancellationToken cancellation = default) => this.UpdateAsync(data, (ICondition)criteria, options, cancellation);

	public ValueTask<int> UpdateAsync(object data, Data.Condition criteria, string schema, CancellationToken cancellation) => this.UpdateAsync(data, criteria, schema, default(DataUpdateOptions), cancellation);
	public ValueTask<int> UpdateAsync(object data, Data.Condition criteria, string schema, DataUpdateOptions options = null, CancellationToken cancellation = default) => this.UpdateAsync(data, (ICondition)criteria, schema, options, cancellation);

	public ValueTask<int> UpdateAsync(object data, ConditionCollection criteria, CancellationToken cancellation) => this.UpdateAsync(data, criteria, default(DataUpdateOptions), cancellation);
	public ValueTask<int> UpdateAsync(object data, ConditionCollection criteria, DataUpdateOptions options = null, CancellationToken cancellation = default) => this.UpdateAsync(data, (ICondition)criteria, options, cancellation);

	public ValueTask<int> UpdateAsync(object data, ConditionCollection criteria, string schema, CancellationToken cancellation) => this.UpdateAsync(data, criteria, schema, default(DataUpdateOptions), cancellation);
	public ValueTask<int> UpdateAsync(object data, ConditionCollection criteria, string schema, DataUpdateOptions options = null, CancellationToken cancellation = default) => this.UpdateAsync(data, (ICondition)criteria, schema, options, cancellation);

	public ValueTask<int> UpdateManyAsync<T>(string key, IAsyncEnumerable<T> items, CancellationToken cancellation) => this.UpdateManyAsync<T>(key, items, null, null, cancellation);
	public ValueTask<int> UpdateManyAsync<T>(string key, IAsyncEnumerable<T> items, DataUpdateOptions options = null, CancellationToken cancellation = default) => this.UpdateManyAsync<T>(key, items, null, options, cancellation);

	public ValueTask<int> UpdateManyAsync<T>(string key, IAsyncEnumerable<T> items, string schema, CancellationToken cancellation) => this.UpdateManyAsync<T>(key, items, schema, null, cancellation);
	public async ValueTask<int> UpdateManyAsync<T>(string key, IAsyncEnumerable<T> items, string schema, DataUpdateOptions options = null, CancellationToken cancellation = default)
	{
		if(items == null)
			return 0;

		//确认是否可以执行该操作
		this.EnsureUpdate(options);

		await using var transaction = new Transaction();

		try
		{
			var count = await this.UpdateItemsAsync(key, items, schema, options, cancellation);
			await transaction.CommitAsync(cancellation);
			return count;
		}
		catch(Exception exception) when(!transaction.Context.IsCompletionRequested)
		{
			await transaction.RollbackAsync(exception);
			throw;
		}
	}
	#endregion

	#region 保护方法
	protected virtual ValueTask<int> OnUpdateAsync(IDataDictionary<TModel> data, ICondition criteria, ISchema schema, DataUpdateOptions options, CancellationToken cancellation)
	{
		if(data == null || data.Data == null || !data.HasChanges())
			return ValueTask.FromResult(0);

		return this.DataAccess.UpdateAsync(this.Name, data, criteria, schema, options, this.OnUpdatingAsync, this.OnUpdatedAsync, cancellation);
	}
	#endregion

	#region 私有方法
	private async ValueTask<int> UpdateItemsAsync<T>(string key, IAsyncEnumerable<T> items, string schema, DataUpdateOptions options, CancellationToken cancellation)
	{
		var count = 0;
		var input = items.GetAsyncEnumerator(cancellation);

		try
		{
			while(await input.MoveNextAsync())
			{
				if(input.Current is not object item)
					continue;

				var dictionary = DataDictionary.GetDictionary<TModel>(item);
				this.OnModel(key, dictionary, options);
				count += await this.UpdateAsync(dictionary.Data, schema, options, cancellation);
			}
		}
		catch(Exception exception)
		{
			// 同时保留更新和释放输入的故障，避免释放异常覆盖原始异常。
			try { await input.DisposeAsync(); }
			catch(Exception cleanup) when(!ReferenceEquals(exception, cleanup))
			{
				throw new AggregateException(exception, cleanup);
			}

			throw;
		}

		await input.DisposeAsync();
		return count;
	}
	#endregion
}
