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

using Microsoft.Data.Sqlite;

using Zongsoft.Configuration;

namespace Zongsoft.Data.SQLite.Configuration;

public sealed class SQLiteConnectionSettingsDriver : ConnectionSettingsDriver<SQLiteConnectionSettings>
{
	#region 单例字段
	public static readonly SQLiteConnectionSettingsDriver Instance = new();
	#endregion

	#region 私有构造
	private SQLiteConnectionSettingsDriver() : base(SQLiteDriver.NAME) => DbProviderFactories.RegisterFactory(SQLiteDriver.NAME, SqliteFactory.Instance);
	#endregion
}
