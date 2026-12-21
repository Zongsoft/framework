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

using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Common;
using Zongsoft.Components;
using Zongsoft.Data.Transactions;

namespace Zongsoft.Data;

partial class TransactionContext
{
	#region 成员字段
	private IFeature _feature;
	private Scoper _notifications;
	private TaskCompletionSource<bool> _condition;
	#endregion

	#region 内部方法
	/// <summary>获取当前根事务共享的运行时条件特性。</summary>
	/// <returns>绑定当前根事务的特性集合。</returns>
	internal IEnumerable<IFeature> GetFeatures() => [this.Root._feature];
	#endregion

	#region 分部方法
	partial void OnInitialized()
	{
		if(this.Parent != null)
			return;

		//同一根事务只创建一次特性，延期事件通过它共享投递顺序，不持有事务上下文。
		_condition = new(TaskCreationOptions.RunContinuationsAsynchronously);
		_notifications = new();
		_feature = Feature.Defer(new Completion<bool>(_condition.Task, _termination, _notifications));
	}

	partial void OnFinalized()
	{
		if(this.Parent == null)
			_condition.TrySetResult(this.Status == TransactionStatus.Committed);
	}
	#endregion
}
