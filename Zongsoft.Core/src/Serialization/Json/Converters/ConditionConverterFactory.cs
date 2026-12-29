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
using System.Text.Json;
using System.Text.Json.Serialization;

using Zongsoft.Data;

namespace Zongsoft.Serialization.Json.Converters;

internal sealed class ConditionConverterFactory : JsonConverterFactory
{
	public override bool CanConvert(Type type) => type == typeof(ICondition) || type == typeof(Condition) || type == typeof(ConditionCollection);

	public override JsonConverter CreateConverter(Type type, JsonSerializerOptions options) =>
		type == typeof(ICondition) ? new Converter<ICondition>() : type == typeof(Condition) ? new Converter<Condition>() : new Converter<ConditionCollection>();

	private sealed class Converter<T> : JsonConverter<T> where T : class, ICondition
	{
		public override T Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
		{
			if(reader.TokenType == JsonTokenType.String && Condition.Expression.TryParse(reader.GetString(), out var expression))
			{
				if(expression.Terms.Any(term => term.Parameters.Count > 0))
					throw new JsonException(string.Format(Properties.Resources.ConditionExpression_Json_Message, type.Name));

				var condition = expression.Bind();

				if(condition is T result)
					return result;

				if(condition is Condition item && type == typeof(ConditionCollection))
					return (T)(ICondition)ConditionCollection.And(item);
			}

			throw new JsonException(string.Format(Properties.Resources.ConditionExpression_Json_Message, type.Name));
		}

		public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
		{
			if(value is ConditionCollection { Count: 0 })
				writer.WriteNullValue();
			else
				writer.WriteStringValue(value.ToString("X"));
		}
	}
}
