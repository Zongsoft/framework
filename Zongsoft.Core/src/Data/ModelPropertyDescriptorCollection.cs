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
using System.Collections.ObjectModel;

namespace Zongsoft.Data;

public class ModelPropertyDescriptorCollection(ModelDescriptor model) : KeyedCollection<string, ModelPropertyDescriptor>(StringComparer.OrdinalIgnoreCase)
{
	#region 私有字段
	private readonly ModelDescriptor _model = model ?? throw new ArgumentNullException(nameof(model));
	#endregion

	#region 内部方法
	internal int AddRange(IEnumerable<ModelPropertyDescriptor> properties)
	{
		if(properties == null)
			throw new ArgumentNullException(nameof(properties));

		int count = 0;

		foreach(var property in properties)
		{
			this.Add(property);
			count++;
		}

		return count;
	}

	internal void Rename(ModelPropertyDescriptor item, string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		this.ChangeItemKey(item, name);
	}
	#endregion

	#region 重写方法
	protected override string GetKeyForItem(ModelPropertyDescriptor item) => item.Name;
	protected override void InsertItem(int index, ModelPropertyDescriptor item)
	{
		this.Validate(item);
		base.InsertItem(index, item);
		item.Model = _model;
	}

	protected override void SetItem(int index, ModelPropertyDescriptor item)
	{
		this.Validate(item);

		var previous = this[index];
		if(ReferenceEquals(previous, item))
			return;

		if(this.TryGetValue(item.Name, out var existing) && !ReferenceEquals(previous, existing))
			throw new ArgumentException(string.Format(Properties.Resources.Error_KeyIsDuplicated_Message, item.Name, _model.QualifiedName), nameof(item));

		this.Replace(previous, item, () => base.SetItem(index, item));
	}

	protected override void RemoveItem(int index)
	{
		this.Replace(this[index], null, () => base.RemoveItem(index));
	}

	protected override void ClearItems()
	{
		if(_model.HasKey)
			_model.ChangeKey([], Clear);
		else
			Clear();

		void Clear()
		{
			foreach(var item in this)
				item.Model = null;

			base.ClearItems();
		}
	}
	#endregion

	#region 私有方法
	private void Validate(ModelPropertyDescriptor item)
	{
		ArgumentNullException.ThrowIfNull(item);
		ArgumentException.ThrowIfNullOrWhiteSpace(item.Name);

		if(item.Model != null && !ReferenceEquals(item.Model, _model))
			throw new InvalidOperationException(string.Format(Properties.Resources.Model_PropertyAlreadyOwned_Message, item.Name, item.Model.QualifiedName));
	}

	private void Replace(ModelPropertyDescriptor item, ModelPropertyDescriptor replacement, Action update)
	{
		if(!item.IsSimplex(out var member) || !member.IsPrimaryKey)
		{
			Apply();
			return;
		}

		//仅原位替换同名单值属性时保留主键位置
		var key = _model.Key;
		if(replacement is ModelPropertyDescriptor.SimplexPropertyDescriptor simplex && this.Comparer.Equals(item.Name, replacement.Name))
			_model.ChangeKey([.. key.Select(property => ReferenceEquals(property, item) ? simplex : property)], Apply);
		else
			_model.ChangeKey([.. key.Where(property => !ReferenceEquals(property, item))], Apply);

		void Apply()
		{
			update();
			item.Model = null;

			if(replacement != null)
				replacement.Model = _model;
		}
	}
	#endregion
}