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

namespace Zongsoft.Data;

/// <summary>表示数据执行操作选项的接口。</summary>
public interface IDataExecuteOptions : IDataOptions
{
	#region 公共属性
	/// <summary>获取或设置一个值，指示是否按命名命令声明的参数名称、方向和类型严格绑定，默认为 <c>false</c>。</summary>
	bool Strict { get; set; }
	#endregion
}

/// <summary>表示数据执行操作选项的类。</summary>
public class DataExecuteOptions : DataOptionsBase, IDataExecuteOptions
{
	#region 构造函数
	public DataExecuteOptions() { }
	public DataExecuteOptions(Collections.Parameters parameters) : base(parameters) { }
	public DataExecuteOptions(IEnumerable<KeyValuePair<string, object>> parameters) : base(parameters) { }
	#endregion

	#region 公共属性
	/// <inheritdoc />
	public bool Strict { get; set; }
	#endregion

	#region 静态方法
	/// <summary>创建一个带参数的数据操作选项构建器。</summary>
	/// <param name="name">指定的参数名称。</param>
	/// <param name="value">指定的参数值。</param>
	/// <returns>返回创建的 <see cref="Builder" /> 构建器对象。</returns>
	public static Builder Parameter(string name, object value = null) => new([new KeyValuePair<string, object>(name, value)]);

	/// <summary>创建一个带参数的数据操作选项构建器。</summary>
	/// <param name="parameters">指定的多个附加参数。</param>
	/// <returns>返回创建的 <see cref="Builder" /> 构建器对象。</returns>
	public static Builder Parameter(params KeyValuePair<string, object>[] parameters) => new(parameters);

	/// <summary>创建一个带参数的数据操作选项构建器。</summary>
	/// <param name="parameters">指定的附加参数集。</param>
	/// <returns>返回创建的 <see cref="Builder" /> 构建器对象。</returns>
	public static Builder Parameter(IEnumerable<KeyValuePair<string, object>> parameters) => new(parameters);
	#endregion

	#region 嵌套子类
	public class Builder : DataOptionsBuilder<DataExecuteOptions>
	{
		#region 构造函数
		public Builder(IEnumerable<KeyValuePair<string, object>> parameters) => this.Parameter(parameters);
		#endregion

		#region 公共属性
		/// <inheritdoc cref="IDataExecuteOptions.Strict" />
		public bool Strict { get; set; }
		#endregion

		#region 设置方法
		public Builder Parameter(string name, object value = null) { this.Parameters.SetValue(name, value); return this; }
		public Builder Parameter(params KeyValuePair<string, object>[] parameters) { this.Parameters.SetValue(parameters); return this; }
		public Builder Parameter(IEnumerable<KeyValuePair<string, object>> parameters) { this.Parameters.SetValue(parameters); return this; }
		#endregion

		#region 构建方法
		public override DataExecuteOptions Build() => new(this.Parameters)
		{
			Strict = this.Strict,
		};
		#endregion

		#region 类型转换
		public static implicit operator DataExecuteOptions(Builder builder) => builder.Build();
		#endregion
	}
	#endregion
}
