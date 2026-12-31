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

using Zongsoft.Collections;

namespace Zongsoft.Data.Exploring;

/// <summary>表示表、视图等具有行列结构的数据对象。</summary>
public sealed class Tablature
{
	#region 构造函数
	/// <summary>创建表格描述，按给定顺序引用主键字段。</summary>
	/// <param name="namespace">所属命名空间。</param>
	/// <param name="name">逻辑名称。</param>
	/// <param name="fields">按顺序排列的字段。</param>
	/// <param name="key">主键字段名称序列。</param>
	/// <param name="associations">关联序列。</param>
	public Tablature(string @namespace, string name, IEnumerable<Field> fields, IEnumerable<string> key = null, IEnumerable<Association> associations = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		this.Name = name;
		this.Namespace = @namespace;
		this.QualifiedName = DataUtility.Qualify(name, @namespace);
		this.Fields = new(fields, static field => field.Name);
		this.Associations = new(associations ?? [], static association => association.Name);

		List<Field> keys = null;
		foreach(var member in key ?? [])
		{
			if(!this.Fields.TryGetValue(member, out var field) || keys?.Contains(field) == true)
				throw new ArgumentException(string.Format(Properties.Resources.Tablature_InvalidKey_Message, member), nameof(key));

			(keys ??= []).Add(field);
		}

		this.Key = keys == null ? [] : keys.AsReadOnly();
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
	/// <summary>获取按主键顺序排列的字段。</summary>
	public IReadOnlyList<Field> Key { get; }
	/// <summary>获取字段集。</summary>
	public ReadOnlyNamedCollection<Field> Fields { get; }
	/// <summary>获取关联集。</summary>
	public ReadOnlyNamedCollection<Association> Associations { get; }
	#endregion

	#region 嵌套子类
	/// <summary>表示指向另一个数据对象的关联。</summary>
	public sealed class Association
	{
		/// <summary>创建关联描述。</summary>
		/// <param name="name">关联名称。</param>
		/// <param name="target">目标对象的逻辑名称。</param>
		/// <param name="multiplicity">关联基数。</param>
		public Association(string name, string target, Metadata.DataAssociationMultiplicity multiplicity)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(name);
			ArgumentException.ThrowIfNullOrWhiteSpace(target);
			this.Name = name;
			this.Target = target;
			this.Multiplicity = multiplicity;
		}

		/// <summary>获取名称。</summary>
		public string Name { get; }
		/// <summary>获取或设置标题。</summary>
		public string Title { get; set; }
		/// <summary>获取或设置描述。</summary>
		public string Description { get; set; }
		/// <summary>获取目标对象的逻辑名称。</summary>
		public string Target { get; }
		/// <summary>获取关联基数。</summary>
		public Metadata.DataAssociationMultiplicity Multiplicity { get; }
	}
	#endregion
}
