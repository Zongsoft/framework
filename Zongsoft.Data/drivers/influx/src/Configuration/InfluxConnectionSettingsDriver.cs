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

using Zongsoft.Configuration;

namespace Zongsoft.Data.Influx.Configuration;

public sealed class InfluxConnectionSettingsDriver : ConnectionSettingsDriver<InfluxConnectionSettings>
{
	#region 单例字段
	public static readonly InfluxConnectionSettingsDriver Instance = new();
	#endregion

	#region 私有构造
	private InfluxConnectionSettingsDriver() : base(InfluxDriver.NAME) => DbProviderFactories.RegisterFactory(InfluxDriver.NAME, new Factory());
	#endregion

	#region 嵌套子类
	private sealed class Factory : DbProviderFactory
	{
		public override DbConnection CreateConnection() => new Common.InfluxConnection();
		public override DbCommand CreateCommand() => new Common.InfluxCommand();
		public override DbParameter CreateParameter() => new Common.InfluxParameter();
		public override DbConnectionStringBuilder CreateConnectionStringBuilder() => new Common.InfluxConnectionStringBuilder();
	}
	#endregion
}
