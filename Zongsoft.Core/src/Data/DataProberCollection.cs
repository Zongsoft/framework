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
using System.Collections.Generic;

namespace Zongsoft.Data;

/// <summary>表示按驱动名称查找的脚本探查器集。</summary>
public sealed class DataProberCollection : Collections.ReadOnlyNamedCollection<IDataProber>
{
	/// <summary>创建脚本探查器集。</summary>
	/// <param name="probers">每个驱动对应一个探查器。</param>
	public DataProberCollection(IEnumerable<IDataProber> probers) : base(probers, static prober => prober.Driver) { }
}
