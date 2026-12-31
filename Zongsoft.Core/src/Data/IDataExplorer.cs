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

/// <summary>提供数据访问器中可见的逻辑数据对象和脚本探查器。</summary>
public interface IDataExplorer
{
	/// <summary>获取按驱动名称索引的脚本探查器集。</summary>
	DataProberCollection Probers { get; }

	/// <summary>按逻辑名称查找表或视图。</summary>
	/// <param name="name">名称或限定名称。</param>
	/// <param name="cancellation">取消令牌。</param>
	/// <returns>表格描述，未找到时为空。</returns>
	ValueTask<Exploring.Tablature> GetTablatureAsync(string name, CancellationToken cancellation = default);

	/// <summary>枚举当前映射中的表和视图。</summary>
	/// <param name="cancellation">取消令牌。</param>
	/// <returns>表格描述序列。</returns>
	IAsyncEnumerable<Exploring.Tablature> GetTablaturesAsync(CancellationToken cancellation = default);

	/// <summary>查找命名操作并按驱动能力获取结果模式。</summary>
	/// <param name="name">名称或限定名称。</param>
	/// <param name="cancellation">取消令牌。</param>
	/// <returns>操作描述，未找到时为空。</returns>
	ValueTask<Exploring.Procedure> GetProcedureAsync(string name, CancellationToken cancellation = default);

	/// <summary>枚举命名操作及其参数，不探查结果集。</summary>
	/// <param name="cancellation">取消令牌。</param>
	/// <returns>命名操作描述序列。</returns>
	IAsyncEnumerable<Exploring.Procedure> GetProceduresAsync(CancellationToken cancellation = default);
}
