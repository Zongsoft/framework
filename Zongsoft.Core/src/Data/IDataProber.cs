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
using System.Collections.Generic;

namespace Zongsoft.Data;

/// <summary>提供指定驱动的脚本模式探查能力。</summary>
public interface IDataProber
{
	/// <summary>获取脚本对应的驱动名。</summary>
	string Driver { get; }

	/// <summary>探查脚本的参数与首个结果集，未声明数据变化性。</summary>
	/// <param name="script">指定方言的脚本。</param>
	/// <param name="cancellation">取消令牌。</param>
	/// <returns>匿名操作描述。</returns>
	ValueTask<Exploring.Procedure> ProbeAsync(string script, CancellationToken cancellation = default) =>
		this.ProbeAsync(null, script, null, cancellation);

	/// <summary>使用已知的参数声明辅助探查脚本。</summary>
	/// <param name="script">指定方言的脚本。</param>
	/// <param name="parameters">已知的参数声明。</param>
	/// <param name="cancellation">取消令牌。</param>
	/// <returns>匿名操作描述。</returns>
	ValueTask<Exploring.Procedure> ProbeAsync(string script, IEnumerable<Exploring.Procedure.Parameter> parameters, CancellationToken cancellation = default) =>
		this.ProbeAsync(null, script, parameters, cancellation);

	/// <summary>按指定的数据变化性探查脚本的参数与首个结果集。</summary>
	/// <param name="mutability">调用方声明的数据变化性，空值表示未知。</param>
	/// <param name="script">指定方言的脚本。</param>
	/// <param name="cancellation">取消令牌。</param>
	/// <returns>匿名操作描述。</returns>
	ValueTask<Exploring.Procedure> ProbeAsync(Metadata.DataCommandMutability? mutability, string script, CancellationToken cancellation) =>
		this.ProbeAsync(mutability, script, null, cancellation);

	/// <summary>按指定的数据变化性探查脚本的参数与首个结果集。</summary>
	/// <param name="mutability">调用方声明的数据变化性。空值表示未知，声明只读时驱动可通过受限查询获取字段。</param>
	/// <param name="script">指定方言的脚本。</param>
	/// <param name="parameters">已知的参数声明。</param>
	/// <param name="cancellation">取消令牌。</param>
	/// <returns>匿名操作描述。</returns>
	ValueTask<Exploring.Procedure> ProbeAsync(Metadata.DataCommandMutability? mutability, string script, IEnumerable<Exploring.Procedure.Parameter> parameters = null, CancellationToken cancellation = default);
}
