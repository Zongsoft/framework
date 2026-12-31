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
using System.Collections.Generic;

using Zongsoft.Collections;

namespace Zongsoft.Data.Exploring;

/// <summary>表示可调用的命令、存储过程或匿名脚本。</summary>
public sealed class Procedure
{
	#region 构造函数
	/// <summary>创建命名操作的描述。</summary>
	/// <param name="namespace">所属命名空间。</param>
	/// <param name="name">逻辑名称。</param>
	/// <param name="parameters">按声明顺序排列的参数。</param>
	/// <param name="result">首个结果集字段，未知时为空引用。</param>
	public Procedure(string @namespace, string name, IEnumerable<Parameter> parameters, IEnumerable<Field> result = null) : this(parameters, result)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		this.Name = name;
		this.Namespace = @namespace;
		this.QualifiedName = DataUtility.Qualify(name, @namespace);
	}

	/// <summary>创建匿名脚本的描述。</summary>
	/// <param name="parameters">按声明顺序排列的参数。</param>
	/// <param name="result">首个结果集字段，未知时为空引用。</param>
	public Procedure(IEnumerable<Parameter> parameters, IEnumerable<Field> result = null)
	{
		this.Parameters = new(parameters, static parameter => parameter.Name);

		if(result != null)
			this.Result = new(result, static field => field.Name);
	}
	#endregion

	#region 公共属性
	/// <summary>获取所属的命名空间。</summary>
	public string Namespace { get; }
	/// <summary>获取限定名称。</summary>
	public string QualifiedName { get; }
	/// <summary>获取名称。</summary>
	public string Name { get; }
	/// <summary>获取或设置标题。</summary>
	public string Title { get; set; }
	/// <summary>获取或设置描述。</summary>
	public string Description { get; set; }
	/// <summary>获取操作的数据变化性，空引用表示未知。</summary>
	public Metadata.DataCommandMutability? Mutability { get; init; }
	/// <summary>获取参数声明。</summary>
	public ReadOnlyNamedCollection<Parameter> Parameters { get; }
	/// <summary>获取首个结果集的字段。空引用表示未知，空集合表示确定没有表格结果。</summary>
	public ReadOnlyNamedCollection<Field> Result { get; }
	#endregion

	#region 嵌套子类
	/// <summary>表示参数声明。</summary>
	public sealed class Parameter
	{
		/// <summary>创建参数声明。</summary>
		/// <param name="name">逻辑名称。</param>
		/// <param name="type">参数类型。</param>
		/// <param name="direction">传递方向。</param>
		public Parameter(string name, DataType type, ParameterDirection direction = ParameterDirection.Input)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(name);
			this.Name = name;
			this.Type = type ?? throw new ArgumentNullException(nameof(type));
			this.Direction = direction;
		}

		internal Parameter(Metadata.IDataCommandParameter parameter) : this(parameter.Name, parameter.Type, parameter.Direction)
		{
			this.Alias = parameter.Alias;
			this.Length = parameter.Length == 0 ? null : parameter.Length;
			this.Precision = parameter.Precision;
			this.Scale = parameter.Scale;
			this.Nullable = parameter.Nullable;

			if(parameter.HasDefaultValue)
				this.DefaultValue = parameter.Value is DBNull ? null : parameter.Value;
		}

		/// <summary>获取名称。</summary>
		public string Name { get; }
		/// <summary>获取或设置标题。</summary>
		public string Title { get; set; }
		/// <summary>获取或设置描述。</summary>
		public string Description { get; set; }
		/// <summary>获取绑定到脚本占位符的别名。</summary>
		public string Alias { get; init; }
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
		/// <summary>获取参数的传递方向。</summary>
		public ParameterDirection Direction { get; }
		/// <summary>获取是否声明了默认值。</summary>
		public bool HasDefaultValue { get; private init; }
		/// <summary>获取声明的默认值，允许显式指定空值。</summary>
		public object DefaultValue
		{
			get; init
			{
				this.HasDefaultValue = !ReferenceEquals(value, System.Type.Missing);
				field = this.HasDefaultValue ? value : null;
			}
		}

		/// <summary>将参数描述转换为命令参数声明。</summary>
		/// <param name="parameter">待转换的参数。</param>
		/// <returns>新的命令参数声明。</returns>
		public static implicit operator Metadata.DataCommandParameter(Parameter parameter) => parameter == null ? null :
			new(parameter.Name, parameter.Type, parameter.Length ?? 0, parameter.HasDefaultValue ? parameter.DefaultValue ?? DBNull.Value : null, parameter.Direction)
			{
				Alias = parameter.Alias,
				Precision = parameter.Precision,
				Scale = parameter.Scale,
				Nullable = parameter.Nullable,
			};
	}
	#endregion
}
