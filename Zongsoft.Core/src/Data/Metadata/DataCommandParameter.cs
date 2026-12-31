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
using System.Data;

namespace Zongsoft.Data.Metadata;

public class DataCommandParameter : IDataCommandParameter
{
	#region 构造函数
	public DataCommandParameter(string name, DataType type, ParameterDirection direction = ParameterDirection.Input) : this(name, type, 0, null, direction) { }
	public DataCommandParameter(string name, DataType type, object value, ParameterDirection direction = ParameterDirection.Input) : this(name, type, 0, value, direction) { }
	public DataCommandParameter(string name, DataType type, int length, ParameterDirection direction = ParameterDirection.Input) : this(name, type, length, null, direction) { }
	public DataCommandParameter(string name, DataType type, int length, object value, ParameterDirection direction = ParameterDirection.Input)
	{
		if(string.IsNullOrEmpty(name))
			throw new ArgumentNullException(nameof(name));

		this.Name = name.Trim();
		this.Type = type;
		this.Value = value;
		this.Length = length;
		this.Direction = direction;
	}
	#endregion

	#region 公共属性
	/// <summary>获取命令参数的名称。</summary>
	public string Name { get; }

	/// <summary>获取或设置命令参数的别名。</summary>
	public string Alias { get; set; }

	/// <summary>获取命令参数的类型。</summary>
	public DataType Type { get; set; }

	/// <summary>获取或设置命令参数的最大长度。</summary>
	public int Length { get; set; }

	/// <summary>获取参数精度。</summary>
	public byte? Precision { get; set; }

	/// <summary>获取参数的小数位数。</summary>
	public byte? Scale { get; set; }

	/// <summary>获取参数是否允许空值。</summary>
	public bool? Nullable { get; set; }

	/// <summary>获取是否提供了默认值。显式空默认值以 <see cref="DBNull.Value"/> 表示。</summary>
	public bool HasDefaultValue => this.Value != null;

	/// <summary>获取或设置命令参数的默认值。</summary>
	public object Value { get; set; }

	/// <summary>获取或设置命令参数的传递方向。</summary>
	public ParameterDirection Direction { get; set; }
	#endregion

	#region 重写方法
	public override string ToString() => string.IsNullOrEmpty(this.Alias) || string.Equals(this.Name, this.Alias) ?
		$"[{this.Direction}] {this.Name}:{this.Type}({this.Length})" :
		$"[{this.Direction}] {this.Name}|{this.Alias}:{this.Type}({this.Length})";
	#endregion
}
