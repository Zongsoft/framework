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

using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.ClickHouse;

/// <summary>提供 ClickHouse 数据类型的映射方法。</summary>
public static class ClickHouseUtility
{
	public static string GetDataType(IDataEntityProperty property) => GetDataType(property as IDataEntitySimplexProperty);
	public static string GetDataType(IDataEntitySimplexProperty property)
	{
		if(property == null)
			throw new DataAccessException(ClickHouseDriver.NAME, -1);

		var type = GetDataType(property.Type, property.Length, property.Precision, property.Scale, property.Nullable && !property.Type.IsArray);
		return property.Type.IsArray ? $"Array({type})" : type;
	}

	internal static string GetParameterType(ParameterExpression parameter)
	{
		if(parameter.Field?.Token.Property is IDataEntitySimplexProperty property)
			return GetDataType(property);

		var type = parameter.Type;
		var nullable = parameter.Value is null or DBNull;

		if(type.IsArray)
			return $"Array({GetDataType(type, 0, 18, 2, false)})";

		// 筛选值没有字段精度元数据，按实际小数位绑定，避免在比较前被截断。
		if(type.DbType is DbType.Decimal or DbType.Currency or DbType.VarNumeric && parameter.Value is decimal number)
			return $"Decimal(38,{number.Scale})";

		if(type.DbType == DbType.DateTimeOffset ||
			type.DbType is DbType.DateTime or DbType.DateTime2 && parameter.Value is DateTime { Kind: DateTimeKind.Utc } or DateTimeOffset)
			return nullable ? "Nullable(DateTime64(7,'UTC'))" : "DateTime64(7,'UTC')";

		if(type.DbType is DbType.DateTime or DbType.DateTime2)
			return nullable ? "Nullable(DateTime64(7))" : "DateTime64(7)";

		return GetDataType(type, 0, 18, 2, nullable);
	}

	public static string GetDataType(DbType dbType, int length, int precision, int scale, bool nullable)
	{
		var type = dbType switch
		{
			DbType.Byte => "UInt8",
			DbType.SByte => "Int8",
			DbType.Int16 => "Int16",
			DbType.Int32 => "Int32",
			DbType.Int64 => "Int64",
			DbType.UInt16 => "UInt16",
			DbType.UInt32 => "UInt32",
			DbType.UInt64 => "UInt64",
			DbType.Single => "Float32",
			DbType.Double => "Float64",
			DbType.Decimal or DbType.Currency or DbType.VarNumeric => precision > 0 ? $"Decimal({precision},{scale})" : "Decimal(18,2)",
			DbType.String or DbType.AnsiString or DbType.Xml => "String",
			DbType.StringFixedLength or DbType.AnsiStringFixedLength => length > 0 ? $"FixedString({length})" : "String",
			DbType.DateTime or DbType.DateTime2 or DbType.DateTimeOffset => "DateTime",
			DbType.Date => "Date",
			DbType.Time => "Time",
			DbType.Guid => "UUID",
			DbType.Boolean => "Bool",
			DbType.Binary => "Array(UInt8)",
			_ => "Object",
		};

		return nullable && dbType != DbType.Binary ? $"Nullable({type})" : type;
	}
}
