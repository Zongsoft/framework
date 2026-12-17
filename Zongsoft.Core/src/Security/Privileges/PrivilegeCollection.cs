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
using System.Collections.ObjectModel;

namespace Zongsoft.Security.Privileges;

/// <summary>表示按权限名称检索且忽略名称大小写的权限集合。</summary>
public class PrivilegeCollection() : KeyedCollection<string, Privilege>(StringComparer.OrdinalIgnoreCase)
{
	protected override string GetKeyForItem(Privilege privilege) => privilege.Name;
}
