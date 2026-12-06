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

namespace Zongsoft.Data.Common.Expressions;

/// <summary>表示按给定顺序执行，并在执行前统一应用特性的语句组。</summary>
/// <remarks>分组本身不生成 SQL，不建立事务；成员集合在构造时生成快照。</remarks>
public sealed class StatementGroup : StatementBase
{
	/// <summary>初始化语句组。</summary>
	/// <param name="statements">按执行顺序排列的语句。</param>
	public StatementGroup(IEnumerable<IStatementBase> statements)
	{
		ArgumentNullException.ThrowIfNull(statements);

		var members = statements.ToArray();
		if(Array.Exists(members, statement => statement == null))
			throw new ArgumentException(null, nameof(statements));

		this.Statements = Array.AsReadOnly(members);
	}

	/// <summary>获取组内按执行顺序排列的语句。</summary>
	public IReadOnlyList<IStatementBase> Statements { get; }
}
