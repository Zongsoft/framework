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
using Zongsoft.Components;
using Zongsoft.Data.Transactions;

namespace Zongsoft.Data;

/// <summary>表示事务的环境上下文和生命周期。</summary>
public sealed partial class TransactionContext
{
	#region 成员字段
	private static readonly AsyncLocal<TransactionContext> _current = new();
	private readonly object _gate;
	private readonly Scoper _termination;
	private HashSet<TransactionContext> _children;
	private IEnlistment _session;
	private volatile bool _enlisted;
	private int _activities;
	private volatile bool _rollbackOnly;
	private volatile TransactionStatus _status;
	private Collections.Parameters _parameters;
	private IFeature _condition;
	private TaskCompletionSource<bool> _decision;
	private volatile Task _completion;
	private bool _commit;
	#endregion

	#region 构造函数
	internal TransactionContext(Transaction transaction, TransactionContext parent, IsolationLevel isolationLevel)
	{
		this.Transaction = transaction;
		this.Parent = parent;
		this.Root = parent?.Root ?? this;
		this.IsolationLevel = parent?.IsolationLevel ?? isolationLevel;

		_gate = parent?._gate ?? new object();
		_termination = parent?._termination ?? new Scoper();

		if(parent != null)
		{
			lock(_gate)
			{
				parent.EnsureActive();
				(parent._children ??= []).Add(this);
			}
		}

		_current.Value = this;
	}
	#endregion

	#region 公共属性
	public static TransactionContext Current => _current.Value;
	public string Identifier { get; } = Guid.NewGuid().ToString("N");
	public IsolationLevel IsolationLevel { get; }
	public TransactionContext Parent { get; }
	public TransactionContext Root { get; }
	public TransactionStatus Status => _status;
	public bool IsCompletionRequested => _completion != null;
	/// <summary>获取根事务是否已登记数据库会话。事务终结后保留该值。</summary>
	public bool IsEnlisted => this.Root._enlisted;
	public bool IsRollbackOnly => this.Root._rollbackOnly;
	public bool IsCompleted => _completion?.IsCompleted == true;
	public Collections.Parameters Parameters => LazyInitializer.EnsureInitialized(ref _parameters);
	internal Transaction Transaction { get; }
	#endregion

	#region 公共方法
	/// <summary>在不继承当前环境事务的异步范围内执行指定操作。</summary>
	/// <param name="action">要执行的操作。</param>
	/// <returns>表示操作完成的任务。</returns>
	public static async ValueTask SuppressAsync(Func<ValueTask> action)
	{
		ArgumentNullException.ThrowIfNull(action);
		_current.Value = null;
		await action().ConfigureAwait(false);
	}

	/// <summary>为根事务登记唯一的数据库会话。</summary>
	/// <param name="enlistment">数据库会话的终结接口。</param>
	/// <returns>登记成功则返回 true。</returns>
	public bool Enlist(IEnlistment enlistment) => this.Enlist(enlistment, out _);
	public bool Enlist(IEnlistment enlistment, out EnlistmentContext context)
	{
		ArgumentNullException.ThrowIfNull(enlistment);

		lock(_gate)
		{
			if(this.Root._session != null || this.IsClosing())
			{
				context = null;
				return false;
			}

			this.Root._session = enlistment;
			this.Root._enlisted = true;
			context = new EnlistmentContext(this.Root, _termination);
			return true;
		}
	}

	public override string ToString() => $"{this.Identifier}({this.Status}/{this.IsolationLevel})";
	#endregion

	#region 内部方法
	// 只在首次捕获事件条件时分配等待源。已捕获的异步上下文也可能在根事务终结后才读取条件。
	internal IFeature GetCondition()
	{
		lock(_gate)
		{
			if(_condition != null)
				return _condition;

			var decision = _status == TransactionStatus.Active ?
				(_decision = new(TaskCreationOptions.RunContinuationsAsynchronously)).Task :
				Task.FromResult(_status == TransactionStatus.Committed);

			return _condition = Feature.Defer(new Completion<bool>(decision, _termination));
		}
	}

	internal IDisposable EnterActivity()
	{
		lock(_gate)
		{
			this.EnsureActive();
			_activities++;
			return new Activity(this);
		}
	}
	#endregion

	#region 私有方法
	private bool IsClosing() => this.IsCompletionRequested || this.Root.IsCompletionRequested ||
		(Current is { } current && ReferenceEquals(current.Root, this.Root) && current.IsCompletionRequested);

	private void EnsureActive()
	{
		if(this.IsClosing())
			throw new InvalidOperationException(Properties.Resources.Transaction_Inactive_Message);
	}

	private void Exit()
	{
		var current = _current.Value;

		if(current?.Root == this.Root && current.IsCompletionRequested)
		{
			while(current != null && current.IsCompletionRequested)
				current = current.Parent;

			_current.Value = current;
		}
	}
	#endregion

	#region 嵌套子类
	private sealed class Activity(TransactionContext root) : IDisposable
	{
		private TransactionContext _root = root;

		public void Dispose()
		{
			var context = Interlocked.Exchange(ref _root, null);

			if(context != null)
			{
				lock(context._gate)
					context._activities--;
			}
		}
	}
	#endregion
}
