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

using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.Exploring;

/// <summary>提供从模型与映射元数据到逻辑描述的转换。</summary>
public static class ExplorerExtension
{
	/// <summary>将模型转换为表格描述。</summary>
	/// <param name="model">模型描述。</param>
	/// <returns>独立的表格描述。</returns>
	public static Tablature ToTablature(this ModelDescriptor model)
	{
		ArgumentNullException.ThrowIfNull(model);
		var fields = new List<Field>();
		var associations = new List<Tablature.Association>();

		foreach(var property in model.Properties)
		{
			if(property.IsSimplex(out var simplex))
			{
				fields.Add(new Field(simplex.Name, simplex.DataType ?? DataType.Get(simplex.Type) ?? DataType.Object)
				{
					Title = simplex.Label,
					Description = simplex.Description,
					Role = simplex.Role,
					Length = simplex.Length == 0 ? null : simplex.Length,
					Precision = simplex.Precision == 0 ? null : simplex.Precision,
					Scale = simplex.Precision == 0 && simplex.Scale == 0 ? null : simplex.Scale,
					Nullable = simplex.Nullable,
					Sortable = simplex.Sortable,
				});
			}
			else if(property.IsComplex(out var complex))
			{
				var target = GetTarget(model, complex);
				if(string.IsNullOrWhiteSpace(target))
					throw new InvalidOperationException(string.Format(Properties.Resources.Model_AssociationTargetMissing_Message, model.QualifiedName, complex.Name, complex.Port));

				associations.Add(new(complex.Name, target, complex.Multiplicity) { Title = complex.Label, Description = complex.Description });
			}
		}

		return new Tablature(model.Namespace, model.Name, fields, model.Key.Select(static key => key.Name), associations) { Title = model.Title, Description = model.Description };
	}

	/// <summary>将当前映射中的实体转换为表格描述。</summary>
	/// <param name="entity">映射实体。</param>
	/// <returns>独立的表格描述。</returns>
	public static Tablature ToTablature(this IDataEntity entity)
	{
		ArgumentNullException.ThrowIfNull(entity);
		var fields = new List<Field>();
		var associations = new List<Tablature.Association>();
		IDataEntitySimplexProperty[] keys = null;
		var hierarchy = new Stack<IDataEntity>();

		for(var current = entity; current != null; current = DataEntityUtility.Locate(current, current.BaseName))
		{
			if(hierarchy.Contains(current))
				throw new InvalidOperationException(Properties.Resources.Mapping_CircularReference_Message);

			hierarchy.Push(current);
			if(keys is not { Length: > 0 })
				keys = current.Key;
		}

		// 先合并同名成员，再解析最终生效的关联，覆盖时保留原位置。
		var properties = new OrderedDictionary<string, IDataEntityProperty>(StringComparer.OrdinalIgnoreCase);
		foreach(var current in hierarchy)
		{
			foreach(var property in current.Properties)
				properties[property.Name] = property;
		}

		foreach(var property in properties.Values)
		{
			if(property.IsSimplex(out var simplex))
			{
				fields.Add(new Field(simplex.Name, simplex.Type)
				{
					Title = simplex.GetLabel(),
					Description = simplex.GetDescription(),
					Length = simplex.Length == 0 ? null : simplex.Length,
					Precision = simplex.Precision == 0 ? null : simplex.Precision,
					Scale = simplex.Precision == 0 && simplex.Scale == 0 ? null : simplex.Scale,
					Nullable = simplex.Nullable,
					Sortable = simplex.Sortable,
				});
			}
			else if(property.IsComplex(out var complex))
			{
				associations.Add(new(complex.Name, complex.GetTarget().QualifiedName, complex.Multiplicity)
				{
					Title = complex.GetLabel(),
					Description = complex.GetDescription(),
				});
			}
		}

		return new Tablature(entity.Namespace, entity.Name, fields, keys?.Select(static key => key.Name), associations)
		{
			Title = entity.GetTitle(),
			Description = entity.GetDescription(),
		};
	}

	/// <summary>根据命令声明和已知的首个结果集创建操作描述。</summary>
	/// <param name="command">命令声明。</param>
	/// <param name="result">首个结果集字段，未知时为空引用。</param>
	/// <returns>独立的操作描述。</returns>
	public static Procedure ToProcedure(this IDataCommand command, IEnumerable<Field> result = null)
	{
		ArgumentNullException.ThrowIfNull(command);
		var parameters = command.Parameters.Select(static parameter => new Procedure.Parameter(parameter));
		return command.IsAnonymous ?
			new(parameters, result) { Mutability = command.Mutability } :
			new(command.Namespace, command.Name, parameters, result) { Mutability = command.Mutability };
	}

	private static string GetTarget(ModelDescriptor model, ModelPropertyDescriptor.ComplexPropertyDescriptor property)
	{
		var port = property.Port;
		if(!string.IsNullOrWhiteSpace(port) && !port.Contains(':'))
			return Qualify(model, port);

		// 跳跃关联的 CLR 属性类型是最终目标。没有类型时，只使用模型中已知的直接导航。
		if(property.Type != null)
			return property.Target?.QualifiedName;

		var index = port?.IndexOf(':') ?? -1;
		if(index <= 0 || index == port.Length - 1)
			return null;

		var name = Qualify(model, port[..index]);
		var foreign = string.Equals(name, model.QualifiedName, StringComparison.OrdinalIgnoreCase) ? model : null;

		if(foreign == null)
		{
			foreach(var member in model.Properties)
			{
				if(!member.IsComplex(out var link) || link.Type == null || link.Port?.Contains(':') == true)
					continue;

				var target = string.IsNullOrWhiteSpace(link.Port) ? link.Target?.QualifiedName : Qualify(model, link.Port);
				if(string.Equals(name, target, StringComparison.OrdinalIgnoreCase))
				{
					foreign = link.Target;
					break;
				}
			}
		}

		if(foreign == null || !foreign.Properties.TryGetValue(port[(index + 1)..], out var next))
			return null;
		if(next.IsSimplex())
			return name;

		var association = (ModelPropertyDescriptor.ComplexPropertyDescriptor)next;
		if(!string.IsNullOrWhiteSpace(association.Port) && !association.Port.Contains(':'))
			return Qualify(foreign, association.Port);

		return association.Type == null ? null : association.Target?.QualifiedName;

		static string Qualify(ModelDescriptor owner, string port) => port.Contains('.') ? port : DataUtility.Qualify(port, owner.Namespace);
	}
}
