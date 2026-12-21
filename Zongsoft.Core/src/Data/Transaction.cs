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
	/// <summary>创建使用 <see cref="IsolationLevel.ReadCommitted" /> 隔离级别的事务范围，并设为当前环境事务。</summary>
	/// <exception cref="InvalidOperationException">当前事务或其祖先范围已开始终结。</exception>
	public Transaction() : this(IsolationLevel.ReadCommitted) { }

	/// <summary>创建指定隔离级别的事务范围，并设为当前环境事务。</summary>
	/// <param name="isolationLevel">当前范围的事务隔离级别。</param>
	/// <exception cref="InvalidOperationException">当前事务或其祖先范围已开始终结。</exception>
	public Transaction(IsolationLevel isolationLevel)
	{
		_context = new TransactionContext(this, TransactionContext.Current, isolationLevel);
		TransactionContext.Enter(_context);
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
	/// <summary>提交事务。所有嵌套范围终结前不能提交当前事务。</summary>
	/// <param name="cancellation">仅在接受提交决议前响应取消；已经开始的终结不受取消影响。</param>
	/// <returns>返回完整的事务终结结果。提交请求失败时抛出异常，清理及通知故障保留在结果中。</returns>
	/// <exception cref="InvalidOperationException">尚有未终结的子事务，祖先范围已经开始终结，或当前操作会导致循环等待。</exception>
	/// <exception cref="OperationCanceledException">首次提交请求在决议被接受前已取消。</exception>
	/// <exception cref="TransactionException">提交决议发生冲突，或终结故障需要结合事务结果判定。</exception>
	/// <remarks>根事务等待所有登记的参与者完成。嵌套范围的提交只终结当前范围。提交决议一经接受便不可取消。</remarks>
	public Task<TransactionCompletion> CommitAsync(CancellationToken cancellation = default) => _context.CommitAsync(cancellation);

	/// <summary>回滚事务。</summary>
	/// <param name="cancellation">保留用于兼容现有调用；事务终结不响应此取消标记。</param>
	/// <returns>返回完整的事务终结结果。清理及通知故障保留在结果中。</returns>
	/// <remarks>根事务等待所有登记的参与者完成。嵌套范围的回滚会将尚未接受决议的根事务标记为只能回滚。</remarks>
	public Task<TransactionCompletion> RollbackAsync(CancellationToken cancellation = default) => _context.RollbackAsync(cancellation);

	/// <summary>回滚事务，并在回滚失败时保留引发回滚的业务异常。</summary>
	/// <param name="exception">引发回滚的业务异常；为空时只传播事务终结异常。</param>
	/// <param name="cancellation">保留用于兼容现有调用；事务终结不响应此取消标记。</param>
	/// <returns>返回完整的事务终结结果。回滚请求失败时抛出异常，清理及通知故障保留在结果中。</returns>
	/// <remarks>
	///	<para>回滚成功时由调用方决定是否重抛业务异常。回滚操作失败时将非空业务异常与回滚异常合并。</para>
	///	<para>事务终结不响应取消。已经开始终结时复用首次决议，不重复回滚，也不追加原因。相反的显式请求不能改变已确认的决议。</para>
	/// </remarks>
	public Task<TransactionCompletion> RollbackAsync(Exception exception, CancellationToken cancellation = default) => _context.RollbackAsync(exception, cancellation);
	#endregion

	#region 重写方法
	/// <summary>判断指定事务与当前事务是否为同一实例。</summary>
	/// <param name="other">要比较的事务。</param>
	/// <returns>同一实例返回 <see langword="true" />，否则返回 <see langword="false" />。</returns>
	public bool Equals(Transaction other) => other is not null && object.ReferenceEquals(this, other);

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
		public IEnumerable<IFeature> GetFeatures()
		{
			var context = TransactionContext.Current?.Root;
			return context?.GetFeatures() ?? [];
		}
	}
	#endregion
}
