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
using System.Collections;
using System.Collections.Generic;

using Zongsoft.Collections;

namespace Zongsoft.Data;

public static partial class DataAccessExtension
{
	#region 递增方法
	public static ValueTask<long> IncreaseAsync<T>(this IDataAccess accessor, string member, ICondition criteria, CancellationToken cancellation) => IncreaseAsync<T>(accessor, member, criteria, 1, null, cancellation);
	public static ValueTask<long> IncreaseAsync<T>(this IDataAccess accessor, string member, ICondition criteria, DataUpdateOptions options = null, CancellationToken cancellation = default) => IncreaseAsync<T>(accessor, member, criteria, 1, options, cancellation);

	public static ValueTask<long> IncreaseAsync<T>(this IDataAccess accessor, string member, ICondition criteria, int interval, CancellationToken cancellation) => IncreaseAsync<T>(accessor, member, criteria, interval, null, cancellation);
	public static ValueTask<long> IncreaseAsync<T>(this IDataAccess accessor, string member, ICondition criteria, int interval, DataUpdateOptions options = null, CancellationToken cancellation = default) => IncreaseAsync(accessor, Model.Naming.Get<T>(), member, criteria, interval, options, cancellation);

	public static ValueTask<long> IncreaseAsync(this IDataAccess accessor, string name, string member, ICondition criteria, CancellationToken cancellation) => IncreaseAsync(accessor, name, member, criteria, 1, null, cancellation);
	public static ValueTask<long> IncreaseAsync(this IDataAccess accessor, string name, string member, ICondition criteria, DataUpdateOptions options = null, CancellationToken cancellation = default) => IncreaseAsync(accessor, name, member, criteria, 1, options, cancellation);

	public static ValueTask<long> IncreaseAsync(this IDataAccess accessor, string name, string member, ICondition criteria, int interval, CancellationToken cancellation) => IncreaseAsync(accessor, name, member, criteria, interval, null, cancellation);
	public static async ValueTask<long> IncreaseAsync(this IDataAccess accessor, string name, string member, ICondition criteria, int interval, DataUpdateOptions options = null, CancellationToken cancellation = default)
	{
		if(options == null)
			options = DataUpdateOptions.Return(ReturningKind.Newer, member);
		else
			options.Returning.Columns.Append(member, ReturningKind.Newer);

		var field = (interval > 0 ? Operand.Field(member) + interval : Operand.Field(member) - (-interval));

		if(await accessor.UpdateAsync(name, new Dictionary<string, object>([new KeyValuePair<string, object>(member, field)]), criteria, options, cancellation) > 0)
		{
			if(options.HasReturning(out var returning) && returning.Rows.Count > 0)
				return returning.Rows[0].TryGetValue(member, ReturningKind.Newer, out var value) ? Zongsoft.Common.Convert.ConvertValue<long>(value) : 0L;
			else
				return await accessor.SelectAsync<long>(name, criteria, member, cancellation).FirstOrDefault(cancellation);
		}

		return 0L;
	}
	#endregion

	#region 递减方法
	public static ValueTask<long> DecreaseAsync<T>(this IDataAccess accessor, string member, ICondition criteria, CancellationToken cancellation) => IncreaseAsync<T>(accessor, member, criteria, -1, null, cancellation);
	public static ValueTask<long> DecreaseAsync<T>(this IDataAccess accessor, string member, ICondition criteria, DataUpdateOptions options = null, CancellationToken cancellation = default) => IncreaseAsync<T>(accessor, member, criteria, -1, options, cancellation);

	public static ValueTask<long> DecreaseAsync<T>(this IDataAccess accessor, string member, ICondition criteria, int interval, CancellationToken cancellation) => IncreaseAsync<T>(accessor, member, criteria, -interval, null, cancellation);
	public static ValueTask<long> DecreaseAsync<T>(this IDataAccess accessor, string member, ICondition criteria, int interval, DataUpdateOptions options = null, CancellationToken cancellation = default) => IncreaseAsync<T>(accessor, member, criteria, -interval, options, cancellation);

	public static ValueTask<long> DecreaseAsync(this IDataAccess accessor, string name, string member, ICondition criteria, CancellationToken cancellation) => IncreaseAsync(accessor, name, member, criteria, -1, null, cancellation);
	public static ValueTask<long> DecreaseAsync(this IDataAccess accessor, string name, string member, ICondition criteria, DataUpdateOptions options = null, CancellationToken cancellation = default) => IncreaseAsync(accessor, name, member, criteria, -1, options, cancellation);

