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

namespace Zongsoft.Common;

/// <summary>提供十进制数的辅助方法。</summary>
public static class DecimalUtility
{
	/// <summary>按固定区域格式解析十进制数，支持科学计数法，拒绝需要舍弃有效数字的输入。</summary>
	/// <param name="text">待解析的数值文本。</param>
	/// <param name="value">解析成功时为对应的十进制数，失败时为零。</param>
	/// <returns>文本可以精确表示为十进制数时返回真。</returns>
	public static bool TryParseExact(ReadOnlySpan<char> text, out decimal value)
	{
		value = default;
		text = text.Trim();

		if(!decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
			return false;

		var exponent = text.IndexOfAny('e', 'E');
		var digits = exponent < 0 ? text : text[..exponent];
		var last = digits.LastIndexOfAnyInRange('1', '9');

		if(last >= 0)
		{
			var power = 0;
			if(exponent >= 0 && !int.TryParse(text[(exponent + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out power))
				return false;

			var point = digits.IndexOf('.');
			if(point < 0)
				point = digits.Length;

			// 从最后一个非零数字推导所需的小数位数，检查 decimal.TryParse 是否舍弃了有效数字。
			var scale = last < point ? last - point + 1 : last - point;
			if((long)scale - power > number.Scale)
				return false;
		}

		value = number;
		return true;
	}
}
