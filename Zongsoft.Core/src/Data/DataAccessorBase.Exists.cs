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

namespace Zongsoft.Data;

partial class DataAccessorBase
{
	#region 公共方法
	public ValueTask<bool> ExistsAsync<T>(ICondition criteria, CancellationToken cancellation) => this.ExistsAsync<T>(criteria, default(DataExistsOptions), default(Func<DataExistContextBase, CancellationToken, ValueTask<bool>>), default(Func<DataExistContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<bool> ExistsAsync<T>(ICondition criteria, DataExistsOptions options, CancellationToken cancellation) => this.ExistsAsync<T>(criteria, options, default(Func<DataExistContextBase, CancellationToken, ValueTask<bool>>), default(Func<DataExistContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<bool> ExistsAsync<T>(ICondition criteria, DataExistsOptions options, Func<DataExistContextBase, CancellationToken, ValueTask<bool>> existing, CancellationToken cancellation) => this.ExistsAsync<T>(criteria, options, existing, default(Func<DataExistContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<bool> ExistsAsync<T>(ICondition criteria, DataExistsOptions options = null, Func<DataExistContextBase, CancellationToken, ValueTask<bool>> existing = null, Func<DataExistContextBase, CancellationToken, ValueTask> existed = null, CancellationToken cancellation = default) => this.ExistsAsync(this.GetName<T>(), criteria, options, existing, existed, cancellation);

	public ValueTask<bool> ExistsAsync(string name, ICondition criteria, CancellationToken cancellation) => this.ExistsAsync(name, criteria, default(DataExistsOptions), default(Func<DataExistContextBase, CancellationToken, ValueTask<bool>>), default(Func<DataExistContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<bool> ExistsAsync(string name, ICondition criteria, DataExistsOptions options, CancellationToken cancellation) => this.ExistsAsync(name, criteria, options, default(Func<DataExistContextBase, CancellationToken, ValueTask<bool>>), default(Func<DataExistContextBase, CancellationToken, ValueTask>), cancellation);
	public ValueTask<bool> ExistsAsync(string name, ICondition criteria, DataExistsOptions options, Func<DataExistContextBase, CancellationToken, ValueTask<bool>> existing, CancellationToken cancellation) => this.ExistsAsync(name, criteria, options, existing, default(Func<DataExistContextBase, CancellationToken, ValueTask>), cancellation);
	public async ValueTask<bool> ExistsAsync(string name, ICondition criteria, DataExistsOptions options = null, Func<DataExistContextBase, CancellationToken, ValueTask<bool>> existing = null, Func<DataExistContextBase, CancellationToken, ValueTask> existed = null, CancellationToken cancellation = default)
	{
		//确实是否已处置
		this.EnsureDisposed();

		if(string.IsNullOrEmpty(name))
			throw new ArgumentNullException(nameof(name));

		//创建数据访问上下文对象
		using var context = this.CreateExistContext(name, criteria, options);

		bool interrupted;

		try
		{
			interrupted = (existing != null && await existing(context, cancellation)) || await this.OnExistingAsync(context, cancellation);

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
			return context.Result;
		}

		//执行存在操作方法
		await this.OnExistsAsync(context, cancellation);

		//调用数据访问过滤器后事件
		await this.OnFilteredAsync(context, cancellation);

		//激发“Existed”事件
		await this.OnExistedAsync(context, cancellation);

		//处理数据访问操作后的回调
		if(existed != null)
			await existed(context, cancellation);

		var result = context.Result;

		//返回最终的结果
		return result;
	}
	#endregion

	#region 保护方法
	protected abstract ValueTask OnExistsAsync(DataExistContextBase context, CancellationToken cancellation);
	#endregion
}
