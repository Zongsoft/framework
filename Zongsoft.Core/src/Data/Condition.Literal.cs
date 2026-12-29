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
using System.Text;
using System.Globalization;

using Zongsoft.Common;

namespace Zongsoft.Data;

partial class Condition
{
	private static class Literal
	{
		#region 静态字段
		private static readonly CultureInfo _culture = CultureInfo.InvariantCulture;
		private const string TIME = "HH:mm:ss.FFFFFFF";
		private const string DATETIME = "yyyy-MM-dd'T'" + TIME;
		#endregion

		#region 常量解析
		public static object Parse(string alias, string value)
		{
			// 只接受别名表中已知的常量，禁止根据输入加载程序集或构造任意对象。
			Type type = TypeAlias.Aliases[alias];

			if(type == null)
				throw new FormatException();

			if(type.IsEnum)
				return Enum.Parse(type, value, true);

			if(type == typeof(Guid))
				return Guid.ParseExact(value, "D");

			if(type == typeof(byte[]))
				return System.Convert.FromBase64String(value);

			if(type == typeof(DateOnly))
				return DateOnly.ParseExact(value, "yyyy-MM-dd", _culture);

			if(type == typeof(TimeOnly))
				return TimeOnly.ParseExact(value, TIME, _culture);

			if(type == typeof(TimeSpan))
				return TimeSpan.ParseExact(value, "c", _culture);

			if(type == typeof(DateTimeOffset))
				return DateTimeOffset.ParseExact(value, DATETIME + "zzz", _culture);

			if(type == typeof(DateTime))
			{
				var kind = value.EndsWith('Z') ? DateTimeKind.Utc : value.EndsWith('L') ? DateTimeKind.Local : DateTimeKind.Unspecified;
				var time = DateTime.ParseExact(kind == DateTimeKind.Unspecified ? value : value[..^1], DATETIME, _culture);
				return DateTime.SpecifyKind(time, kind);
			}

			return Type.GetTypeCode(type) switch
			{
				TypeCode.Char when value.Length == 1 => (object)value[0],
				TypeCode.Byte => byte.Parse(value, _culture),
				TypeCode.SByte => sbyte.Parse(value, _culture),
				TypeCode.Int16 => short.Parse(value, _culture),
				TypeCode.UInt16 => ushort.Parse(value, _culture),
				TypeCode.Single when value is "Infinity" or "-Infinity" or "NaN" => float.Parse(value, _culture),
				TypeCode.Double when value is "Infinity" or "-Infinity" or "NaN" => double.Parse(value, _culture),
				_ => throw new FormatException(),
			};
		}
		#endregion

		#region 常量格式
		public static void Write(StringBuilder text, object value)
		{
			if(value is Enum enumeration)
			{
				var alias = TypeAlias.Aliases[value.GetType()];

				if(!Utility.IsIdentifier(alias))
					throw Utility.Unsupported(value);

				text.Append(alias).Append('\'').Append(enumeration.ToString("D")).Append('\'');
				return;
			}

			switch(value)
			{
				case null or DBNull:
					text.Append("null");
					break;
				case bool boolean:
					text.Append(boolean ? "true" : "false");
					break;
				case string literal:
					Quote(text, literal);
					break;
				case char character:
					Quote(text.Append("Char"), character.ToString());
					break;
				case int or uint or long or ulong or decimal:
					text.Append(((IFormattable)value).ToString(null, _culture));
					text.Append(value switch { uint => "U", long => "L", ulong => "UL", decimal => "M", _ => null });
					break;
				case float single when float.IsFinite(single):
					text.Append(single.ToString("R", _culture)).Append('F');
					break;
				case double number when double.IsFinite(number):
					text.Append(number.ToString("R", _culture)).Append('D');
					break;
				case byte or sbyte or short or ushort or float or double:
					Quote(text.Append(value.GetType().Name), ((IFormattable)value).ToString(null, _culture));
					break;
				case Guid guid:
					Quote(text.Append("Guid"), guid.ToString("D"));
					break;
				case byte[] bytes:
					Quote(text.Append("Binary"), System.Convert.ToBase64String(bytes));
					break;
				case DateOnly date:
					Quote(text.Append("Date"), date.ToString("yyyy-MM-dd", _culture));
					break;
				case TimeOnly time:
					Quote(text.Append("Time"), time.ToString(TIME, _culture));
					break;
				case DateTime timestamp:
					var suffix = timestamp.Kind switch { DateTimeKind.Utc => "Z", DateTimeKind.Local => "L", _ => string.Empty };
					Quote(text.Append("DateTime"), timestamp.ToString(DATETIME, _culture) + suffix);
					break;
				case DateTimeOffset offset:
					Quote(text.Append("Timestamp"), offset.ToString(DATETIME + "zzz", _culture));
					break;
				case TimeSpan duration:
					Quote(text.Append("TimeSpan"), duration.ToString("c", _culture));
					break;
				default:
					throw Utility.Unsupported(value);
			}
		}

		private static void Quote(StringBuilder text, string value)
		{
			text.Append('\'');

			for(int i = 0; i < value.Length; i++)
			{
				char character = value[i];

				switch(character)
				{
					case '\'':
						text.Append("\\'");
						break;
					case '\\':
						text.Append("\\\\");
						break;
					case '\r':
						text.Append("\\r");
						break;
					case '\n':
						text.Append("\\n");
						break;
					case '\t':
						text.Append("\\t");
						break;
					default:
						if(char.IsSurrogatePair(value, i))
							text.Append(character).Append(value[++i]);
						else if(char.IsControl(character) || char.IsSurrogate(character))
							text.Append("\\u").Append(((int)character).ToString("X4", _culture));
						else
							text.Append(character);

						break;
				}
			}

			text.Append('\'');
		}
		#endregion
	}
}
