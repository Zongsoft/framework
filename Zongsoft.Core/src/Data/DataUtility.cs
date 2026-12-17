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

namespace Zongsoft.Data;

public static class DataUtility
{
	public static Type AsType(this DbType dbType) => dbType switch
	{
		DbType.String or DbType.StringFixedLength or DbType.AnsiString or DbType.AnsiStringFixedLength or DbType.Xml => typeof(string),
		DbType.Int16 => typeof(short),
		DbType.Int32 => typeof(int),
		DbType.Int64 => typeof(long),
		DbType.UInt16 => typeof(ushort),
		DbType.UInt32 => typeof(uint),
		DbType.UInt64 => typeof(ulong),
		DbType.Byte => typeof(byte),
		DbType.SByte => typeof(sbyte),
		DbType.Binary => typeof(byte[]),
		DbType.Boolean => typeof(bool),
		DbType.Currency or DbType.Decimal => typeof(decimal),
		DbType.Double or DbType.VarNumeric => typeof(double),
		DbType.Single => typeof(float),
		DbType.Date or DbType.Time or DbType.DateTime or DbType.DateTime2 => typeof(DateTime),
		DbType.DateTimeOffset => typeof(DateTimeOffset),
		DbType.Guid => typeof(Guid),
		DbType.Object => typeof(object),
		_ => throw new NotSupportedException(string.Format(Properties.Resources.DataType_InvalidDbType_Message, dbType)),
	};

	/// <summary>将指定的值转换为数据库类型对应的值。</summary>
	/// <param name="dbType">目标数据库类型。</param>
	/// <param name="value">要转换的值。</param>
	/// <returns>空值返回 <see cref="DBNull.Value"/>。日期和日内时刻分别返回 <see cref="DateOnly"/> 和 <see cref="TimeOnly"/>，其他类型返回相应的转换结果。</returns>
	/// <remarks>从带偏移量的日期时间提取日期或时刻时，保留其本地日期和时刻。转换为日内时刻的时长必须在一天以内且不为负数。</remarks>
	public static object ConvertValue(this DbType dbType, object value)
	{
		if(value is null or DBNull)
			return DBNull.Value;

		return dbType switch
		{
			DbType.Date => GetDate(value),
			DbType.Time => GetTime(value),
			DbType.DateTimeOffset when value is DateTime { Kind: DateTimeKind.Utc } timestamp => new DateTimeOffset(timestamp),
			_ => Zongsoft.Common.Convert.ConvertValue(value, dbType.AsType()),
		};
	}

	public static bool IsNumeric(this DbType dbType) => IsInteger(dbType) || IsFloating(dbType);

	public static bool IsFloating(this DbType dbType) => dbType switch
	{
		DbType.Single => true,
		DbType.Double => true,
		DbType.Decimal => true,
		DbType.Currency => true,
		_ => false,
	};

	public static bool IsInteger(this DbType dbType) => dbType switch
	{
		DbType.Byte => true,
		DbType.SByte => true,
		DbType.Int16 => true,
		DbType.Int32 => true,
		DbType.Int64 => true,
		DbType.UInt16 => true,
		DbType.UInt32 => true,
		DbType.UInt64 => true,
		_ => false,
	};

	/// <summary>组合限定名。</summary>
	/// <param name="name">指定的名称。</param>
	/// <param name="namespace">指定的命名空间。</param>
	/// <returns>返回组合的限定名，如果 <paramref name="namespace"/> 参数为空(<c>null</c>)或全空白字符则忽略它。</returns>
	public static string Qualify(ReadOnlySpan<char> name, ReadOnlySpan<char> @namespace) =>
		@namespace.IsEmpty || @namespace.IsWhiteSpace() ? name.Trim().ToString() : $"{@namespace.Trim()}.{name.Trim()}";

	/// <summary>解构限定名。</summary>
	/// <param name="qualifiedName">指定的限定名。</param>
	/// <returns>返回解构后的元组（名称,命名空间）。</returns>
	public static (string name, string @namespace) Qualify(ReadOnlySpan<char> qualifiedName)
	{
		if(qualifiedName.IsEmpty)
			return default;

		var index = qualifiedName.LastIndexOf('.');
		return index > 0 ?
			(qualifiedName[(index + 1)..].Trim().ToString(), qualifiedName[..index].Trim().ToString()) :
			(qualifiedName.Trim().ToString(), null);
	}

	private static DateOnly GetDate(object value) => value switch
	{
		DateOnly date => date,
		DateTime date => DateOnly.FromDateTime(date),
		DateTimeOffset date => DateOnly.FromDateTime(date.DateTime),
		_ => Zongsoft.Common.Convert.ConvertValue<DateOnly>(value),
	};

	private static TimeOnly GetTime(object value) => value switch
	{
		TimeOnly time => time,
		TimeSpan time => TimeOnly.FromTimeSpan(time),
		DateTime time => TimeOnly.FromDateTime(time),
		DateTimeOffset time => TimeOnly.FromDateTime(time.DateTime),
		_ => Zongsoft.Common.Convert.ConvertValue<TimeOnly>(value),
	};
}
