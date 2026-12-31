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
using System.Collections;
using System.Collections.Generic;

using Npgsql;
using NpgsqlTypes;

using Zongsoft.Data.Exploring;

namespace Zongsoft.Data.PostgreSql;

internal static class PostgreSqlUtility
{
	#region 结果字段
	internal static Field GetField(DbColumn column)
	{
		var name = (column as Npgsql.Schema.NpgsqlDbColumn)?.PostgresType?.InternalName ?? column.DataTypeName;
		return column.ToField(GetFieldType(name, column.DataType));
	}

	internal static DataType GetFieldType(string name, Type fallback = null)
	{
		if(name != null && (name.StartsWith('_') || name.EndsWith("[]", StringComparison.Ordinal)))
		{
			var element = GetFieldType(name.StartsWith('_') ? name[1..] : name[..^2], fallback?.GetElementType());
			return DataType.Get($"{element.Name}[]");
		}

		return GetScalarType(name) ?? DataType.Get(fallback) ?? DataType.Object;
	}

	private static DataType GetScalarType(string type) => type switch
	{
		"bool" => DataType.Boolean,
		"int2" => DataType.Int16,
		"int4" => DataType.Int32,
		"int8" => DataType.Int64,
		"float4" => DataType.Single,
		"float8" => DataType.Double,
		"numeric" => DataType.Decimal,
		"text" or "varchar" or "bpchar" => DataType.String,
		"date" => DataType.Date,
		"time" => DataType.Time,
		"timestamp" => DataType.DateTime,
		"timestamptz" or "timestamp with time zone" => DataType.DateTimeOffset,
		"bytea" => DataType.Binary,
		"uuid" => DataType.Guid,
		"json" or "jsonb" => DataType.Json,
		"xml" => DataType.Xml,
		"money" => DataType.Currency,
		_ => null,
	};
	#endregion

	#region 类型转换
	internal static object GetTimestamp(object value, bool withTimeZone) => value switch
	{
		null or DBNull => DBNull.Value,
		DateTime timestamp when !withTimeZone => DateTime.SpecifyKind(timestamp, DateTimeKind.Unspecified),
		DateTime timestamp => timestamp.ToUniversalTime(),
		DateTimeOffset timestamp when withTimeZone => timestamp.UtcDateTime,
		_ => value,
	};

	public static NpgsqlDbType GetDataType(this DbType dbType) => dbType switch
	{
		DbType.AnsiString => NpgsqlDbType.Varchar,
		DbType.AnsiStringFixedLength => NpgsqlDbType.Char,
		DbType.String => NpgsqlDbType.Varchar,
		DbType.StringFixedLength => NpgsqlDbType.Char,
		DbType.Binary => NpgsqlDbType.Bytea,
		DbType.Boolean => NpgsqlDbType.Boolean,
		DbType.Byte => NpgsqlDbType.Smallint,
		DbType.SByte => NpgsqlDbType.Smallint,
		DbType.Date => NpgsqlDbType.Date,
		DbType.DateTime => NpgsqlDbType.Timestamp,
		DbType.DateTime2 => NpgsqlDbType.Timestamp,
		DbType.DateTimeOffset => NpgsqlDbType.TimestampTz,
		DbType.Guid => NpgsqlDbType.Uuid,
		DbType.Int16 => NpgsqlDbType.Smallint,
		DbType.Int32 => NpgsqlDbType.Integer,
		DbType.Int64 => NpgsqlDbType.Bigint,
		DbType.Time => NpgsqlDbType.Time,
		DbType.UInt16 => NpgsqlDbType.Smallint,
		DbType.UInt32 => NpgsqlDbType.Integer,
		DbType.UInt64 => NpgsqlDbType.Bigint,
		DbType.Currency => NpgsqlDbType.Money,
		DbType.Decimal => NpgsqlDbType.Numeric,
		DbType.Double => NpgsqlDbType.Double,
		DbType.Single => NpgsqlDbType.Real,
		DbType.VarNumeric => NpgsqlDbType.Numeric,
		DbType.Xml => NpgsqlDbType.Xml,
		DbType.Object => NpgsqlDbType.Unknown,
		_ => throw new DataException(string.Format(Properties.Resources.ExpressionVisitor_DataTypeUnsupported_Message, dbType)),
	};

	public static NpgsqlDbType GetDataType(this DataType type)
	{
		var dbType = type.DbType == DbType.Object ? Enum.Parse<NpgsqlDbType>(type.Name, true) : type.DbType.GetDataType();
		return type.IsArray ? NpgsqlDbType.Array | dbType : dbType;
	}

	public static bool IsArrayType(this NpgsqlDbType dbType, out NpgsqlDbType elementType)
	{
		if((dbType & NpgsqlDbType.Array) == NpgsqlDbType.Array)
		{
			elementType = dbType & ~NpgsqlDbType.Array;
			return true;
		}

		elementType = dbType;
		return false;
	}

	public static bool IsRangeType(this NpgsqlDbType dbType, out NpgsqlDbType elementType)
	{
		if((dbType & NpgsqlDbType.Range) == NpgsqlDbType.Range)
		{
			elementType = dbType & ~NpgsqlDbType.Range;
			return true;
		}

		elementType = dbType;
		return false;
	}

