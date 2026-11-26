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

namespace Zongsoft.Quantities;

/// <summary>提供单位换算。</summary>
public interface IUnitConverter
{
	/// <summary>将数量换算为目标单位；规则不适用时返回空值。</summary>
	/// <param name="quantity">来源数值及单位。</param>
	/// <param name="unit">目标单位。</param>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>换算结果，缺少适用规则时为空。</returns>
	ValueTask<Quantity?> ConvertAsync(Quantity quantity, IUnit unit, CancellationToken cancellation = default);
}
