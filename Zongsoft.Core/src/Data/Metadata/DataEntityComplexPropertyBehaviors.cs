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

namespace Zongsoft.Data.Metadata;

/// <summary>表示数据实体复合属性特性的枚举。</summary>
[Flags]
public enum DataEntityComplexPropertyBehaviors
{
	/// <summary>无</summary>
	None = 0,

	/// <summary>主表</summary>
	Principal = 1,

	/// <summary>存在当前实体的引用记录时，禁止直接或级联删除关联目标。</summary>
	Restricts = 2,
}