	public static ValueTask<long> DecreaseAsync(this IDataAccess accessor, string name, string member, ICondition criteria, int interval, CancellationToken cancellation) => IncreaseAsync(accessor, name, member, criteria, -interval, null, cancellation);
	public static ValueTask<long> DecreaseAsync(this IDataAccess accessor, string name, string member, ICondition criteria, int interval, DataUpdateOptions options = null, CancellationToken cancellation = default) => IncreaseAsync(accessor, name, member, criteria, -interval, options, cancellation);
	#endregion

	#region 批量更新
	public static ValueTask<int> UpdateManyAsync<T>(this IDataAccess accessor, IEnumerable<T> items, CancellationToken cancellation = default) =>
		UpdateManyAsync(accessor, Model.Naming.Get<T>(), items, string.Empty, null, null, null, cancellation);
	public static ValueTask<int> UpdateManyAsync<T>(this IDataAccess accessor, IEnumerable<T> items, DataUpdateOptions options, CancellationToken cancellation = default) =>
		UpdateManyAsync(accessor, Model.Naming.Get<T>(), items, string.Empty, options, null, null, cancellation);

	public static ValueTask<int> UpdateManyAsync<T>(this IDataAccess accessor, IEnumerable<T> items, string schema, CancellationToken cancellation = default) =>
		UpdateManyAsync(accessor, Model.Naming.Get<T>(), items, schema, null, null, null, cancellation);
	public static ValueTask<int> UpdateManyAsync<T>(this IDataAccess accessor, IEnumerable<T> items, string schema, DataUpdateOptions options, CancellationToken cancellation) => UpdateManyAsync<T>(accessor, items, schema, options, default(Func<DataUpdateContextBase, CancellationToken, ValueTask<bool>>), default(Func<DataUpdateContextBase, CancellationToken, ValueTask>), cancellation);
	public static ValueTask<int> UpdateManyAsync<T>(this IDataAccess accessor, IEnumerable<T> items, string schema, DataUpdateOptions options, Func<DataUpdateContextBase, CancellationToken, ValueTask<bool>> updating, CancellationToken cancellation) => UpdateManyAsync<T>(accessor, items, schema, options, updating, default(Func<DataUpdateContextBase, CancellationToken, ValueTask>), cancellation);
	public static ValueTask<int> UpdateManyAsync<T>(this IDataAccess accessor, IEnumerable<T> items, string schema, DataUpdateOptions options, Func<DataUpdateContextBase, CancellationToken, ValueTask<bool>> updating = null, Func<DataUpdateContextBase, CancellationToken, ValueTask> updated = null, CancellationToken cancellation = default) =>
		UpdateManyAsync(accessor, Model.Naming.Get<T>(), items, schema, options, updating, updated, cancellation);

	public static ValueTask<int> UpdateManyAsync<T>(this IDataAccess accessor, IEnumerable items, CancellationToken cancellation = default) =>
		UpdateManyAsync(accessor, Model.Naming.Get<T>(), items, string.Empty, null, null, null, cancellation);
	public static ValueTask<int> UpdateManyAsync<T>(this IDataAccess accessor, IEnumerable items, DataUpdateOptions options, CancellationToken cancellation = default) =>
		UpdateManyAsync(accessor, Model.Naming.Get<T>(), items, string.Empty, options, null, null, cancellation);

	public static ValueTask<int> UpdateManyAsync<T>(this IDataAccess accessor, IEnumerable items, string schema, CancellationToken cancellation = default) =>
		UpdateManyAsync(accessor, Model.Naming.Get<T>(), items, schema, null, null, null, cancellation);
	public static ValueTask<int> UpdateManyAsync<T>(this IDataAccess accessor, IEnumerable items, string schema, DataUpdateOptions options, CancellationToken cancellation) => UpdateManyAsync<T>(accessor, items, schema, options, default(Func<DataUpdateContextBase, CancellationToken, ValueTask<bool>>), default(Func<DataUpdateContextBase, CancellationToken, ValueTask>), cancellation);
	public static ValueTask<int> UpdateManyAsync<T>(this IDataAccess accessor, IEnumerable items, string schema, DataUpdateOptions options, Func<DataUpdateContextBase, CancellationToken, ValueTask<bool>> updating, CancellationToken cancellation) => UpdateManyAsync<T>(accessor, items, schema, options, updating, default(Func<DataUpdateContextBase, CancellationToken, ValueTask>), cancellation);
	public static ValueTask<int> UpdateManyAsync<T>(this IDataAccess accessor, IEnumerable items, string schema, DataUpdateOptions options, Func<DataUpdateContextBase, CancellationToken, ValueTask<bool>> updating = null, Func<DataUpdateContextBase, CancellationToken, ValueTask> updated = null, CancellationToken cancellation = default) =>
		UpdateManyAsync(accessor, Model.Naming.Get<T>(), items, schema, options, updating, updated, cancellation);