	public static bool IsMultirangeType(this NpgsqlDbType dbType, out NpgsqlDbType elementType)
	{
		if((dbType & NpgsqlDbType.Multirange) == NpgsqlDbType.Multirange)
		{
			elementType = dbType & ~NpgsqlDbType.Multirange;
			return true;
		}

		elementType = dbType;
		return false;
	}

	public static Type AsType(this NpgsqlDbType dbType)
	{
		if(IsArrayType(dbType, out var elementType))
		{
			var elementClrType = AsType(elementType);
			return elementClrType.MakeArrayType();
		}

		if(IsRangeType(dbType, out elementType))
		{
			var elementClrType = AsType(elementType);
			return typeof(NpgsqlRange<>).MakeGenericType(elementClrType);
		}

		if(IsMultirangeType(dbType, out elementType))
		{
			var elementClrType = AsType(elementType);
			return typeof(NpgsqlRange<>).MakeGenericType(elementClrType).MakeArrayType();
		}

		var type = GetTypeFormDbType(dbType);

		if(type != null)
			return type;

		if(dbType == NpgsqlDbType.Cidr)
		{
#if NET8_0_OR_GREATER
			return typeof(System.Net.IPAddress);
#else
			return typeof(ValueTuple<System.Net.IPAddress, int>);
#endif
		}

		/*
		 * Refcursor, Int2Vector, Regtype, PgLsn
		 * Geometry, Geography
		 * LTree, LQuery, LTxtQuery
		 */
		return typeof(object);

		static Type GetTypeFormDbType(NpgsqlDbType dbType) => dbType switch
		{
			NpgsqlDbType.Bigint => typeof(long),
			NpgsqlDbType.Double => typeof(double),
			NpgsqlDbType.Integer => typeof(int),
			NpgsqlDbType.Numeric => typeof(decimal),
			NpgsqlDbType.Real => typeof(float),
			NpgsqlDbType.Smallint => typeof(short),
			NpgsqlDbType.Money => typeof(decimal),
			NpgsqlDbType.Boolean => typeof(bool),
			NpgsqlDbType.Bytea => typeof(byte[]),

			NpgsqlDbType.Bit => typeof(BitArray),
			NpgsqlDbType.Varbit => typeof(BitArray),

			NpgsqlDbType.Box => typeof(NpgsqlBox),
			NpgsqlDbType.Circle => typeof(NpgsqlCircle),
			NpgsqlDbType.Line => typeof(NpgsqlLine),
			NpgsqlDbType.LSeg => typeof(NpgsqlLSeg),
			NpgsqlDbType.Path => typeof(NpgsqlPath),
			NpgsqlDbType.Point => typeof(NpgsqlPoint),
			NpgsqlDbType.Polygon => typeof(NpgsqlPolygon),

			NpgsqlDbType.Char => typeof(string),
			NpgsqlDbType.Text => typeof(string),
			NpgsqlDbType.Varchar => typeof(string),
			NpgsqlDbType.Name => typeof(string),
			NpgsqlDbType.Citext => typeof(string),   // Extension type
			NpgsqlDbType.InternalChar => typeof(byte),

			NpgsqlDbType.Date => typeof(DateOnly),
			NpgsqlDbType.Time => typeof(TimeOnly),
			NpgsqlDbType.Timestamp => typeof(DateTime),
			NpgsqlDbType.TimestampTz => typeof(DateTimeOffset),
			NpgsqlDbType.Interval => typeof(TimeSpan),
			NpgsqlDbType.TimeTz => typeof(DateTimeOffset),

			NpgsqlDbType.Uuid => typeof(Guid),
			NpgsqlDbType.Xml => typeof(string),

			NpgsqlDbType.Json => typeof(string),
			NpgsqlDbType.Jsonb => typeof(string),
			NpgsqlDbType.JsonPath => typeof(string),

			NpgsqlDbType.Inet => typeof(System.Net.IPAddress),
			NpgsqlDbType.MacAddr => typeof(System.Net.NetworkInformation.PhysicalAddress),
			NpgsqlDbType.MacAddr8 => typeof(System.Net.NetworkInformation.PhysicalAddress),

			NpgsqlDbType.TsVector => typeof(NpgsqlTsVector),
			NpgsqlDbType.TsQuery => typeof(NpgsqlTsQuery),
			NpgsqlDbType.Regconfig => typeof(object),

			NpgsqlDbType.Oid => typeof(uint),
			NpgsqlDbType.Xid => typeof(uint),
			NpgsqlDbType.Xid8 => typeof(ulong),
			NpgsqlDbType.Cid => typeof(uint),
			NpgsqlDbType.Tid => typeof(NpgsqlTid),
			NpgsqlDbType.Oidvector => typeof(uint[]),

			NpgsqlDbType.Hstore => typeof(Dictionary<string, string>), // Extension type
			NpgsqlDbType.Unknown => typeof(object),
			_ => null,
		};
	}
	#endregion
}
