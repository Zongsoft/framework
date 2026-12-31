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

namespace Zongsoft.Data.Exploring;

/// <summary>表示数据对象或首个结果集中的一个字段。</summary>
public sealed class Field
{
	#region 构造函数
	/// <summary>以字段名和数据类型创建字段。</summary>
	/// <param name="name">字段名称。</param>
	/// <param name="type">字段类型。</param>
	public Field(string name, DataType type)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		this.Name = name;
		this.Type = type ?? throw new ArgumentNullException(nameof(type));
	}
	#endregion

	#region 公共属性
	/// <summary>获取名称。</summary>
	public string Name { get; }
	/// <summary>获取或设置标题。</summary>
	public string Title { get; set; }
	/// <summary>获取或设置描述。</summary>
	public string Description { get; set; }
	/// <summary>获取数据类型。</summary>
	public DataType Type { get; }
	/// <summary>获取最大长度，未知时为空。</summary>
	public int? Length { get; init; }
	/// <summary>获取精度，未知时为空。</summary>
	public byte? Precision { get; init; }
	/// <summary>获取小数位数，未知时为空。</summary>
	public byte? Scale { get; init; }
	/// <summary>获取是否允许空值，未知时为空。</summary>
	public bool? Nullable { get; init; }
	/// <summary>获取字段是否可排序，未知时为空。</summary>
	public bool? Sortable { get; init; }
	/// <summary>获取或设置字段的语义角色。</summary>
	public ModelPropertyRole Role { get; set; }
	#endregion
}
