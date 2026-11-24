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
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Zongsoft.Common;

[TypeConverter(typeof(MeasurementUnitTypeConverter))]
[JsonConverter(typeof(MeasurementUnitJsonConverter))]
partial class MeasurementUnit
{
	private sealed class MeasurementUnitTypeConverter : TypeConverter
	{
		public override bool CanConvertFrom(ITypeDescriptorContext context, Type sourceType) =>
			sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);
		public override bool CanConvertTo(ITypeDescriptorContext context, Type destinationType) =>
			destinationType == typeof(string) || base.CanConvertTo(context, destinationType);

		public override object ConvertFrom(ITypeDescriptorContext context, CultureInfo culture, object value) =>
			value is string text ? Parse(text) : base.ConvertFrom(context, culture, value);
		public override object ConvertTo(ITypeDescriptorContext context, CultureInfo culture, object value, Type destinationType) =>
			destinationType == typeof(string) && value is MeasurementUnit unit ? unit.Code : base.ConvertTo(context, culture, value, destinationType);
	}

	private sealed class MeasurementUnitJsonConverter : JsonConverter<MeasurementUnit>
	{
		public override MeasurementUnit Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
		{
			if(reader.TokenType is JsonTokenType.String or JsonTokenType.PropertyName && TryParse(reader.GetString(), out var unit))
				return unit;

			throw new JsonException(Properties.Resources.InvalidFormat_Message);
		}

		public override void Write(Utf8JsonWriter writer, MeasurementUnit value, JsonSerializerOptions options) => writer.WriteStringValue(value.Code);
		public override MeasurementUnit ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => this.Read(ref reader, typeToConvert, options);
		public override void WriteAsPropertyName(Utf8JsonWriter writer, MeasurementUnit value, JsonSerializerOptions options) => writer.WritePropertyName(value.Code);
	}
}