	public static ValueTask<int> UpdateManyAsync(this IDataAccess accessor, string name, IEnumerable items, CancellationToken cancellation = default) =>
		UpdateManyAsync(accessor, name, items, string.Empty, null, null, null, cancellation);
	public static ValueTask<int> UpdateManyAsync(this IDataAccess accessor, string name, IEnumerable items, DataUpdateOptions options, CancellationToken cancellation = default) =>
		UpdateManyAsync(accessor, name, items, string.Empty, options, null, null, cancellation);

	public static ValueTask<int> UpdateManyAsync(this IDataAccess accessor, string name, IEnumerable items, string schema, CancellationToken cancellation = default) =>
		UpdateManyAsync(accessor, name, items, schema, null, null, null, cancellation);
	public static ValueTask<int> UpdateManyAsync(this IDataAccess accessor, string name, IEnumerable items, string schema, DataUpdateOptions options, CancellationToken cancellation) => UpdateManyAsync(accessor, name, items, schema, options, default(Func<DataUpdateContextBase, CancellationToken, ValueTask<bool>>), default(Func<DataUpdateContextBase, CancellationToken, ValueTask>), cancellation);
	public static ValueTask<int> UpdateManyAsync(this IDataAccess accessor, string name, IEnumerable items, string schema, DataUpdateOptions options, Func<DataUpdateContextBase, CancellationToken, ValueTask<bool>> updating, CancellationToken cancellation) => UpdateManyAsync(accessor, name, items, schema, options, updating, default(Func<DataUpdateContextBase, CancellationToken, ValueTask>), cancellation);
	public static async ValueTask<int> UpdateManyAsync(this IDataAccess accessor, string name, IEnumerable items, string schema, DataUpdateOptions options, Func<DataUpdateContextBase, CancellationToken, ValueTask<bool>> updating = null, Func<DataUpdateContextBase, CancellationToken, ValueTask> updated = null, CancellationToken cancellation = default)
	{
		if(string.IsNullOrEmpty(name))
			throw new ArgumentNullException(nameof(name));

		if(items == null)
			return 0;

		return await UpdateBatchAsync(items, item => accessor.UpdateAsync(name, item, (ICondition)null, schema, options, updating, updated, cancellation), cancellation);
	}

	public static ValueTask<int> UpdateManyAsync<T>(this IDataAccess accessor, IAsyncEnumerable<T> items, CancellationToken cancellation = default) =>
		UpdateManyAsync<T>(accessor, Model.Naming.Get<T>(), items, string.Empty, null, null, null, cancellation);
	public static ValueTask<int> UpdateManyAsync<T>(this IDataAccess accessor, IAsyncEnumerable<T> items, DataUpdateOptions options, CancellationToken cancellation = default) =>
		UpdateManyAsync<T>(accessor, Model.Naming.Get<T>(), items, string.Empty, options, null, null, cancellation);

	public static ValueTask<int> UpdateManyAsync<T>(this IDataAccess accessor, IAsyncEnumerable<T> items, string schema, CancellationToken cancellation = default) =>
		UpdateManyAsync<T>(accessor, Model.Naming.Get<T>(), items, schema, null, null, null, cancellation);
	public static ValueTask<int> UpdateManyAsync<T>(this IDataAccess accessor, IAsyncEnumerable<T> items, string schema, DataUpdateOptions options, CancellationToken cancellation) => UpdateManyAsync<T>(accessor, items, schema, options, default(Func<DataUpdateContextBase, CancellationToken, ValueTask<bool>>), default(Func<DataUpdateContextBase, CancellationToken, ValueTask>), cancellation);
	public static ValueTask<int> UpdateManyAsync<T>(this IDataAccess accessor, IAsyncEnumerable<T> items, string schema, DataUpdateOptions options, Func<DataUpdateContextBase, CancellationToken, ValueTask<bool>> updating, CancellationToken cancellation) => UpdateManyAsync<T>(accessor, items, schema, options, updating, default(Func<DataUpdateContextBase, CancellationToken, ValueTask>), cancellation);
	public static ValueTask<int> UpdateManyAsync<T>(this IDataAccess accessor, IAsyncEnumerable<T> items, string schema, DataUpdateOptions options, Func<DataUpdateContextBase, CancellationToken, ValueTask<bool>> updating = null, Func<DataUpdateContextBase, CancellationToken, ValueTask> updated = null, CancellationToken cancellation = default) =>
		UpdateManyAsync<T>(accessor, Model.Naming.Get<T>(), items, schema, options, updating, updated, cancellation);

