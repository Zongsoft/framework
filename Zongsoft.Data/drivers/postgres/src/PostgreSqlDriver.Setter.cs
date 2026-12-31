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
			var dbType = (type?.DbType ?? parameter.DbType) switch
			{
				DbType.UInt16 => DbType.Int16,
				DbType.UInt32 => DbType.Int32,
				DbType.UInt64 => DbType.Int64,
				var other => other,
			};

			if(parameter is NpgsqlParameter native)
			{
				// 二次绑定未传声明时沿用命令构建时确定的原生类型。
				if(type != null && type != DataType.Object)
					native.NpgsqlDbType = GetParameterType(type);

				var nativeType = native.NpgsqlDbType;
				if(nativeType.IsArrayType(out _) || nativeType == NpgsqlDbType.Interval)
				{
					native.Value = value ?? DBNull.Value;
					return;
				}

				// Npgsql 将 timestamptz 的 DbType 报告为 DateTime。
				if(nativeType == NpgsqlDbType.TimestampTz)
					dbType = DbType.DateTimeOffset;
			}
			else
				parameter.DbType = dbType == DbType.DateTime2 ? DbType.DateTime : dbType;

			parameter.Value = dbType is DbType.DateTime or DbType.DateTime2 or DbType.DateTimeOffset ?
				PostgreSqlUtility.GetTimestamp(value, dbType == DbType.DateTimeOffset) : dbType.ConvertValue(value);
		}

		private static NpgsqlDbType GetParameterType(DataType type)
		{
			if(type == DataType.Json)
				return NpgsqlDbType.Json;
			if(type.DbType == DbType.String)
				return type.IsArray ? NpgsqlDbType.Array | NpgsqlDbType.Text : NpgsqlDbType.Text;

			return type.GetDataType();
		}
	}
}
