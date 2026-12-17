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
using System.Collections.Generic;

namespace Zongsoft.Data;

/// <summary>关于数据记录接口的扩展方法类。</summary>
public static class DataRecordExtension
{
	#region 静态构造
	static DataRecordExtension()
	{
		RecordGetterTemplate<bool>.Get = new Func<IDataRecord, int, bool>((record, ordinal) => record.GetBoolean(ordinal));
		RecordGetterTemplate<bool?>.Get = new Func<IDataRecord, int, bool?>((record, ordinal) => record.IsDBNull(ordinal) ? null : record.GetBoolean(ordinal));

		RecordGetterTemplate<char>.Get = new Func<IDataRecord, int, char>((record, ordinal) => record.GetChar(ordinal));
		RecordGetterTemplate<char?>.Get = new Func<IDataRecord, int, char?>((record, ordinal) => record.IsDBNull(ordinal) ? null : record.GetChar(ordinal));
		RecordGetterTemplate<char[]>.Get = new Func<IDataRecord, int, char[]>((record, ordinal) => record.IsDBNull(ordinal) ? null : record.GetValue(ordinal) as char[]);
		RecordGetterTemplate<IEnumerable<char>>.Get = new Func<IDataRecord, int, IEnumerable<char>>((record, ordinal) => record.IsDBNull(ordinal) ? null : record.GetValue(ordinal) as IEnumerable<char>);

		RecordGetterTemplate<byte>.Get = new Func<IDataRecord, int, byte>((record, ordinal) => record.GetByte(ordinal));
		RecordGetterTemplate<byte?>.Get = new Func<IDataRecord, int, byte?>((record, ordinal) => record.IsDBNull(ordinal) ? null : record.GetByte(ordinal));
		RecordGetterTemplate<byte[]>.Get = new Func<IDataRecord, int, byte[]>((record, ordinal) => record.IsDBNull(ordinal) ? null : record.GetValue(ordinal) as byte[]);
		RecordGetterTemplate<IEnumerable<byte>>.Get = new Func<IDataRecord, int, IEnumerable<byte>>((record, ordinal) => record.IsDBNull(ordinal) ? null : record.GetValue(ordinal) as IEnumerable<byte>);

		RecordGetterTemplate<sbyte>.Get = new Func<IDataRecord, int, sbyte>((record, ordinal) => (sbyte)Convert.ChangeType(record.GetValue(ordinal), typeof(sbyte)));
		RecordGetterTemplate<sbyte?>.Get = new Func<IDataRecord, int, sbyte?>((record, ordinal) => record.IsDBNull(ordinal) ? null : (sbyte)Convert.ChangeType(record.GetValue(ordinal), typeof(sbyte)));
		RecordGetterTemplate<short>.Get = new Func<IDataRecord, int, short>((record, ordinal) => record.GetInt16(ordinal));
		RecordGetterTemplate<short?>.Get = new Func<IDataRecord, int, short?>((record, ordinal) => record.IsDBNull(ordinal) ? null : record.GetInt16(ordinal));
		RecordGetterTemplate<ushort>.Get = new Func<IDataRecord, int, ushort>((record, ordinal) => (ushort)Convert.ChangeType(record.GetValue(ordinal), typeof(ushort)));
		RecordGetterTemplate<ushort?>.Get = new Func<IDataRecord, int, ushort?>((record, ordinal) => record.IsDBNull(ordinal) ? null : (ushort)Convert.ChangeType(record.GetValue(ordinal), typeof(ushort)));
		RecordGetterTemplate<int>.Get = new Func<IDataRecord, int, int>((record, ordinal) => record.GetInt32(ordinal));
		RecordGetterTemplate<int?>.Get = new Func<IDataRecord, int, int?>((record, ordinal) => record.IsDBNull(ordinal) ? null : record.GetInt32(ordinal));
		RecordGetterTemplate<uint>.Get = new Func<IDataRecord, int, uint>((record, ordinal) => (uint)Convert.ChangeType(record.GetValue(ordinal), typeof(uint)));
		RecordGetterTemplate<uint?>.Get = new Func<IDataRecord, int, uint?>((record, ordinal) => record.IsDBNull(ordinal) ? null : (uint)Convert.ChangeType(record.GetValue(ordinal), typeof(uint)));
		RecordGetterTemplate<long>.Get = new Func<IDataRecord, int, long>((record, ordinal) => record.GetInt64(ordinal));
		RecordGetterTemplate<long?>.Get = new Func<IDataRecord, int, long?>((record, ordinal) => record.IsDBNull(ordinal) ? null : record.GetInt64(ordinal));
		RecordGetterTemplate<ulong>.Get = new Func<IDataRecord, int, ulong>((record, ordinal) => (ulong)Convert.ChangeType(record.GetValue(ordinal), typeof(ulong)));
		RecordGetterTemplate<ulong?>.Get = new Func<IDataRecord, int, ulong?>((record, ordinal) => record.IsDBNull(ordinal) ? null : (ulong)Convert.ChangeType(record.GetValue(ordinal), typeof(ulong)));

		RecordGetterTemplate<decimal>.Get = new Func<IDataRecord, int, decimal>((record, ordinal) => record.GetDecimal(ordinal));
		RecordGetterTemplate<decimal?>.Get = new Func<IDataRecord, int, decimal?>((record, ordinal) => record.IsDBNull(ordinal) ? null : record.GetDecimal(ordinal));
		RecordGetterTemplate<double>.Get = new Func<IDataRecord, int, double>((record, ordinal) => record.GetDouble(ordinal));
		RecordGetterTemplate<double?>.Get = new Func<IDataRecord, int, double?>((record, ordinal) => record.IsDBNull(ordinal) ? null : record.GetDouble(ordinal));
		RecordGetterTemplate<float>.Get = new Func<IDataRecord, int, float>((record, ordinal) => record.GetFloat(ordinal));
		RecordGetterTemplate<float?>.Get = new Func<IDataRecord, int, float?>((record, ordinal) => record.IsDBNull(ordinal) ? null : record.GetFloat(ordinal));

		RecordGetterTemplate<DateOnly>.Get = GetDate;
		RecordGetterTemplate<DateOnly?>.Get = (record, ordinal) => record.IsDBNull(ordinal) ? null : GetDate(record, ordinal);
		RecordGetterTemplate<TimeOnly>.Get = GetTime;
		RecordGetterTemplate<TimeOnly?>.Get = (record, ordinal) => record.IsDBNull(ordinal) ? null : GetTime(record, ordinal);

		RecordGetterTemplate<TimeSpan>.Get = GetDuration;
		RecordGetterTemplate<TimeSpan?>.Get = (record, ordinal) => record.IsDBNull(ordinal) ? null : GetDuration(record, ordinal);

		RecordGetterTemplate<DateTime>.Get = new Func<IDataRecord, int, DateTime>((record, ordinal) => record.GetDateTime(ordinal));
		RecordGetterTemplate<DateTime?>.Get = new Func<IDataRecord, int, DateTime?>((record, ordinal) => record.IsDBNull(ordinal) ? null : record.GetDateTime(ordinal));
		RecordGetterTemplate<DateTimeOffset>.Get = GetDateTimeOffset;
		RecordGetterTemplate<DateTimeOffset?>.Get = (record, ordinal) => record.IsDBNull(ordinal) ? null : GetDateTimeOffset(record, ordinal);

		RecordGetterTemplate<Guid>.Get = new Func<IDataRecord, int, Guid>((record, ordinal) => record.GetGuid(ordinal));
		RecordGetterTemplate<Guid?>.Get = new Func<IDataRecord, int, Guid?>((record, ordinal) => record.IsDBNull(ordinal) ? null : record.GetGuid(ordinal));

		RecordGetterTemplate<string>.Get = new Func<IDataRecord, int, string>((record, ordinal) => record.IsDBNull(ordinal) ? null : record.GetString(ordinal));
		RecordGetterTemplate<object>.Get = new Func<IDataRecord, int, object>((record, ordinal) => record.IsDBNull(ordinal) ? null : record.GetValue(ordinal));
	}
	#endregion

