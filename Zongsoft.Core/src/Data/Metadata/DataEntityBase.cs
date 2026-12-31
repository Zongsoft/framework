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
using System.Collections.Generic;

namespace Zongsoft.Data.Metadata;

/// <summary>表示数据实体的元数据类。</summary>
public class DataEntityBase : IDataEntity, Mapping.IMember
{
	#region 成员字段
	private Mapping _mapping;
	private string _alias;
	#endregion

	#region 构造函数
	protected DataEntityBase(string @namespace, string name, string baseName, bool immutable = false)
	{
		if(string.IsNullOrEmpty(name))
			throw new ArgumentNullException(nameof(name));

		this.Key = [];
		this.Namespace = @namespace;
		this.Name = name;
		this.Alias = null;
		this.QualifiedName = DataUtility.Qualify(this.Name, this.Namespace);
		this.BaseName = baseName;
		this.Immutable = immutable;
		this.Properties = new(this);
	}
	#endregion

	#region 公共属性
	/// <summary>获取登记此定义的映射。</summary>
	public Mapping Mapping => _mapping;

	/// <summary>获取所属命名空间。</summary>
	public string Namespace { get; }

	/// <summary>获取数据实体的名称。</summary>
	public string Name { get; }

	/// <summary>获取数据实体的限定名称。</summary>
	public string QualifiedName { get; }

	/// <summary>获取或设置数据实体的别名。</summary>
	/// <remarks>注意：如果 <see cref="Namespace"/> 属性不为空(<c>null</c>)或空字符串，则该属性默认为：<c>{Namespace}_{Name}</c>。</remarks>
	public string Alias
	{
		get => _alias;
		set => _alias = value ?? (string.IsNullOrEmpty(this.Namespace) ? value : $"{this.Namespace}_{this.Name}");
	}

	/// <summary>获取或设置数据实体继承的父实体名。</summary>
	public string BaseName { get; set; }

	/// <summary>获取或设置数据实体支持的驱动。</summary>
	public string Driver { get; set; }

	/// <summary>获取或设置一个值，指示是否为不可变实体。</summary>
	public bool Immutable { get; set; }

	/// <summary>获取一个值，指示该实体是否定义了主键。</summary>
	public bool HasKey => this.Key.Length > 0;

	/// <summary>获取数据实体的主键。</summary>
	public IDataEntitySimplexProperty[] Key { get; private set; }

	/// <summary>获取数据实体的属性元数据集合。</summary>
	public DataEntityPropertyCollection Properties { get; }
	#endregion

	#region 主键方法
	/// <summary>按指定的成员顺序重新定义实体主键。</summary>
	/// <param name="keys">按主键顺序排列的单值属性名集合。</param>
	public void SetKey(IEnumerable<string> keys) => this.SetKey([.. keys]);

	/// <summary>按指定的成员顺序重新定义实体主键。</summary>
	/// <param name="keys">单值属性名，忽略大小写，重复成员仅保留首次出现的位置。不指定成员则清除主键。</param>
	public void SetKey(params ReadOnlySpan<string> keys)
	{
		if(keys.IsEmpty)
		{
			this.Key = [];
			return;
		}

		var members = new List<IDataEntitySimplexProperty>(keys.Length);

		foreach(var name in keys)
		{
			if(string.IsNullOrEmpty(name))
				continue;

			if(this.Properties.TryGetValue(name, out var property) &&
			   ReferenceEquals(property.Entity, this) &&
			   property.IsSimplex(out var simplex) &&
			   !members.Contains(simplex, ReferenceEqualityComparer.Instance))
				members.Add(simplex);
		}

		this.Key = [.. members];
	}
	#endregion

	#region 显式实现
	void Mapping.IMember.Bind(Mapping mapping)
	{
		//临时定义合并后，其属性可能已经归属另一实体。
		foreach(var property in this.Properties)
		{
			if(!ReferenceEquals(property.Entity, this))
				throw new InvalidOperationException(Zongsoft.Properties.Resources.DataEntityProperty_OwnerReadOnly_Message);
		}

		Mapping.Bind(ref _mapping, mapping);
	}
	#endregion

	#region 重写方法
	public override string ToString() => this.Immutable ? $"{this.QualifiedName}(immutability)" : this.QualifiedName;
	#endregion
}
