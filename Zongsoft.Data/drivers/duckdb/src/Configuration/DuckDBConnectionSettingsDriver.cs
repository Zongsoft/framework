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

using System.Data.Common;

using DuckDB.NET.Data;

using Zongsoft.Configuration;

namespace Zongsoft.Data.DuckDB.Configuration;

public sealed class DuckDBConnectionSettingsDriver : ConnectionSettingsDriver<DuckDBConnectionSettings>
{
	#region 单例字段
	public static readonly DuckDBConnectionSettingsDriver Instance = new();
	#endregion

	#region 私有构造
	private DuckDBConnectionSettingsDriver() : base(DuckDBDriver.NAME) => DbProviderFactories.RegisterFactory(DuckDBDriver.NAME, DuckDBClientFactory.Instance);
	#endregion
}
