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

namespace Zongsoft.Data.Common.Expressions;

public class ParameterExpression : Expression
{
	#region 常量定义
	internal const string ANONYMOUS = "?";
	#endregion

	#region 成员字段
	private DataType _type;
	private DataType _inferred;
	private object _value;
	private bool _isChanged;
	#endregion

	#region 构造函数
	private ParameterExpression(ParameterExpression source, string name)
	{
		_type = source._type;
		_inferred = source._inferred;
		_value = source._value;
		_isChanged = source._isChanged;

		this.Name = name ?? source.Name;
		this.Field = source.Field;
		this.Schema = source.Schema;
		this.Direction = source.Direction;
		this.Length = source.Length;
		this.Precision = source.Precision;
		this.Scale = source.Scale;
		this.Nullable = source.Nullable;
	}

	internal ParameterExpression(Metadata.IDataCommandParameter parameter) : this(parameter.Name, parameter.Type, parameter.Direction)
	{
		this.Length = parameter.Length;
		this.Precision = parameter.Precision;
		this.Scale = parameter.Scale;
		this.Nullable = parameter.Nullable;
	}

	public ParameterExpression(string name, DataType type, ParameterDirection direction = ParameterDirection.Input)
	{
		if(string.IsNullOrEmpty(name))
			throw new ArgumentNullException(nameof(name));

		this.Name = name;
		this.Type = type;
		this.Direction = direction;
	}

	public ParameterExpression(string name, DataType type, object value) : this(name, type) => this.Value = value;

	public ParameterExpression(FieldIdentifier field, object value) : this(field, null, value) { }
	public ParameterExpression(FieldIdentifier field, SchemaMember schema)
	{
		this.Name = ANONYMOUS;
		this.Field = field ?? throw new ArgumentNullException(nameof(field));
		this.Schema = schema;
		this.Direction = ParameterDirection.Input;

		// 关联写入时取值成员与目标字段可能不同，优先采用目标字段的声明。
		var property = field.Token.Property as Metadata.IDataEntitySimplexProperty ?? schema?.Token.Property as Metadata.IDataEntitySimplexProperty;
		if(property != null)
		{
			this.Type = property.Type;
			this.Length = property.Length;
			this.Precision = property.Precision == 0 ? null : property.Precision;
			this.Scale = property.Precision == 0 && property.Scale == 0 ? null : property.Scale;
			this.Nullable = property.Nullable;
		}
	}

	public ParameterExpression(FieldIdentifier field, SchemaMember schema, object value) : this(field, schema) => this.Value = value;
	#endregion

	#region 公共属性
	/// <summary>获取参数名称。</summary>
	/// <remarks>如果参数名为空或问号(?)表示该参数名由集合定义，当该参数被加入到语句的参数集中，该名称将被更改为特定序号的名字。可参考<see cref="StatementBase.Parameters"/>属性的集合。</remarks>
	public string Name { get; set; }

	/// <summary>获取参数对应的字段标识，可能为空。</summary>
	public FieldIdentifier Field { get; }

	/// <summary>获取或设置参数对应的模式成员，可能为空。</summary>
	public SchemaMember Schema { get; set; }

	/// <summary>获取参数的方向。</summary>
	public ParameterDirection Direction { get; }

	/// <summary>获取或设置参数的数据类型。</summary>
	public DataType Type
	{
		get => _type ?? _inferred ?? DataType.Object;
		set
		{
			_type = value == DataType.Object ? null : value;
			_inferred = null;
		}
	}

	/// <summary>获取或设置参数的最大长度。</summary>
	public int Length { get; set; }

	/// <summary>获取或设置参数的精度。</summary>
	public byte? Precision { get; set; }

	/// <summary>获取或设置参数的小数位数。</summary>
	public byte? Scale { get; set; }

	/// <summary>获取或设置参数是否允许空值。</summary>
	public bool? Nullable { get; set; }

	/// <summary>获取或设置参数值。</summary>
	/// <remarks>赋值后 <see cref="IsChanged" /> 为真。空值保留已声明的类型。</remarks>
	public object Value
	{
		get => _value;
		set
		{
			_value = value;

			if(value is not null and not DBNull)
			{
				if(value.GetType().IsEnum)
					_value = System.Convert.ChangeType(value, Enum.GetUnderlyingType(value.GetType()));

				// 推断结果仅对应当前实参，后续赋值仍可重新推断。
				if(_type == null)
					_inferred = Utility.GetDbType(_value);
			}

			_isChanged = true;
		}
	}

	/// <summary>获取一个值，指示 <see cref="Value"/> 属性是否被设置过。</summary>
	public bool IsChanged => _isChanged;
	#endregion

	#region 公共方法
	public ParameterExpression Clone(string name = null) => new(this, name);
	#endregion

	#region 重写方法
	public override string ToString() => this.IsChanged ?
		$"[{this.Direction}]{this.Name} {this.Type} = {this.Value ?? "<NULL>"}" :
		$"[{this.Direction}]{this.Name} {this.Type} @ {this.Schema}";
	#endregion
}
