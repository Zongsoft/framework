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

namespace Zongsoft.Expressions.Tokenization;

public class NumberTokenizer : ITokenizer
{
	#region 成员字段
	private readonly bool _signed;
	private readonly bool _extended;
	#endregion

	#region 构造函数
	public NumberTokenizer() { }
	internal NumberTokenizer(bool signed, bool extended = false)
	{
		_signed = signed;
		_extended = extended;
	}
	#endregion

	#region 公共方法
	public TokenResult Tokenize(ReadOnlySpan<char> text)
	{
		var length = _signed && !text.IsEmpty && text[0] == '-' ? 1 : 0;

		if(length == text.Length || !char.IsAsciiDigit(text[length]))
			return TokenResult.Fail();

		while(length < text.Length && char.IsAsciiDigit(text[length]))
			length++;

		var fractional = length < text.Length && text[length] == '.';

		if(fractional)
		{
			length++;

			if(length == text.Length || !char.IsAsciiDigit(text[length]))
				throw new SyntaxException(Properties.Resources.NumberTokenizer_TrailingDot_Message);

			while(length < text.Length && char.IsAsciiDigit(text[length]))
				length++;

			if(length < text.Length && text[length] == '.')
				throw new SyntaxException(Properties.Resources.NumberTokenizer_MultipleDots_Message);
		}

		if(_extended && length < text.Length && text[length] is 'E' or 'e')
		{
			fractional = true;
			length++;

			if(length < text.Length && text[length] is '+' or '-')
				length++;

			if(length == text.Length || !char.IsAsciiDigit(text[length]))
				throw new SyntaxException(Properties.Resources.InvalidFormat_Message);

			while(length < text.Length && char.IsAsciiDigit(text[length]))
				length++;
		}

		var literal = text[..length];
		var suffix = length < text.Length ? text[length] : '\0';

		if(_extended && suffix is 'u' or 'U')
		{
			if(fractional || text[0] == '-')
				throw new SyntaxException(Properties.Resources.InvalidFormat_Message);

			length++;
			bool large = length < text.Length && text[length] is 'L' or 'l';
			object unsigned = large ?
				(object)ulong.Parse(literal, CultureInfo.InvariantCulture) :
				uint.Parse(literal, CultureInfo.InvariantCulture);

			return new TokenResult(large ? length + 1 : length, new Token(TokenType.Constant, unsigned));
		}

		if(suffix is 'l' or 'L' or 'f' or 'F' or 'd' or 'D' or 'm' or 'M')
			length++;

		object number;

		switch(suffix)
		{
			case 'l':
			case 'L':
				if(fractional)
					throw new SyntaxException(Properties.Resources.NumberTokenizer_InvalidLongSuffix_Message);
				number = long.Parse(literal, CultureInfo.InvariantCulture);
				break;
			case 'f':
			case 'F':
				var single = float.Parse(literal, CultureInfo.InvariantCulture);
				if(!float.IsFinite(single))
					throw new OverflowException(Properties.Resources.NumberTokenizer_NumberOverflow_Message);
				number = single;
				break;
			case 'd':
			case 'D':
				number = ParseDouble(literal);
				break;
			case 'm':
			case 'M':
				var amount = decimal.Parse(literal, NumberStyles.Float, CultureInfo.InvariantCulture);

				if(_extended)
					CheckPrecision(literal, amount);

				number = amount;
				break;
			default:
				if(fractional)
					number = ParseDouble(literal);
				else
				{
					var integer = long.Parse(literal, CultureInfo.InvariantCulture);
					number = integer is >= int.MinValue and <= int.MaxValue ? (object)(int)integer : integer;
				}
				break;
		}

		return new TokenResult(length, new Token(TokenType.Constant, number));

		// Decimal.Parse 可能对超出精度的小数舍入。比较实际小数位数与输入的有效小数位数。
		static void CheckPrecision(ReadOnlySpan<char> text, decimal value)
		{
			var index = text.IndexOfAny('e', 'E');
			var exponent = index < 0 ? 0 : int.Parse(text[(index + 1)..], CultureInfo.InvariantCulture);
			var digits = index < 0 ? text : text[..index];
			var point = digits.IndexOf('.');
			var scale = (point < 0 ? 0 : digits.Length - point - 1) - (long)exponent;

			for(int i = digits.Length - 1; scale > value.Scale && i >= 0; i--)
			{
				if(digits[i] == '.' || digits[i] == '-')
					continue;

				if(digits[i] != '0')
					throw new OverflowException(Properties.Resources.NumberTokenizer_NumberOverflow_Message);

				scale--;
			}
		}

		static double ParseDouble(ReadOnlySpan<char> literal)
		{
			var value = double.Parse(literal, CultureInfo.InvariantCulture);

			if(!double.IsFinite(value))
				throw new OverflowException(Properties.Resources.NumberTokenizer_NumberOverflow_Message);

			return value;
		}
	}
	#endregion
}
