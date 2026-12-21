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
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Runtime.ExceptionServices;

namespace Zongsoft.Data.Transactions;

/// <summary>保存一次事务终结的决议、实际状态及全部故障。</summary>
public sealed class TransactionCompletion
{
	#region 构造函数
	internal TransactionCompletion(TransactionContext context, EnlistmentPhase requested, EnlistmentPhase effective, bool rollbackOnly, Exception exception, EnlistmentResult[] enlistments, List<TransactionFailure> failures)
	{
		this.Identifier = context.Identifier;
		this.IsRoot = context.Parent == null;
		this.Status = context.Status;
		this.RequestedPhase = requested;
		this.EffectivePhase = effective;
		this.IsRollbackOnly = rollbackOnly;
		this.Exception = exception;
		this.Enlistments = Array.AsReadOnly(enlistments);
		this.Failures = failures?.AsReadOnly() ?? ReadOnlyCollection<TransactionFailure>.Empty;

		// 保存一次故障现场，重复或并发等待时不追加其他等待者的调用栈。
		if(this.GetError() is Exception error)
			this.Error = ExceptionDispatchInfo.Capture(error);
	}
	#endregion

	#region 公共属性
	/// <summary>获取当前事务范围的标识。</summary>
	public string Identifier { get; }

	/// <summary>获取当前范围的实际终结状态。资源清理和完成通知的故障不改变该状态。</summary>
	public TransactionStatus Status { get; }

	/// <summary>获取启动终结流程的首次请求。隐式处置请求回滚。</summary>
	public EnlistmentPhase RequestedPhase { get; }

	/// <summary>获取当前范围实际执行的决议。只能回滚的根事务收到提交请求时执行回滚。</summary>
	public EnlistmentPhase EffectivePhase { get; }

	/// <summary>获取一个值，指示当前范围是否为根事务。</summary>
	public bool IsRoot { get; }

	/// <summary>获取一个值，指示接受决议时根事务是否已被标记为只能回滚。</summary>
	public bool IsRollbackOnly { get; }

	/// <summary>获取启动终结的显式回滚请求所提供的业务异常，未提供时为空。该异常不参与事务状态判定。</summary>
	public Exception Exception { get; }

	/// <summary>获取按登记顺序排列的参与者结果。嵌套范围或未登记参与者时为空集合。</summary>
	public IReadOnlyList<EnlistmentResult> Enlistments { get; }

	/// <summary>获取参与者、决议与完成通知的故障，没有故障时为空集合。</summary>
	public IReadOnlyList<TransactionFailure> Failures { get; }

	/// <summary>获取一个值，指示终结期间是否记录了故障，包括清理和完成通知故障。</summary>
	public bool HasFailures => this.Failures.Count != 0;
	#endregion

	#region 内部成员
	internal ExceptionDispatchInfo Error { get; }
	internal TransactionException Conflict(EnlistmentPhase phase, Exception inner = null) => new(this, string.Format(Properties.Resources.Transaction_Decision_Message, phase, this.Status), inner);
	#endregion

	#region 私有方法
	private Exception GetError()
	{
		if(!this.HasFailures)
			return null;

		var errors = this.Failures.Where(failure => failure.IsPrimary).Select(failure => failure.Exception).ToList();

		if(errors.Count == 0)
			return null;

		if(this.Exception != null)
		{
			errors.RemoveAll(error => ReferenceEquals(error, this.Exception));
			errors.Insert(0, this.Exception);
		}

		var error = this.Exception == null && errors.Count == 1 ? errors[0] : new AggregateException(errors);

		// 决议接受后提供程序的取消异常不能被解释为提交前取消。
		if(this.Status == TransactionStatus.Partial || error is OperationCanceledException ||
		   this.Failures.Any(failure => failure.Kind == TransactionFailureKind.Decision))
			return this.Conflict(this.RequestedPhase, error);

		return error;
	}
	#endregion
}
