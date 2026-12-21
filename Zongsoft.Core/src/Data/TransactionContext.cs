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

using Zongsoft.Common;
using Zongsoft.Data.Transactions;

namespace Zongsoft.Data;

/// <summary>表示事务的环境上下文和生命周期。</summary>
public sealed partial class TransactionContext
{
	#region 公共事件
	/// <summary>在事务状态确定后按订阅顺序通知。处理器不得等待自身终结，子事务处理器不得等待根事务条件。</summary>
	public event Func<object, EventArgs, CancellationToken, ValueTask> Completed;
	#endregion

	#region 静态字段
	private static readonly AsyncLocal<TransactionContext> _current = new();
	#endregion

	#region 成员字段
	private readonly Scoper _termination = new();
	private volatile TaskCompletionSource<TransactionCompletion> _completion;
	private volatile TransactionCompletion _result;
	private volatile TransactionStatus _status;
	private volatile int _rollbackOnly;
	private int _descendants;
	private bool _exited;
	private readonly Queue<IEnlistment> _enlistments;
	#endregion

	#region 构造函数
	internal TransactionContext(Transaction transaction, TransactionContext parent, IsolationLevel isolationLevel)
	{
		this.Transaction = transaction ?? throw new ArgumentNullException(nameof(transaction));
		this.Parent = parent;
		this.Root = parent?.Root ?? this;
		this.Identifier = $"{Guid.NewGuid():N}";
		this.IsolationLevel = isolationLevel;
		this.Parameters = new();
		_status = TransactionStatus.Active;

		// 同一根下的所有范围共用登记队列和终结锁。
		_enlistments = parent?._enlistments ?? new();
		this.OnInitialized();
	}
	#endregion

	#region 静态属性
	/// <summary>获取当前环境事务上下文。</summary>
	public static TransactionContext Current => _current.Value;
	#endregion

	#region 公共属性
	/// <summary>获取事务上下文的标识。</summary>
	public string Identifier { get; }

	/// <summary>获取事务隔离级别。</summary>
	public IsolationLevel IsolationLevel { get; }

	/// <summary>获取父事务上下文。</summary>
	public TransactionContext Parent { get; }

	/// <summary>获取根事务上下文。</summary>
	public TransactionContext Root { get; }

	/// <summary>获取当前事务状态。终结结果在 <see cref="Completed" /> 通知前确定。</summary>
	public TransactionStatus Status => _status;

	/// <summary>获取完成通知结束后形成的不可变结果，尚未形成时为空。</summary>
	public TransactionCompletion Completion => _result;

	/// <summary>获取一个值，指示当前上下文是否已接受终结决议。</summary>
	public bool IsCompletionRequested => _completion != null;

	/// <summary>获取一个值，指示根事务是否已被标记为只能回滚。</summary>
	public bool IsRollbackOnly => this.Root._rollbackOnly != 0;

	/// <summary>获取一个值，指示当前事务的 <see cref="Completion" /> 是否已形成。</summary>
	public bool IsCompleted => _result != null;

	/// <summary>获取当前事务范围的参数集合。</summary>
	public Collections.Parameters Parameters { get; }
	#endregion

	#region 内部属性
	/// <summary>获取创建此上下文的事务。</summary>
	internal Transaction Transaction { get; }
	#endregion

	#region 公共方法
	/// <summary>在没有环境事务的异步调用流中执行指定操作，保留其它异步上下文。</summary>
	/// <remarks>操作可以创建独立事务。操作异常传递给调用方，终结重入保护仍然生效。</remarks>
	/// <param name="action">要执行的异步操作。</param>
	/// <returns>等待指定操作结束的任务。</returns>
	public static async ValueTask SuppressAsync(Func<ValueTask> action)
	{
		ArgumentNullException.ThrowIfNull(action);
		_current.Value = null;
		await action().ConfigureAwait(false);
	}

	/// <summary>向根事务登记一个事务处理过程的回调。</summary>
	/// <param name="enlistment">要登记的非空事务回调。</param>
	/// <returns>登记成功返回 <see langword="true" />。指定范围或同根的当前范围已开始终结，或者同一实例已登记时，返回 <see langword="false" />。</returns>
	public bool Enlist(IEnlistment enlistment) => this.Enlist(enlistment, out _);

