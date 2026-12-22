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
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Components;
using Zongsoft.Data.Transactions;

namespace Zongsoft.Data;

/// <summary>表示事务的控制范围。</summary>
public class Transaction : IAsyncDisposable, IEquatable<Transaction>
{
	#region 静态字段
	/// <summary>表示捕获当前事务环境特性的共享提供者。</summary>
	/// <remarks>每次捕获时读取当前根事务；返回的特性绑定到该事务，不随之后的环境变化。</remarks>
	public static readonly IFeatureProvider Features = new FeatureProvider();
	#endregion

	#region 成员字段
	/// <summary>当前事务对应的环境上下文。</summary>
	private readonly TransactionContext _context;
	#endregion

	#region 构造函数
	/// <summary>创建事务范围。根事务默认为 <see cref="IsolationLevel.ReadCommitted" />，嵌套范围继承根事务的隔离级别。</summary>
	/// <exception cref="InvalidOperationException">当前事务或其祖先范围已开始终结。</exception>
	public Transaction() : this(IsolationLevel.ReadCommitted) { }

	/// <summary>创建指定隔离级别的事务范围，并设为当前环境事务。</summary>
	/// <param name="isolationLevel">根事务的隔离级别。嵌套范围沿用根事务的设置。</param>
	/// <exception cref="InvalidOperationException">当前事务或其祖先范围已开始终结。</exception>
	public Transaction(IsolationLevel isolationLevel)
	{
		_context = new TransactionContext(this, TransactionContext.Current, isolationLevel);
	}
	#endregion

	#region 静态属性
	/// <summary>获取当前环境事务。</summary>
	public static Transaction Current => TransactionContext.Current?.Transaction;
	#endregion

	#region 公共属性
	/// <summary>获取当前事务的上下文。</summary>
	public TransactionContext Context => _context;
	#endregion

	#region 静态方法
	/// <summary>创建并进入使用 <see cref="IsolationLevel.ReadUncommitted" /> 隔离级别的事务范围。</summary>
	/// <returns>新建的事务范围。</returns>
	public static Transaction ReadUncommitted() => new(IsolationLevel.ReadUncommitted);

	/// <summary>创建并进入使用 <see cref="IsolationLevel.ReadCommitted" /> 隔离级别的事务范围。</summary>
	/// <returns>新建的事务范围。</returns>
	public static Transaction ReadCommitted() => new(IsolationLevel.ReadCommitted);

	/// <summary>创建并进入使用 <see cref="IsolationLevel.RepeatableRead" /> 隔离级别的事务范围。</summary>
	/// <returns>新建的事务范围。</returns>
	public static Transaction RepeatableRead() => new(IsolationLevel.RepeatableRead);

	/// <summary>创建并进入使用 <see cref="IsolationLevel.Serializable" /> 隔离级别的事务范围。</summary>
	/// <returns>新建的事务范围。</returns>
	public static Transaction Serializable() => new(IsolationLevel.Serializable);

	/// <summary>创建并进入使用 <see cref="IsolationLevel.Snapshot" /> 隔离级别的事务范围。</summary>
	/// <returns>新建的事务范围。</returns>
	public static Transaction Snapshot() => new(IsolationLevel.Snapshot);

	/// <summary>创建并进入使用 <see cref="IsolationLevel.Chaos" /> 隔离级别的事务范围。</summary>
	/// <returns>新建的事务范围。</returns>
	public static Transaction Chaos() => new(IsolationLevel.Chaos);
	#endregion

	#region 公共方法
	/// <summary>终结当前范围。仅根事务提交数据库，并等待事务通知。</summary>
	/// <param name="cancellation">仅在接受提交决议前响应的取消标记。</param>
	/// <returns>包含数据库终结与通知的任务。</returns>
	public Task CommitAsync(CancellationToken cancellation = default) => _context.CommitAsync(cancellation);

	/// <summary>回滚当前范围。已接受的回滚不会被取消。</summary>
	/// <param name="cancellation">回滚不受该标记中断。</param>
	/// <returns>包含回滚与通知的任务。</returns>
	public Task RollbackAsync(CancellationToken cancellation = default) => _context.RollbackAsync();

	/// <summary>回滚失败时同时保留指定的原始异常。</summary>
	/// <param name="exception">触发回滚的原因。</param>
	/// <param name="cancellation">回滚不受该标记中断。</param>
	/// <returns>包含回滚与通知的任务。</returns>
	public Task RollbackAsync(Exception exception, CancellationToken cancellation = default) => _context.RollbackAsync(exception);

	/// <summary>登记根事务确认提交后的回调，按登记顺序执行。</summary>
	/// <param name="callback">在无环境事务的上下文中执行的异步回调。</param>
	public void OnCommitted(Func<ValueTask> callback) => _context.OnCommitted(callback);

	/// <summary>登记根事务确认回滚后的回调，按登记逆序执行。</summary>
	/// <param name="callback">在无环境事务的上下文中执行的异步回调。</param>
	public void OnRollbacked(Func<ValueTask> callback) => _context.OnRollbacked(callback);

	/// <summary>登记根事务终结后的回调，包括结果不确定的情况。</summary>
	/// <param name="callback">在无环境事务的上下文中执行的异步回调。</param>
	public void OnCompleted(Func<TransactionStatus, ValueTask> callback) => _context.OnCompleted(callback);
	#endregion

	#region 重写方法
	/// <summary>判断指定事务与当前事务是否为同一实例。</summary>
	/// <param name="other">要比较的事务。</param>
	/// <returns>同一实例返回 <see langword="true" />，否则返回 <see langword="false" />。</returns>
	public bool Equals(Transaction other) => ReferenceEquals(this, other);

	/// <summary>判断指定对象与当前事务是否为同一实例。</summary>
	/// <param name="obj">要比较的对象。</param>
	/// <returns>同一实例返回 <see langword="true" />，否则返回 <see langword="false" />。</returns>
	public override bool Equals(object obj) => this.Equals(obj as Transaction);

	/// <summary>获取当前事务标识的哈希码。</summary>
	/// <returns>当前事务的哈希码。</returns>
	public override int GetHashCode() => _context.Identifier.GetHashCode();
	#endregion

	#region 处置方法
	/// <summary>退出环境，必要时回滚。等待已有终结，隐式回滚故障由事务记录。</summary>
	/// <returns>等待终结和故障报告的任务。</returns>
	public ValueTask DisposeAsync()
	{
		// 必须同步进入上下文的处置入口，使 AsyncLocal 环境恢复对调用方生效。
		GC.SuppressFinalize(this);
		return _context.DisposeAsync();
	}
	#endregion

	#region 嵌套子类
	/// <summary>提供当前根事务绑定的条件特性。</summary>
	private sealed class FeatureProvider : IFeatureProvider
	{
		/// <summary>捕获当前根事务共享的条件特性。</summary>
		/// <returns>根事务的条件特性；没有当前事务时为空集合。</returns>
		public IEnumerable<IFeature> GetFeatures() => TransactionContext.Current is { } context ? [context.Root.GetCondition()] : [];
	}
	#endregion
}