	#region 扩展方法
	/// <summary>按指定的目标类型读取字段值。</summary>
	/// <typeparam name="T">目标类型。可空类型在字段为数据库空值时返回 <c>null</c>。</typeparam>
	/// <param name="record">要读取的数据记录。</param>
	/// <param name="ordinal">从零开始的字段序号。</param>
	/// <returns>指定字段的值。</returns>
	public static T GetValue<T>(this IDataRecord record, int ordinal) => RecordGetterTemplate<T>.Get(record, ordinal);

	/// <summary>按数据库类型读取字段值。</summary>
	/// <param name="record">要读取的数据记录。</param>
	/// <param name="ordinal">从零开始的字段序号。</param>
	/// <param name="type">字段的数据库类型。</param>
	/// <param name="nullable">指示是否将数据库空值作为 <c>null</c> 返回。</param>
	/// <returns>指定字段的值。日期和时刻分别返回 <see cref="DateOnly" /> 和 <see cref="TimeOnly" />。</returns>
	public static object GetValue(this IDataRecord record, int ordinal, DbType type, bool nullable = false)
	{
		if(nullable && record.IsDBNull(ordinal))
			return null;

		return type switch
		{
			DbType.String or
			DbType.AnsiString or
			DbType.StringFixedLength or
			DbType.AnsiStringFixedLength => record.GetString(ordinal),

			DbType.Boolean => record.GetValue<bool>(ordinal),
			DbType.Byte => record.GetValue<byte>(ordinal),
			DbType.SByte => record.GetValue<sbyte>(ordinal),
			DbType.Int16 => record.GetValue<short>(ordinal),
			DbType.Int32 => record.GetValue<int>(ordinal),
			DbType.Int64 => record.GetValue<long>(ordinal),
			DbType.UInt16 => record.GetValue<ushort>(ordinal),
			DbType.UInt32 => record.GetValue<uint>(ordinal),
			DbType.UInt64 => record.GetValue<ulong>(ordinal),
			DbType.Single => record.GetValue<float>(ordinal),
			DbType.Double => record.GetValue<double>(ordinal),
			DbType.Decimal or DbType.Currency => record.GetValue<decimal>(ordinal),
			DbType.Date => GetDate(record, ordinal),
			DbType.Time => GetTime(record, ordinal),
			DbType.DateTime or DbType.DateTime2 => record.GetValue<DateTime>(ordinal),
			DbType.DateTimeOffset => record.GetValue<DateTimeOffset>(ordinal),
			DbType.Binary => record.GetValue<byte[]>(ordinal),
			DbType.Guid => record.GetValue<Guid>(ordinal),
			DbType.Xml => record.GetValue<string>(ordinal),
			DbType.Object => record.GetValue(ordinal),
			_ => record.GetValue(ordinal),
		};
	}

