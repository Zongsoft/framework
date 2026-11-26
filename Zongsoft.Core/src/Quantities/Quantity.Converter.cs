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
using System.Globalization;
using System.ComponentModel;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Zongsoft.Quantities;

[TypeConverter(typeof(QuantityTypeConverter))]
[JsonConverter(typeof(QuantityJsonConverter))]
partial struct Quantity
{
	#region 公共方法
	/// <summary>创建使用指定单位目录快照的 JSON 转换器。</summary>
	/// <param name="units">由 <see cref="Unit.GetAsync(System.Threading.CancellationToken)"/> 返回的单位快照。</param>
	/// <returns>可加入序列化选项的数量转换器。</returns>
	public static JsonConverter<Quantity> CreateJsonConverter(IReadOnlyDictionary<string, IUnit> units) => new QuantityJsonConverter(units ?? throw new ArgumentNullException(nameof(units)));
	#endregion

	#region 嵌套子类
	private sealed class QuantityTypeConverter : TypeConverter
	{
		public override bool CanConvertFrom(ITypeDescriptorContext context, Type sourceType) => sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);
		public override bool CanConvertTo(ITypeDescriptorContext context, Type destinationType) => destinationType == typeof(string) || base.CanConvertTo(context, destinationType);

		public override object ConvertFrom(ITypeDescriptorContext context, CultureInfo culture, object value)
		{
			if(value is not string text)
				return base.ConvertFrom(context, culture, value);

			var units = context?.GetService(typeof(IReadOnlyDictionary<string, IUnit>)) as IReadOnlyDictionary<string, IUnit>;
			return Quantity.Parse(text.AsSpan(), units);
		}

		public override object ConvertTo(ITypeDescriptorContext context, CultureInfo culture, object value, Type destinationType)
		{
			if(destinationType == typeof(string) && value is Quantity quantity)
				return quantity.Unit is null ? throw new FormatException(Properties.Resources.InvalidFormat_Message) : quantity.ToString();

			return base.ConvertTo(context, culture, value, destinationType);
		}
	}

	private sealed class QuantityJsonConverter : JsonConverter<Quantity>
	{
		private readonly IReadOnlyDictionary<string, IUnit> _units;
		public QuantityJsonConverter() { }
		public QuantityJsonConverter(IReadOnlyDictionary<string, IUnit> units) => _units = units;

		public override Quantity Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
		{
			try
			{
				if(reader.TokenType == JsonTokenType.String)
					return Quantity.Parse(reader.GetString().AsSpan(), _units);

				return this.ReadLegacy(ref reader);
			}
			catch(FormatException exception)
			{
				throw new JsonException(exception.Message, exception);
			}
		}

		private Quantity ReadLegacy(ref Utf8JsonReader reader)
		{
			if(reader.TokenType != JsonTokenType.StartObject)
				throw new JsonException(Properties.Resources.InvalidFormat_Message);

			using var document = JsonDocument.ParseValue(ref reader);
			decimal? value = null;
			string code = null;

			foreach(var property in document.RootElement.EnumerateObject())
			{
				if(string.Equals(property.Name, "value", StringComparison.OrdinalIgnoreCase))
				{
					if(value.HasValue || property.Value.ValueKind != JsonValueKind.Number ||
						!property.Value.TryGetDecimal(out var number) || number == 0 && HasNonZeroSignificand(property.Value.GetRawText().AsSpan()))
						throw new JsonException(Properties.Resources.InvalidFormat_Message);

					value = number;
				}
				else if(string.Equals(property.Name, "unit", StringComparison.OrdinalIgnoreCase))
				{
					if(code != null)
						throw new JsonException(Properties.Resources.InvalidFormat_Message);

					code = ReadCode(property.Value);
				}
			}

			if(!value.HasValue || string.IsNullOrWhiteSpace(code))
				throw new JsonException(Properties.Resources.InvalidFormat_Message);

			if(!Quantities.Unit.TryResolve(code, _units, out var unit))
				throw new JsonException(string.Format(Properties.Resources.Unit_Unknown_Message, code));

			return new Quantity(value.Value, unit);
		}

		// 早期按 IUnit 属性序列化的单位对象也可以按其代号还原。
		private static string ReadCode(JsonElement element)
		{
			if(element.ValueKind == JsonValueKind.String)
				return element.GetString();

			if(element.ValueKind == JsonValueKind.Object)
			{
				foreach(var property in element.EnumerateObject())
				{
					if(string.Equals(property.Name, "code", StringComparison.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.String)
						return property.Value.GetString();
				}
			}

			throw new JsonException(Properties.Resources.InvalidFormat_Message);
		}

		public override void Write(Utf8JsonWriter writer, Quantity value, JsonSerializerOptions options)
		{
			if(value.Unit is null)
				throw new JsonException(Properties.Resources.InvalidFormat_Message);

			writer.WriteStringValue(value.ToString());
		}
	}
	#endregion
}
