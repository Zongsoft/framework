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

partial class DataAccessorBase
{
	#region 公共方法
	public ValueTask<int> InsertAsync<T>(T data, CancellationToken cancellation = default) => data == null ? ValueTask.FromResult(0) : this.InsertAsync(this.GetName<T>(), data, string.Empty, null, null, null, cancellation);
	public ValueTask<int> InsertAsync<T>(T data, DataInsertOptions options, CancellationToken cancellation = default) => data == null ? ValueTask.FromResult(0) : this.InsertAsync(this.GetName<T>(), data, string.Empty, options, null, null, cancellation);

	public ValueTask<int> InsertAsync<T>(T data, string schema, CancellationToken cancellation = default) => data == null ? ValueTask.FromResult(0) : this.InsertAsync(this.GetName<T>(), data, schema, null, null, null, cancellation);
	public ValueTask<int> InsertAsync<T>(T data, string schema, DataInsertOptions options, CancellationToken cancellation) => this.InsertAsync<T>(data, schema, options, default(Func<DataInsertContextBase, CancellationToken, ValueTask<bool>>), default(Func<DataInsertContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<int> InsertAsync<T>(T data, string schema, DataInsertOptions options, Func<DataInsertContextBase, CancellationToken, ValueTask<bool>> inserting, CancellationToken cancellation) => this.InsertAsync<T>(data, schema, options, inserting, default(Func<DataInsertContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<int> InsertAsync<T>(T data, string schema, DataInsertOptions options, Func<DataInsertContextBase, CancellationToken, ValueTask<bool>> inserting = null, Func<DataInsertContextBase, CancellationToken, ValueTask> inserted = null, CancellationToken cancellation = default) => data == null ? ValueTask.FromResult(0) : this.InsertAsync(this.GetName<T>(), data, schema, options, inserting, inserted, cancellation);

	public ValueTask<int> InsertAsync<T>(object data, CancellationToken cancellation = default) => data == null ? ValueTask.FromResult(0) : this.InsertAsync(this.GetName<T>(), data, string.Empty, null, null, null, cancellation);
	public ValueTask<int> InsertAsync<T>(object data, DataInsertOptions options, CancellationToken cancellation = default) => data == null ? ValueTask.FromResult(0) : this.InsertAsync(this.GetName<T>(), data, string.Empty, options, null, null, cancellation);

	public ValueTask<int> InsertAsync<T>(object data, string schema, CancellationToken cancellation = default) => data == null ? ValueTask.FromResult(0) : this.InsertAsync(this.GetName<T>(), data, schema, null, null, null, cancellation);
	public ValueTask<int> InsertAsync<T>(object data, string schema, DataInsertOptions options, CancellationToken cancellation) => this.InsertAsync<T>(data, schema, options, default(Func<DataInsertContextBase, CancellationToken, ValueTask<bool>>), default(Func<DataInsertContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<int> InsertAsync<T>(object data, string schema, DataInsertOptions options, Func<DataInsertContextBase, CancellationToken, ValueTask<bool>> inserting, CancellationToken cancellation) => this.InsertAsync<T>(data, schema, options, inserting, default(Func<DataInsertContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<int> InsertAsync<T>(object data, string schema, DataInsertOptions options, Func<DataInsertContextBase, CancellationToken, ValueTask<bool>> inserting = null, Func<DataInsertContextBase, CancellationToken, ValueTask> inserted = null, CancellationToken cancellation = default) => data == null ? ValueTask.FromResult(0) : this.InsertAsync(this.GetName<T>(), data, schema, options, inserting, inserted, cancellation);

	public ValueTask<int> InsertAsync(string name, object data, CancellationToken cancellation = default) => this.InsertAsync(name, data, string.Empty, null, null, null, cancellation);
	public ValueTask<int> InsertAsync(string name, object data, DataInsertOptions options, CancellationToken cancellation = default) => this.InsertAsync(name, data, string.Empty, options, null, null, cancellation);

	public ValueTask<int> InsertAsync(string name, object data, string schema, CancellationToken cancellation = default) => this.InsertAsync(name, data, schema, null, null, null, cancellation);
	public ValueTask<int> InsertAsync(string name, object data, string schema, DataInsertOptions options, CancellationToken cancellation) => this.InsertAsync(name, data, schema, options, default(Func<DataInsertContextBase, CancellationToken, ValueTask<bool>>), default(Func<DataInsertContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<int> InsertAsync(string name, object data, string schema, DataInsertOptions options, Func<DataInsertContextBase, CancellationToken, ValueTask<bool>> inserting, CancellationToken cancellation) => this.InsertAsync(name, data, schema, options, inserting, default(Func<DataInsertContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<int> InsertAsync(string name, object data, string schema, DataInsertOptions options, Func<DataInsertContextBase, CancellationToken, ValueTask<bool>> inserting = null, Func<DataInsertContextBase, CancellationToken, ValueTask> inserted = null, CancellationToken cancellation = default) => this.InsertAsync(name, data, this.Schema.Parse(name, schema, data.GetType()), options, inserting, inserted, cancellation);

	public ValueTask<int> InsertAsync(string name, object data, ISchema schema, DataInsertOptions options, CancellationToken cancellation) => this.InsertAsync(name, data, schema, options, default(Func<DataInsertContextBase, CancellationToken, ValueTask<bool>>), default(Func<DataInsertContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<int> InsertAsync(string name, object data, ISchema schema, DataInsertOptions options, Func<DataInsertContextBase, CancellationToken, ValueTask<bool>> inserting, CancellationToken cancellation) => this.InsertAsync(name, data, schema, options, inserting, default(Func<DataInsertContextBase, CancellationToken, ValueTask>), cancellation);
	public async ValueTask<int> InsertAsync(string name, object data, ISchema schema, DataInsertOptions options, Func<DataInsertContextBase, CancellationToken, ValueTask<bool>> inserting = null, Func<DataInsertContextBase, CancellationToken, ValueTask> inserted = null, CancellationToken cancellation = default)
	{
		//确实是否已处置
		this.EnsureDisposed();

		if(string.IsNullOrEmpty(name))
			throw new ArgumentNullException(nameof(name));

		if(data == null)
			return 0;

		//创建数据访问上下文对象
		using var context = this.CreateInsertContext(name, false, data, schema, options);

		bool interrupted;

		try
		{
			interrupted = (inserting != null && await inserting(context, cancellation)) || await this.OnInsertingAsync(context, cancellation);

			if(!interrupted)
				await this.OnFilteringAsync(context, cancellation);
		}
		catch(Exception cause)
		{
			await ReleaseAsync(context, cause);
			throw;
		}

		if(interrupted)
		{
			await ReleaseAsync(context);
			return context.Count;
		}

		//执行数据插入操作
		await this.OnInsertAsync(context, cancellation);

		//调用数据访问过滤器后事件
		await this.OnFilteredAsync(context, cancellation);

		//激发“Inserted”事件
		await this.OnInsertedAsync(context, cancellation);

		//处理数据访问操作后的回调
		if(inserted != null)
			await inserted(context, cancellation);

		var result = context.Count;

		//返回最终的结果
		return result;
	}

	public ValueTask<int> InsertManyAsync<T>(IEnumerable<T> items, CancellationToken cancellation = default) => items == null ? ValueTask.FromResult(0) : this.InsertManyAsync(this.GetName<T>(), items, string.Empty, null, null, null, cancellation);
	public ValueTask<int> InsertManyAsync<T>(IEnumerable<T> items, DataInsertOptions options, CancellationToken cancellation = default) => items == null ? ValueTask.FromResult(0) : this.InsertManyAsync(this.GetName<T>(), items, string.Empty, options, null, null, cancellation);

	public ValueTask<int> InsertManyAsync<T>(IEnumerable<T> items, string schema, CancellationToken cancellation = default) => items == null ? ValueTask.FromResult(0) : this.InsertManyAsync(this.GetName<T>(), items, schema, null, null, null, cancellation);
	public ValueTask<int> InsertManyAsync<T>(IEnumerable<T> items, string schema, DataInsertOptions options, CancellationToken cancellation) => this.InsertManyAsync<T>(items, schema, options, default(Func<DataInsertContextBase, CancellationToken, ValueTask<bool>>), default(Func<DataInsertContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<int> InsertManyAsync<T>(IEnumerable<T> items, string schema, DataInsertOptions options, Func<DataInsertContextBase, CancellationToken, ValueTask<bool>> inserting, CancellationToken cancellation) => this.InsertManyAsync<T>(items, schema, options, inserting, default(Func<DataInsertContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<int> InsertManyAsync<T>(IEnumerable<T> items, string schema, DataInsertOptions options, Func<DataInsertContextBase, CancellationToken, ValueTask<bool>> inserting = null, Func<DataInsertContextBase, CancellationToken, ValueTask> inserted = null, CancellationToken cancellation = default) => items == null ? ValueTask.FromResult(0) : this.InsertManyAsync(this.GetName<T>(), items, schema, options, inserting, inserted, cancellation);

	public ValueTask<int> InsertManyAsync<T>(IEnumerable items, CancellationToken cancellation = default) => items == null ? ValueTask.FromResult(0) : this.InsertManyAsync(this.GetName<T>(), items, string.Empty, null, null, null, cancellation);
	public ValueTask<int> InsertManyAsync<T>(IEnumerable items, DataInsertOptions options, CancellationToken cancellation = default) => items == null ? ValueTask.FromResult(0) : this.InsertManyAsync(this.GetName<T>(), items, string.Empty, options, null, null, cancellation);

	public ValueTask<int> InsertManyAsync<T>(IEnumerable items, string schema, CancellationToken cancellation = default) => items == null ? ValueTask.FromResult(0) : this.InsertManyAsync(this.GetName<T>(), items, schema, null, null, null, cancellation);
	public ValueTask<int> InsertManyAsync<T>(IEnumerable items, string schema, DataInsertOptions options, CancellationToken cancellation) => this.InsertManyAsync<T>(items, schema, options, default(Func<DataInsertContextBase, CancellationToken, ValueTask<bool>>), default(Func<DataInsertContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<int> InsertManyAsync<T>(IEnumerable items, string schema, DataInsertOptions options, Func<DataInsertContextBase, CancellationToken, ValueTask<bool>> inserting, CancellationToken cancellation) => this.InsertManyAsync<T>(items, schema, options, inserting, default(Func<DataInsertContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<int> InsertManyAsync<T>(IEnumerable items, string schema, DataInsertOptions options, Func<DataInsertContextBase, CancellationToken, ValueTask<bool>> inserting = null, Func<DataInsertContextBase, CancellationToken, ValueTask> inserted = null, CancellationToken cancellation = default) => items == null ? ValueTask.FromResult(0) : this.InsertManyAsync(this.GetName<T>(), items, schema, options, inserting, inserted, cancellation);

	public ValueTask<int> InsertManyAsync(string name, IEnumerable items, CancellationToken cancellation = default) => this.InsertManyAsync(name, items, string.Empty, null, null, null, cancellation);
	public ValueTask<int> InsertManyAsync(string name, IEnumerable items, DataInsertOptions options, CancellationToken cancellation = default) => this.InsertManyAsync(name, items, string.Empty, options, null, null, cancellation);

	public ValueTask<int> InsertManyAsync(string name, IEnumerable items, string schema, CancellationToken cancellation = default) => this.InsertManyAsync(name, items, schema, null, null, null, cancellation);
	public ValueTask<int> InsertManyAsync(string name, IEnumerable items, string schema, DataInsertOptions options, CancellationToken cancellation) => this.InsertManyAsync(name, items, schema, options, default(Func<DataInsertContextBase, CancellationToken, ValueTask<bool>>), default(Func<DataInsertContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<int> InsertManyAsync(string name, IEnumerable items, string schema, DataInsertOptions options, Func<DataInsertContextBase, CancellationToken, ValueTask<bool>> inserting, CancellationToken cancellation) => this.InsertManyAsync(name, items, schema, options, inserting, default(Func<DataInsertContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<int> InsertManyAsync(string name, IEnumerable items, string schema, DataInsertOptions options, Func<DataInsertContextBase, CancellationToken, ValueTask<bool>> inserting = null, Func<DataInsertContextBase, CancellationToken, ValueTask> inserted = null, CancellationToken cancellation = default) => this.InsertManyAsync(name, items, this.Schema.Parse(name, schema, Common.TypeExtension.GetElementType(items.GetType())), options, inserting, inserted, cancellation);

	public ValueTask<int> InsertManyAsync(string name, IEnumerable items, ISchema schema, DataInsertOptions options, CancellationToken cancellation) => this.InsertManyAsync(name, items, schema, options, default(Func<DataInsertContextBase, CancellationToken, ValueTask<bool>>), default(Func<DataInsertContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<int> InsertManyAsync(string name, IEnumerable items, ISchema schema, DataInsertOptions options, Func<DataInsertContextBase, CancellationToken, ValueTask<bool>> inserting, CancellationToken cancellation) => this.InsertManyAsync(name, items, schema, options, inserting, default(Func<DataInsertContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<int> InsertManyAsync(string name, IEnumerable items, ISchema schema, DataInsertOptions options, Func<DataInsertContextBase, CancellationToken, ValueTask<bool>> inserting = null, Func<DataInsertContextBase, CancellationToken, ValueTask> inserted = null, CancellationToken cancellation = default) => this.InsertManyCoreAsync(name, items, schema, options, inserting, inserted, cancellation);

	public ValueTask<int> InsertManyAsync<T>(IAsyncEnumerable<T> items, CancellationToken cancellation = default) => items == null ? ValueTask.FromResult(0) : this.InsertManyAsync(this.GetName<T>(), items, string.Empty, null, null, null, cancellation);
	public ValueTask<int> InsertManyAsync<T>(IAsyncEnumerable<T> items, DataInsertOptions options, CancellationToken cancellation = default) => items == null ? ValueTask.FromResult(0) : this.InsertManyAsync(this.GetName<T>(), items, string.Empty, options, null, null, cancellation);

	public ValueTask<int> InsertManyAsync<T>(IAsyncEnumerable<T> items, string schema, CancellationToken cancellation = default) => items == null ? ValueTask.FromResult(0) : this.InsertManyAsync(this.GetName<T>(), items, schema, null, null, null, cancellation);
	public ValueTask<int> InsertManyAsync<T>(IAsyncEnumerable<T> items, string schema, DataInsertOptions options, CancellationToken cancellation) => this.InsertManyAsync<T>(items, schema, options, default(Func<DataInsertContextBase, CancellationToken, ValueTask<bool>>), default(Func<DataInsertContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<int> InsertManyAsync<T>(IAsyncEnumerable<T> items, string schema, DataInsertOptions options, Func<DataInsertContextBase, CancellationToken, ValueTask<bool>> inserting, CancellationToken cancellation) => this.InsertManyAsync<T>(items, schema, options, inserting, default(Func<DataInsertContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<int> InsertManyAsync<T>(IAsyncEnumerable<T> items, string schema, DataInsertOptions options, Func<DataInsertContextBase, CancellationToken, ValueTask<bool>> inserting = null, Func<DataInsertContextBase, CancellationToken, ValueTask> inserted = null, CancellationToken cancellation = default) => items == null ? ValueTask.FromResult(0) : this.InsertManyAsync(this.GetName<T>(), items, schema, options, inserting, inserted, cancellation);

	public ValueTask<int> InsertManyAsync<T>(string name, IAsyncEnumerable<T> items, CancellationToken cancellation = default) => this.InsertManyAsync<T>(name, items, string.Empty, null, null, null, cancellation);
	public ValueTask<int> InsertManyAsync<T>(string name, IAsyncEnumerable<T> items, DataInsertOptions options, CancellationToken cancellation = default) => this.InsertManyAsync<T>(name, items, string.Empty, options, null, null, cancellation);

	public ValueTask<int> InsertManyAsync<T>(string name, IAsyncEnumerable<T> items, string schema, CancellationToken cancellation = default) => this.InsertManyAsync<T>(name, items, schema, null, null, null, cancellation);
	public ValueTask<int> InsertManyAsync<T>(string name, IAsyncEnumerable<T> items, string schema, DataInsertOptions options, CancellationToken cancellation) => this.InsertManyAsync<T>(name, items, schema, options, default(Func<DataInsertContextBase, CancellationToken, ValueTask<bool>>), default(Func<DataInsertContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<int> InsertManyAsync<T>(string name, IAsyncEnumerable<T> items, string schema, DataInsertOptions options, Func<DataInsertContextBase, CancellationToken, ValueTask<bool>> inserting, CancellationToken cancellation) => this.InsertManyAsync<T>(name, items, schema, options, inserting, default(Func<DataInsertContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<int> InsertManyAsync<T>(string name, IAsyncEnumerable<T> items, string schema, DataInsertOptions options, Func<DataInsertContextBase, CancellationToken, ValueTask<bool>> inserting = null, Func<DataInsertContextBase, CancellationToken, ValueTask> inserted = null, CancellationToken cancellation = default) => this.InsertManyAsync<T>(name, items, this.Schema.Parse(name, schema, typeof(T)), options, inserting, inserted, cancellation);

	public ValueTask<int> InsertManyAsync<T>(string name, IAsyncEnumerable<T> items, ISchema schema, DataInsertOptions options, CancellationToken cancellation) => this.InsertManyAsync<T>(name, items, schema, options, default(Func<DataInsertContextBase, CancellationToken, ValueTask<bool>>), default(Func<DataInsertContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<int> InsertManyAsync<T>(string name, IAsyncEnumerable<T> items, ISchema schema, DataInsertOptions options, Func<DataInsertContextBase, CancellationToken, ValueTask<bool>> inserting, CancellationToken cancellation) => this.InsertManyAsync<T>(name, items, schema, options, inserting, default(Func<DataInsertContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<int> InsertManyAsync<T>(string name, IAsyncEnumerable<T> items, ISchema schema, DataInsertOptions options, Func<DataInsertContextBase, CancellationToken, ValueTask<bool>> inserting = null, Func<DataInsertContextBase, CancellationToken, ValueTask> inserted = null, CancellationToken cancellation = default) => this.InsertManyCoreAsync(name, items, schema, options, inserting, inserted, cancellation);
	#endregion

	#region 保护方法
	protected abstract ValueTask OnInsertAsync(DataInsertContextBase context, CancellationToken cancellation);
	#endregion

	#region 私有方法
	private async ValueTask<int> InsertManyCoreAsync(string name, object items, ISchema schema, DataInsertOptions options, Func<DataInsertContextBase, CancellationToken, ValueTask<bool>> inserting = null, Func<DataInsertContextBase, CancellationToken, ValueTask> inserted = null, CancellationToken cancellation = default)
	{
		//确实是否已处置
		this.EnsureDisposed();

		if(string.IsNullOrEmpty(name))
			throw new ArgumentNullException(nameof(name));

		if(items == null)
			return 0;

		//创建数据访问上下文对象
		using var context = this.CreateInsertContext(name, true, items, schema, options);

		bool interrupted;

		try
		{
			interrupted = (inserting != null && await inserting(context, cancellation)) || await this.OnInsertingAsync(context, cancellation);

			if(!interrupted)
				await this.OnFilteringAsync(context, cancellation);
		}
		catch(Exception cause)
		{
			await ReleaseAsync(context, cause);
			throw;
		}

		if(interrupted)
		{
			await ReleaseAsync(context);
			return context.Count;
		}

		//执行数据插入操作
		await this.OnInsertAsync(context, cancellation);

		//调用数据访问过滤器后事件
		await this.OnFilteredAsync(context, cancellation);

		//激发“Inserted”事件
		await this.OnInsertedAsync(context, cancellation);

		//处理数据访问操作后的回调
		if(inserted != null)
			await inserted(context, cancellation);

		var result = context.Count;

		//返回最终的结果
		return result;
	}
	#endregion
}
