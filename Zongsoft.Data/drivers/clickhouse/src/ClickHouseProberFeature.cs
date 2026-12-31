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
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Common;
using Zongsoft.Data.Features;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Exploring;

namespace Zongsoft.Data.ClickHouse;

internal sealed class ClickHouseProberFeature : ProberFeature
{
	public override ValueTask<Procedure> ProbeAsync(IDataSource source, DataCommandMutability? mutability, string script, IReadOnlyList<Procedure.Parameter> parameters, CancellationToken cancellation = default)
	{
		var detected = new List<Procedure.Parameter>();
		var types = new Dictionary<string, string>(StringComparer.Ordinal);

		foreach(var token in new Scanner(script).ScanParameters(cancellation))
		{
			var colon = token.IndexOf(':');
			if(colon <= 1)
				throw InvalidParameter(token);

			var name = token[1..colon].Trim();
			var type = token[(colon + 1)..^1].Trim();

			if(name.Length == 0 || type.Length == 0)
				throw InvalidParameter(token);

			// 不同的原生类型可能映射到同一个 DataType，须在套用声明之前校验。
			if(types.TryGetValue(name, out var previous))
			{
				if(!SameType(previous, type))
					throw InvalidParameter(name);

				continue;
			}

			types.Add(name, type);
			detected.Add(GetParameter(name, type));
		}

		return ValueTask.FromResult(new Procedure(ResolveParameters(parameters, detected)) { Mutability = mutability });
	}

	// 比较原生类型时忽略分隔符旁的空白，保留引号内的内容。
	private static bool SameType(string left, string right) =>
		left == right || ReadType(left).SequenceEqual(ReadType(right));

	private static IEnumerable<char> ReadType(string text)
	{
		var quoted = false;

		for(int i = 0; i < text.Length; i++)
		{
			if(!quoted && char.IsWhiteSpace(text[i]))
			{
				var start = i;

				while(i + 1 < text.Length && char.IsWhiteSpace(text[i + 1]))
					i++;

				if(start > 0 && text[start - 1] is '(' or ',' || i + 1 < text.Length && text[i + 1] is '(' or ')' or ',')
					continue;
			}

			yield return text[i];

			if(text[i] == '\'')
				quoted = !quoted;
			else if(quoted && text[i] == '\\' && i + 1 < text.Length)
				yield return text[++i];
		}
	}

	private static Procedure.Parameter GetParameter(string name, string type)
	{
		var (kind, arguments) = Parse(type);
		var nullable = kind == "NULLABLE";
		if(nullable && arguments != null)
			(kind, arguments) = Parse(arguments);

		int? length = null;
		byte? precision = null;
		byte? scale = null;

		switch(kind)
		{
			case "IDENTIFIER" or "NULLABLE":
				throw InvalidParameter(name);
			case "FIXEDSTRING":
				if(!int.TryParse(arguments, out var size) || size < 1)
					throw InvalidParameter(name);

				length = size;
				break;
			case "DECIMAL":
				var parts = arguments?.Split(',');
				if(parts?.Length != 2 || !byte.TryParse(parts[0], out var width) || width is 0 or > 76 ||
					!byte.TryParse(parts[1], out var digits) || digits > width)
					throw InvalidParameter(name);

				precision = width;
				scale = digits;
				break;
			case "DECIMAL32" or "DECIMAL64" or "DECIMAL128" or "DECIMAL256":
				precision = kind switch { "DECIMAL32" => 9, "DECIMAL64" => 18, "DECIMAL128" => 38, _ => 76 };

				if(!byte.TryParse(arguments, out var value) || value > precision)
					throw InvalidParameter(name);

				scale = value;
				break;
		}

		return new(name, GetType(kind)) { Nullable = nullable, Length = length, Precision = precision, Scale = scale };

		(string Kind, string Arguments) Parse(string text)
		{
			var start = text.IndexOf('(');
			if(start < 0)
			{
				if(text.Contains(')'))
					throw InvalidParameter(name);

				return (text.ToUpperInvariant(), null);
			}

			if(start == 0 || !text.EndsWith(')'))
				throw InvalidParameter(name);

			var depth = 0;
			var quoted = false;

			for(int i = start + 1; i < text.Length - 1; i++)
			{
				if(text[i] == '\'')
					quoted = !quoted;
				else if(quoted && text[i] == '\\')
					i++;
				else if(!quoted && text[i] == '(')
					depth++;
				else if(!quoted && text[i] == ')' && --depth < 0)
					throw InvalidParameter(name);
			}

			var args = text[(start + 1)..^1].Trim();
			if(depth != 0 || quoted || args.Length == 0)
				throw InvalidParameter(name);

			return (text[..start].TrimEnd().ToUpperInvariant(), args);
		}
	}

	private static DataType GetType(string type) => type switch
	{
		"BOOL" => DataType.Boolean,
		"INT8" => DataType.SByte,
		"INT16" => DataType.Int16,
		"INT32" => DataType.Int32,
		"INT64" => DataType.Int64,
		"UINT8" => DataType.Byte,
		"UINT16" => DataType.UInt16,
		"UINT32" => DataType.UInt32,
		"UINT64" => DataType.UInt64,
		"FLOAT32" => DataType.Single,
		"FLOAT64" => DataType.Double,
		"DECIMAL" or "DECIMAL32" or "DECIMAL64" or "DECIMAL128" or "DECIMAL256" => DataType.Decimal,
		"STRING" or "FIXEDSTRING" => DataType.String,
		"UUID" => DataType.Guid,
		"DATE" or "DATE32" => DataType.Date,
		"DATETIME" or "DATETIME64" => DataType.DateTime,
		_ => DataType.Object,
	};

	#region 嵌套子类
	private sealed class Scanner(string script) : ScriptScanner(script, nested: true)
	{
		protected override bool IsLineComment(int index) =>
			base.IsLineComment(index) || this.Script[index] == '#' && this.Peek(index + 1) is ' ' or '!';

		protected override bool ReadToken(ref int index)
		{
			switch(this.Script[index])
			{
				case '$':
					this.SkipDelimited(ref index);
					return false;
				case '\x60':
					index++;
					this.SkipQuoted(ref index, '\x60');
					return false;
				case '{':
					index = this.Script.IndexOf('}', index + 1);
					if(index < 0)
						throw UnsupportedScript();

					index++;
					return true;
				default:
					return base.ReadToken(ref index);
			}
		}
	}
	#endregion
}