	public static bool TryGetOrdinal(this IDataRecord record, string name, out int ordinal) => TryGetOrdinal(record, name, StringComparison.InvariantCultureIgnoreCase, out ordinal);
	public static bool TryGetOrdinal(this IDataRecord record, string name, StringComparison comparison, out int ordinal)
	{
		if(record == null)
			throw new ArgumentNullException(nameof(record));

		for(int i = 0; i < record.FieldCount; i++)
		{
			if(string.Equals(name, record.GetName(i), comparison))
			{
				ordinal = i;
				return true;
			}
		}

		ordinal = -1;
		return false;
	}
	#endregion

	#region 私有方法
	private static DateOnly GetDate(IDataRecord record, int ordinal) =>
		record.GetFieldType(ordinal) == typeof(DateOnly) ?
			Read<DateOnly>(record, ordinal) :
			DateOnly.FromDateTime(record.GetDateTime(ordinal));

	private static TimeOnly GetTime(IDataRecord record, int ordinal)
	{
		var type = record.GetFieldType(ordinal);

		if(type == typeof(TimeOnly))
			return Read<TimeOnly>(record, ordinal);

		if(type == typeof(TimeSpan))
			return TimeOnly.FromTimeSpan(Read<TimeSpan>(record, ordinal));

		return TimeOnly.FromDateTime(record.GetDateTime(ordinal));
	}

	private static DateTimeOffset GetDateTimeOffset(IDataRecord record, int ordinal) =>
		record.GetFieldType(ordinal) == typeof(DateTime) ?
			new DateTimeOffset(record.GetDateTime(ordinal)) :
			Read<DateTimeOffset>(record, ordinal);

	private static TimeSpan GetDuration(IDataRecord record, int ordinal) =>
		record.GetFieldType(ordinal) == typeof(TimeOnly) ?
			Read<TimeOnly>(record, ordinal).ToTimeSpan() :
			Read<TimeSpan>(record, ordinal);

	private static T Read<T>(IDataRecord record, int ordinal) =>
		record is DbDataReader reader ? reader.GetFieldValue<T>(ordinal) : (T)record.GetValue(ordinal);
	#endregion

	#region 私有子类
	private static class RecordGetterTemplate<T>
	{
		public static Func<IDataRecord, int, T> Get;
	}
	#endregion
}
