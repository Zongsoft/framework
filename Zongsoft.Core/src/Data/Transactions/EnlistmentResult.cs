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

namespace Zongsoft.Data.Transactions;

/// <summary>表示参与者实际接受的终结决议及执行结果。</summary>
public sealed class EnlistmentResult
{
	#region 构造函数
	/// <summary>初始化参与者的终结结果。</summary>
	/// <param name="phase">参与者实际接受的提交、回滚或中止决议。</param>
	/// <param name="status">事务的终结状态。未涉及实际事务时为空，无法确认结果时使用 <see cref="TransactionStatus.Undetermined" />。</param>
	/// <param name="source">参与者的来源标识，未提供时为空。</param>
	/// <param name="failures">终结期间的故障序列。构造时按顺序复制，空值视为没有故障。</param>
	/// <exception cref="ArgumentOutOfRangeException">指定的决议或状态不是有效的终结决议或终结状态。</exception>
	/// <exception cref="ArgumentException"><paramref name="failures" /> 包含空元素。</exception>
	public EnlistmentResult(EnlistmentPhase phase, TransactionStatus? status, string source = null, IEnumerable<TransactionFailure> failures = null)
	{
		if(phase is not (EnlistmentPhase.Commit or EnlistmentPhase.Rollback or EnlistmentPhase.Abort))
			throw new ArgumentOutOfRangeException(nameof(phase));

		if(status.HasValue && (status == TransactionStatus.Active || !Enum.IsDefined(status.Value)))
			throw new ArgumentOutOfRangeException(nameof(status));

		this.Phase = phase;
		this.Status = status;
		this.Source = source;
		this.Failures = failures == null ? [] : Array.AsReadOnly(failures.ToArray());

		if(this.Failures.Contains(null))
			throw new ArgumentException(null, nameof(failures));
	}
	#endregion

	#region 公共属性
	/// <summary>获取参与者实际接受的终结决议。</summary>
	public EnlistmentPhase Phase { get; }

	/// <summary>获取实际事务状态。空值表示没有实际事务参与，未知结果应使用 <see cref="TransactionStatus.Undetermined" />。</summary>
	public TransactionStatus? Status { get; }

	/// <summary>获取参与者的来源标识，未提供时为空。</summary>
	public string Source { get; }

	/// <summary>获取参与者在终结期间记录的故障，没有故障时为空集合。</summary>
	public IReadOnlyList<TransactionFailure> Failures { get; }

	/// <summary>获取一个值，指示参与者在终结期间是否记录了故障。</summary>
	public bool HasFailures => this.Failures.Count != 0;
	#endregion
}
