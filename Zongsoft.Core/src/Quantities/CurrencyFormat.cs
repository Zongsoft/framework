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
using System.Collections.Generic;

namespace Zongsoft.Quantities;

/// <summary>声明给定来源使用的币种简称及显示名称。同一币种的首个名称用于显示。</summary>
public sealed class CurrencyFormat : IFormatProvider
{
	private readonly Dictionary<string, Currency> _currencies = new(StringComparer.Ordinal);
	private readonly Dictionary<Currency, string> _labels = new();

	/// <summary>创建币种格式。每个简称在此格式中只能标识一个币种。</summary>
	/// <param name="labels">按显示优先顺序提供的币种与名称。</param>
	public CurrencyFormat(params (Currency Currency, string Label)[] labels)
	{
		ArgumentNullException.ThrowIfNull(labels);

		foreach(var (currency, label) in labels)
		{
			ArgumentNullException.ThrowIfNull(currency);
			ArgumentException.ThrowIfNullOrWhiteSpace(label);

			var name = label.Trim();

			if(Currency.TryParse(name, out var code) && currency != code ||
				_currencies.TryGetValue(name, out var existing) && existing != currency)
				throw new ArgumentException(Properties.Resources.InvalidFormat_Message, nameof(labels));

			_currencies[name] = currency;
			_labels.TryAdd(currency, name);
		}
	}

	/// <summary>取得币种在此来源的首选名称，未指定名称时返回币种代码。</summary>
	/// <param name="currency">要显示的币种。</param>
	/// <returns>首选名称或规范代码。</returns>
	public string GetLabel(Currency currency) => _labels.TryGetValue(currency, out var label) ? label : currency.Code;

	internal bool TryResolve(ReadOnlySpan<char> text, out Currency currency) =>
		_currencies.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(text, out currency);

	object IFormatProvider.GetFormat(Type formatType) => formatType == typeof(CurrencyFormat) ? this : null;
}
