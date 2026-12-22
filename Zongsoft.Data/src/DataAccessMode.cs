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

namespace Zongsoft.Data;

/// <summary>定义数据源承担的路由职责。</summary>
[Flags]
public enum DataAccessMode
{
	/// <summary>读取数据。</summary>
	Read = 1,

	/// <summary>处理写入以及事务内的全部操作。</summary>
	Write = 2,

	/// <summary>读写数据。</summary>
	All = Read | Write,
}
