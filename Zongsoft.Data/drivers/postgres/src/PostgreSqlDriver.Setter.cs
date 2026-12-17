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
using System.Data;
using System.Data.Common;

using Npgsql;
using NpgsqlTypes;

using Zongsoft.Data.Common;

namespace Zongsoft.Data.PostgreSql;

partial class PostgreSqlDriver
{
	private sealed class PostgreSqlSetter : IDataParameterSetter
	{
		public void SetValue(DbParameter parameter, object value, DataType type = null)
		{
			var dbType = type == null ? parameter.DbType : type.DbType;

			//timestamp without time zone 按字面值存取，不转换时区。
			if(dbType is DbType.DateTime or DbType.DateTime2 or DbType.DateTimeOffset)
			{
				if(parameter is NpgsqlParameter timestamp)
					timestamp.NpgsqlDbType = dbType.GetDataType();
				else
					parameter.DbType = dbType == DbType.DateTime2 ? DbType.DateTime : dbType;

				parameter.Value = PostgreSqlUtility.GetTimestamp(value, dbType == DbType.DateTimeOffset);
				return;
			}

			if(dbType == DbType.Object && parameter is NpgsqlParameter interval &&
				(type == null ? interval.NpgsqlDbType == NpgsqlDbType.Interval : string.Equals(type.Name, "interval", StringComparison.OrdinalIgnoreCase)))
			{
				interval.NpgsqlDbType = NpgsqlDbType.Interval;
				interval.Value = value ?? DBNull.Value;
				return;
			}

			dbType = dbType switch
			{
				DbType.UInt16 => DbType.Int16,
				DbType.UInt32 => DbType.Int32,
				DbType.UInt64 => DbType.Int64,
				_ => dbType,
			};

			parameter.DbType = dbType;
			parameter.Value = dbType.ConvertValue(value);
		}
	}
}
