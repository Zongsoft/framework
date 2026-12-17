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
using System.Linq;
using System.Globalization;
using System.Collections.Generic;

using InfluxDB3.Client.Write;

using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Influx;

internal static class InfluxUtility
{
	#region 数据处理
	public static object GetValue(object value) => value switch
	{
		null or DBNull => null,
		DateOnly day => day.ToString("O", CultureInfo.InvariantCulture),
		TimeOnly time => time.ToString("O", CultureInfo.InvariantCulture),
		_ => value,
	};

	public static void SetValue(PointDataValues record, IDataEntityProperty property, object value)
	{
		if(value is null or DBNull)
			return;

		if(property.IsTimestamp())
		{
			switch(value)
			{
				case DateOnly day:
					record.SetTimestamp(day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
					break;
				case DateTime datetime:
					record.SetTimestamp(datetime.ToUniversalTime());
					break;
				case DateTimeOffset timestamp:
					record.SetTimestamp(timestamp);
					break;
				default:
					throw new NotSupportedException(string.Format(Properties.Resources.ExpressionVisitor_DataTypeUnsupported_Message, value.GetType().Name));
			}
		}
		else if(property.IsTagField())
			record.SetTag(property.GetFieldName(), GetValue(value).ToString());
		else
			record.SetField(property.GetFieldName(), GetValue(value));
	}

	public static PointData GetPoint(PointDataValues record) => record.HasFields() ?
		record.AsPoint() :
		throw new DataException(Properties.Resources.InsertStatement_MissingFields_Message);
	#endregion

	#region 名称解析
	public static string GetParameterName(string name)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);
		name = name.TrimStart('$', '@');

		if(name.Length == 0 || name.Any(character => character != '_' && !char.IsAsciiLetterOrDigit(character)))
			throw new ArgumentException(null, nameof(name));

		return name;
	}

	public static string GetTableName(string text) => string.IsNullOrEmpty(text) ? null : $"T{text.ToLowerInvariant()}";
	public static string GetTableName(IEnumerable<object> values) => values == null ? null : 'T' + string.Join('_', values.Select(value => value?.ToString()))?.ToLowerInvariant();
	#endregion

	#region 元数据
	public static WritePrecision GetPrecision(string text)
	{
		if(string.IsNullOrEmpty(text))
			return WritePrecision.Ms;

		if(Zongsoft.Common.Convert.TryConvertValue<WritePrecision>(text, out var value))
			return value;

		return text.ToLowerInvariant() switch
		{
			"milliseconds" => WritePrecision.Ms,
			"microseconds" => WritePrecision.Us,
			"nanoseconds" => WritePrecision.Ns,
			"seconds" => WritePrecision.S,
			_ => WritePrecision.Ms,
		};
	}

	public static bool IsTimestamp(this FieldIdentifier field) => field != null && IsTimestamp(field.Token.Property);
	public static bool IsTimestamp(this IDataEntityProperty property) => property != null && property.IsSimplex && property.Hint != null &&
	(
		string.Equals(property.Hint, "Timestamp", StringComparison.OrdinalIgnoreCase)
	);

	public static bool IsTagField(this FieldIdentifier field) => field != null && IsTagField(field.Token.Property);
	public static bool IsTagField(this IDataEntityProperty property) => property != null && property.IsSimplex && property.Hint != null &&
	(
		string.Equals(property.Hint, "Tag", StringComparison.OrdinalIgnoreCase) ||
		string.Equals(property.Hint, "Tagged", StringComparison.OrdinalIgnoreCase)
	);
	#endregion
}
