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
using System.ComponentModel.DataAnnotations;

namespace Zongsoft.Data;

/// <summary>提供独立模型验证的类型、数据、成员范围和服务上下文。</summary>
public sealed class ModelValidatorContext
{
	#region 成员字段
	private readonly IServiceProvider _serviceProvider;
	#endregion

	#region 构造函数
	/// <summary>创建指定声明类型的模型验证上下文。</summary>
	/// <param name="modelType">模型的声明类型，字典及匿名对象使用此类型的模型描述器。</param>
	/// <param name="data">模型、匿名对象或数据字典。</param>
	public ModelValidatorContext(Type modelType, object data)
	{
		ArgumentNullException.ThrowIfNull(modelType);
		ArgumentNullException.ThrowIfNull(data);
		this.ModelType = Model.GetModelType(modelType);
		this.Data = data as IDataDictionary ?? DataDictionary.GetDictionary(data);
		this.Members = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		this.States = new Dictionary<object, object>();
	}

	/// <summary>创建使用指定服务提供程序的模型验证上下文。</summary>
	/// <param name="modelType">模型的声明类型，字典及匿名对象使用此类型的模型描述器。</param>
	/// <param name="data">模型、匿名对象或数据字典。</param>
	/// <param name="serviceProvider">独立验证时使用的服务提供程序；指定数据服务时优先使用数据服务的服务提供程序。</param>
	public ModelValidatorContext(Type modelType, object data, IServiceProvider serviceProvider) : this(modelType, data)
	{
		_serviceProvider = serviceProvider;
	}

	/// <summary>创建关联指定数据服务的模型验证上下文。</summary>
	/// <param name="modelType">模型的声明类型，字典及匿名对象使用此类型的模型描述器。</param>
	/// <param name="data">模型、匿名对象或数据字典。</param>
	/// <param name="dataService">指定的数据服务。</param>
	public ModelValidatorContext(Type modelType, object data, IDataService dataService) : this(modelType, data)
	{
		this.DataService = dataService;
	}
	#endregion

	#region 公共属性
	/// <summary>获取模型的声明类型。</summary>
	public Type ModelType { get; }
	/// <summary>获取原始模型数据，验证不会回填或修改此数据。</summary>
	public IDataDictionary Data { get; }
	/// <summary>获取当前数据服务，独立模型验证时可以为空。</summary>
	public IDataService DataService { get; init; }
	/// <summary>获取需要验证的成员名称集合，忽略名称大小写，默认空集表示不执行成员规则。</summary>
	/// <remarks>字典或匿名对象仅填入此集合指定且描述器支持的成员；类型特性和模型验证接口仍按阶段执行。</remarks>
	public ISet<string> Members { get; }
	/// <summary>获取传递给标准验证上下文的附加信息。</summary>
	public IDictionary<object, object> States { get; }
	#endregion

	#region 内部方法
	internal ValidationContext CreateValidationContext(object model)
	{
		var context = new ValidationContext(model, this.DataService?.ServiceProvider ?? _serviceProvider, this.States);
		context.Items[typeof(ModelValidatorContext)] = this;
		return context;
	}
	#endregion

	#region 静态方法
	/// <summary>获取标准验证上下文关联的模型验证上下文，独立的标准验证返回空值。</summary>
	/// <param name="context">标准验证上下文。</param>
	/// <returns>关联的模型验证上下文，未关联时返回空值。</returns>
	public static ModelValidatorContext GetContext(ValidationContext context)
	{
		ArgumentNullException.ThrowIfNull(context);
		return context.Items.TryGetValue(typeof(ModelValidatorContext), out var value) ? value as ModelValidatorContext : null;
	}
	#endregion
}
