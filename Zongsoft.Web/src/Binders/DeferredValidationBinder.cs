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

using System.Threading.Tasks;

using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace Zongsoft.Web.Binders;

/// <summary>绑定请求体并延后自动对象验证，由后续写入逻辑执行模型验证。</summary>
/// <param name="factory">MVC 模型绑定器工厂。</param>
/// <param name="metadata">模型元数据提供程序。</param>
/// <remarks>用于请求体参数，保留绑定错误；调用方必须在后续执行服务写入验证或显式模型验证。</remarks>
public sealed class DeferredValidationBinder(IModelBinderFactory factory, IModelMetadataProvider metadata) : IModelBinder
{
	/// <summary>绑定请求体，成功时延后该对象的自动验证。</summary>
	/// <param name="context">模型绑定上下文。</param>
	/// <returns>表示模型绑定的任务。</returns>
	public async Task BindModelAsync(ModelBindingContext context)
	{
		var binder = factory.CreateBinder(new ModelBinderFactoryContext
		{
			Metadata = metadata.GetMetadataForType(context.ModelType),
			BindingInfo = new BindingInfo { BindingSource = BindingSource.Body },
			CacheToken = context.ModelMetadata,
		});
		await binder.BindModelAsync(context);

		if(context.Result is { IsModelSet: true, Model: { } model })
		{
			if(!context.ValidationState.TryGetValue(model, out var entry) || entry == null)
				context.ValidationState[model] = entry = new ValidationStateEntry();

			entry.SuppressValidation = true;
		}
	}
}
