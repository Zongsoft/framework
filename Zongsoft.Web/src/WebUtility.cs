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
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

using Zongsoft.Data;
using Zongsoft.Web.Http;

namespace Zongsoft.Web;

public static class WebUtility
{
	#region 常量定义
	private static readonly Microsoft.Net.Http.Headers.MediaTypeHeaderValue TEXT = new("text/*");
	#endregion

	#region 公共方法
	/// <summary>检查服务写入口的模型状态，失败时提供对应响应。</summary>
	/// <param name="controller">当前控制器。</param>
	/// <param name="model">待写入的模型或模型集合。</param>
	/// <param name="service">执行写入的数据服务，空值表示使用 MVC 模型验证。</param>
	/// <param name="result">失败响应，检查通过时为空。</param>
	/// <returns>允许进入服务写入阶段返回真，否则返回假。</returns>
	/// <remarks>服务验证器实现 Data.IModelValidator 时，由后续服务写入执行模型规则；本方法不关闭 Action 之前的自动验证。</remarks>
	public static bool TryValidateModel(this ControllerBase controller, object model, IDataService service, out IActionResult result)
	{
		ArgumentNullException.ThrowIfNull(controller);
		result = null;

		if(controller.ModelState.ErrorCount == 0)
		{
			var valid = service?.Validator is Data.IModelValidator ? controller.ModelState.IsValid : controller.TryValidateModel(model);
			if(valid)
				return true;
		}

		var options = controller.HttpContext.RequestServices.GetService(typeof(IOptions<ApiBehaviorOptions>)) as IOptions<ApiBehaviorOptions>;
		result = options?.Value is { SuppressModelStateInvalidFilter: false } behavior ?
			behavior.InvalidModelStateResponseFactory(controller.ControllerContext) : controller.UnprocessableEntity();
		return false;
	}

	/// <summary>提供可等待的服务写入口模型检查，失败时返回对应响应。</summary>
	/// <param name="controller">当前控制器。</param>
	/// <param name="model">待写入的模型或模型集合。</param>
	/// <param name="service">执行写入的数据服务，空值表示使用 MVC 模型验证。</param>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>包含检查结果及失败响应的任务，通过时响应为空。</returns>
	/// <remarks>默认同步完成检查；异步模型规则由后续数据服务写入执行。</remarks>
	public static ValueTask<(bool IsValid, IActionResult Result)> TryValidateModelAsync(this ControllerBase controller, object model, IDataService service, CancellationToken cancellation = default)
	{
		cancellation.ThrowIfCancellationRequested();
		var valid = TryValidateModel(controller, model, service, out var result);
		return ValueTask.FromResult((valid, result));
	}

	public static IActionResult Paginate(this ControllerBase controller, Paging paging, object data) => Paginate(controller, data, paging);
	public static IActionResult Paginate(this ControllerBase controller, object data, Paging paging)
	{
		ArgumentNullException.ThrowIfNull(controller);

		if(data == null)
			return new NoContentResult();

		if(data is IActionResult result)
			return result;

		//如果数据类型是值类型并且其值等于默认值，则返回HTTP状态为无内容
		if(data.GetType().IsValueType && object.Equals(data, Zongsoft.Common.TypeExtension.GetDefaultValue(data.GetType())))
			return new NoContentResult();

		//设置响应的分页头
		controller.Response.Headers.SetPagination(paging);

		//如果数据是可分页类型则挂载其分页事件
		if(data is IPageable pageable)
		{
			pageable.Paginated += OnPaginatedAsync;
		}
		else
		{
			//如果启用了分页并且无结果，则返回一个空集且设置一个零长度的分页头（注：这项特性是因为前端兼容性而临时添加）
			if(paging != null && paging.IsPaged() && paging.IsEmpty)
			{
				controller.Response.Headers[Headers.Pagination] = $"{paging.Index}/{paging.Count}({paging.Total})";
				return new OkObjectResult(Array.Empty<object>());
			}
		}

		//返回数据
		return new OkObjectResult(data);

		ValueTask OnPaginatedAsync(object sender, PagingEventArgs args, CancellationToken cancellation)
		{
			if(sender is IPageable pageable)
				pageable.Paginated -= OnPaginatedAsync;

			controller.Response.Headers.SetPagination(args.Paging);
			return ValueTask.CompletedTask;
		}
	}

	public static bool HasTextContentType(this HttpRequest request) => request != null && Microsoft.Net.Http.Headers.MediaTypeHeaderValue.TryParse(request.ContentType, out var contentType) && contentType.IsSubsetOf(TEXT);
	public static async Task<string> ReadAsStringAsync(this HttpRequest request, CancellationToken cancellation = default)
	{
		if(request == null)
			throw new ArgumentNullException(nameof(request));

		if(Microsoft.Net.Http.Headers.MediaTypeHeaderValue.TryParse(request.ContentType, out var contentType) && contentType.IsSubsetOf(TEXT))
		{
			var encoding = contentType.Encoding ?? Encoding.UTF8;

			using(var reader = new StreamReader(
				request.Body,
				encoding,
				detectEncodingFromByteOrderMarks: true,
				bufferSize: 1024,
				leaveOpen: true))
			{
				#if NET7_0_OR_GREATER
				return await reader.ReadToEndAsync(cancellation);
				#else
				return await reader.ReadToEndAsync();
				#endif
			}
		}

		return null;
	}

	public static IReadOnlyDictionary<string, object> ToDictionary(this IFormCollection form)
	{
		if(form == null)
			return null;

		var dictionary = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

		foreach(var field in form)
		{
			if(field.Value.Count == 1)
				dictionary[field.Key] = field.Value[0];
			else if(field.Value.Count > 1)
				dictionary[field.Key] = field.Value.ToArray();
			else
				dictionary[field.Key] = field.Value.ToString();
		}

		foreach(var file in form.Files)
		{
			dictionary[file.Name ?? file.FileName] = file.OpenReadStream();
		}

		return dictionary;
	}
	#endregion
}