	/// <summary>登记事务参与者并取得根事务等待其活动时所需的作用域。</summary>
	/// <param name="enlistment">要登记的事务参与者。</param>
	/// <param name="scoper">登记成功时返回根事务共享的作用域，失败时为空。</param>
	/// <returns>登记成功返回 <see langword="true" />，重复登记或相关范围已关闭时返回 <see langword="false" />。</returns>
	/// <remarks>在根事务终结必须等待的操作内进入此作用域，可防止操作反向等待根事务。进入作用域不会切换环境事务。</remarks>
	/// <exception cref="ArgumentNullException"><paramref name="enlistment" /> 为空。</exception>
	public bool Enlist(IEnlistment enlistment, out Scoper scoper)
	{
		scoper = null;

		if(enlistment == null)
			throw new ArgumentNullException(nameof(enlistment));

		lock(_enlistments)
		{
			// 显式指定同根的其它范围不能绕过当前范围。两条祖先链与登记在同一把锁内检查。
			var current = Current;

			if(!this.IsActive() || (current != null && !ReferenceEquals(current, this) && ReferenceEquals(current.Root, this.Root) && !current.IsActive()))
				return false;

			// 登记锁内不能调用参与者的相等性实现。
			foreach(var item in _enlistments)
			{
				if(ReferenceEquals(item, enlistment))
					return false;
			}

			_enlistments.Enqueue(enlistment);
			scoper = this.Root._termination;
			return true;
		}
	}
	#endregion

	#region 内部方法
	/// <summary>将指定上下文设为当前调用流的环境事务。</summary>
	/// <param name="context">进入的事务上下文。</param>
	internal static void Enter(TransactionContext context)
	{
		if(context.Parent != null)
		{
			lock(context._enlistments)
			{
				if(!context.Parent.IsActive())
					throw new InvalidOperationException(Properties.Resources.Transaction_Inactive_Message);

				for(var ancestor = context.Parent; ancestor != null; ancestor = ancestor.Parent)
					ancestor._descendants++;
			}
		}

		_current.Value = context;
	}

	/// <summary>提交事务并等待当前范围的完成通知结束。</summary>
	/// <param name="cancellation">仅在提交决议被接受前响应的取消令牌。</param>
	/// <returns>事务提交及完成通知结束的任务。</returns>
	internal Task<TransactionCompletion> CommitAsync(CancellationToken cancellation = default) => this.CompleteAsync(Signal.Commit, null, cancellation);

	/// <summary>回滚事务并等待当前范围的完成通知结束。</summary>
	/// <param name="cancellation">调用方的取消令牌；事务终结不受取消影响。</param>
	/// <returns>事务回滚及完成通知结束的任务。</returns>
	internal Task<TransactionCompletion> RollbackAsync(CancellationToken cancellation = default) => this.CompleteAsync(Signal.Rollback, null, CancellationToken.None);

	/// <summary>回滚事务，并在终结失败时合并引发回滚的业务异常。</summary>
	/// <param name="exception">仅在首次接受回滚决议时采用的业务异常。</param>
	/// <param name="cancellation">调用方的取消令牌；事务终结不受取消影响。</param>
	/// <returns>事务回滚及完成通知结束的任务。</returns>
	internal Task<TransactionCompletion> RollbackAsync(Exception exception, CancellationToken cancellation = default) => this.CompleteAsync(Signal.Rollback, exception, CancellationToken.None);

	internal ValueTask DisposeAsync() => new(this.RequestAsync(Signal.Dispose));
	#endregion

	#region 重写方法
	/// <summary>获取包含标识、状态与隔离级别的事务描述。</summary>
	/// <returns>当前事务上下文的文本表示。</returns>
	public override string ToString() => $"{this.Identifier}({this.Status}/{this.IsolationLevel})";
	#endregion

	#region 分部方法
	/// <summary>在事务上下文进入调用环境前初始化内部扩展。</summary>
	partial void OnInitialized();

	/// <summary>在用户完成通知前发布内部条件特性的最终结果。</summary>
	partial void OnFinalized();
	#endregion

	#region 私有方法
	// 在根登记锁内检查整个范围，避免越过已结束的中间层。
	private bool IsActive()
	{
		for(var context = this; context != null; context = context.Parent)
		{
			if(context.IsCompletionRequested)
				return false;
		}

		return true;
	}

	private void Exit()
	{
		_exited = true;

		if(!ReferenceEquals(_current.Value, this))
			return;

		var parent = this.Parent;

		while(parent != null && parent._exited)
			parent = parent.Parent;

		_current.Value = parent;
	}
	#endregion
}