	public static ValueTask<int> UpdateManyAsync<T>(this IDataAccess accessor, string name, IAsyncEnumerable<T> items, CancellationToken cancellation = default) =>
		UpdateManyAsync<T>(accessor, name, items, string.Empty, null, null, null, cancellation);
	public static ValueTask<int> UpdateManyAsync<T>(this IDataAccess accessor, string name, IAsyncEnumerable<T> items, DataUpdateOptions options, CancellationToken cancellation = default) =>
		UpdateManyAsync<T>(accessor, name, items, string.Empty, options, null, null, cancellation);

	public static ValueTask<int> UpdateManyAsync<T>(this IDataAccess accessor, string name, IAsyncEnumerable<T> items, string schema, CancellationToken cancellation = default) =>
		UpdateManyAsync<T>(accessor, name, items, schema, null, null, null, cancellation);
	public static ValueTask<int> UpdateManyAsync<T>(this IDataAccess accessor, string name, IAsyncEnumerable<T> items, string schema, DataUpdateOptions options, CancellationToken cancellation) => UpdateManyAsync<T>(accessor, name, items, schema, options, default(Func<DataUpdateContextBase, CancellationToken, ValueTask<bool>>), default(Func<DataUpdateContextBase, CancellationToken, ValueTask>), cancellation);
	public static ValueTask<int> UpdateManyAsync<T>(this IDataAccess accessor, string name, IAsyncEnumerable<T> items, string schema, DataUpdateOptions options, Func<DataUpdateContextBase, CancellationToken, ValueTask<bool>> updating, CancellationToken cancellation) => UpdateManyAsync<T>(accessor, name, items, schema, options, updating, default(Func<DataUpdateContextBase, CancellationToken, ValueTask>), cancellation);
	public static async ValueTask<int> UpdateManyAsync<T>(this IDataAccess accessor, string name, IAsyncEnumerable<T> items, string schema, DataUpdateOptions options, Func<DataUpdateContextBase, CancellationToken, ValueTask<bool>> updating = null, Func<DataUpdateContextBase, CancellationToken, ValueTask> updated = null, CancellationToken cancellation = default)
	{
		if(string.IsNullOrEmpty(name))
			throw new ArgumentNullException(nameof(name));

		if(items == null)
			return 0;

		return await UpdateBatchAsync(items, item => accessor.UpdateAsync(name, item, (ICondition)null, schema, options, updating, updated, cancellation), cancellation);
	}
	#endregion

	#region 内部方法
	// 归还输入后再提交。读取或更新失败时，保留原始故障和枚举器的清理故障作为回滚原因。
	internal static async ValueTask<int> UpdateBatchAsync(IEnumerable items, Func<object, ValueTask<int>> update, CancellationToken cancellation)
	{
		await using var transaction = new Transaction();

		try
		{
			var count = await ConsumeAsync(items, update);
			await transaction.CommitAsync(cancellation);
			return count;
		}
		catch(Exception exception)
		{
			await transaction.RollbackAsync(exception, default);
			throw;
		}
	}

	internal static async ValueTask<int> UpdateBatchAsync<T>(IAsyncEnumerable<T> items, Func<T, ValueTask<int>> update, CancellationToken cancellation)
	{
		await using var transaction = new Transaction();

		try
		{
			var count = await ConsumeAsync(items, update, cancellation);
			await transaction.CommitAsync(cancellation);
			return count;
		}
		catch(Exception exception)
		{
			await transaction.RollbackAsync(exception, default);
			throw;
		}
	}
	#endregion

	#region 私有方法
	private static async ValueTask<int> ConsumeAsync(IEnumerable items, Func<object, ValueTask<int>> update)
	{
		var count = 0;
		var input = items.GetEnumerator();

		try
		{
			while(input.MoveNext())
				count += await update(input.Current);
		}
		catch(Exception exception)
		{
			try { (input as IDisposable)?.Dispose(); }
			catch(Exception cleanup) when(!ReferenceEquals(exception, cleanup))
			{
				throw new AggregateException(exception, cleanup);
			}

			throw;
		}

		(input as IDisposable)?.Dispose();
		return count;
	}

	private static async ValueTask<int> ConsumeAsync<T>(IAsyncEnumerable<T> items, Func<T, ValueTask<int>> update, CancellationToken cancellation)
	{
		var count = 0;
		var input = items.GetAsyncEnumerator(cancellation);

		try
		{
			while(await input.MoveNextAsync())
				count += await update(input.Current);
		}
		catch(Exception exception)
		{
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
