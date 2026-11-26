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
using System.Numerics;
using System.Globalization;
using System.Collections.Generic;

namespace Zongsoft.Quantities;

/// <summary>表示由稳定代号标识的单位。</summary>
public interface IUnit : IEquatable<IUnit>, IEqualityOperators<IUnit, IUnit, bool>
{
	/// <summary>获取不区分大小写的业务代号，不能为空或空字符串。</summary>
	/// <remarks>单位对象一经提供给调用方，其代号必须保持稳定。</remarks>
	string Code { get; }
	/// <summary>获取显示名称，不能为空或空字符串。</summary>
	string Name { get; }
	/// <summary>获取显示符号。</summary>
	string Symbol { get; }
	/// <summary>获取用于识别输入文本的别称。没有别称时为空集合。</summary>
	IReadOnlyList<string> Aliases => [];

	/// <summary>获取此单位首选的换算器。</summary>
	[System.Text.Json.Serialization.JsonIgnore]
	[Zongsoft.Serialization.SerializationMember(Ignored = true)]
	IUnitConverter Converter => null;

	/// <summary>获取指定语言的名称；只有一种名称的单位使用默认实现。</summary>
	/// <param name="culture">显示语言。</param>
	/// <returns>非空的单位名称。</returns>
	string GetName(CultureInfo culture) => this.Name;

	bool IEquatable<IUnit>.Equals(IUnit other) => object.Equals(this, other);
	static bool IEqualityOperators<IUnit, IUnit, bool>.operator ==(IUnit left, IUnit right) => left is null ? right is null : left.Equals(right);
	static bool IEqualityOperators<IUnit, IUnit, bool>.operator !=(IUnit left, IUnit right) => left is null ? right is not null : !left.Equals(right);
}
