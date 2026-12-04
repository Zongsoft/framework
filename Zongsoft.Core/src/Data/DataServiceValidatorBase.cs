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
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Zongsoft.Data;

/// <summary>提供在业务准备完成后执行模型验证的数据服务验证器基类。</summary>
/// <remarks>派生类通过 OnValidateAsync 修整条件和准备数据；公开服务验证入口固定执行顺序。独立模型验证入口不调用业务准备钩子。</remarks>
public abstract class DataServiceValidatorBase : IDataServiceValidator, IModelValidator
{
	#region 成员字段
	private readonly IModelValidator _validator;
	#endregion

	#region 构造函数
	/// <summary>创建使用指定模型验证器的数据服务验证器。</summary>
	/// <param name="validator">模型验证器，空值表示使用 <see cref="ModelValidator.Default"/>。</param>
	protected DataServiceValidatorBase(IModelValidator validator = null) => _validator = validator ?? ModelValidator.Default;
	#endregion

	#region 公共方法
	/// <summary>验证并修整指定服务操作的过滤条件。</summary>
	/// <param name="service">数据服务。</param>
	/// <param name="method">服务操作。</param>
	/// <param name="criteria">过滤条件。</param>
	/// <param name="options">操作选项。</param>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>修整后的条件。</returns>
	public ValueTask<ICondition> ValidateAsync(IDataService service, DataServiceMethod method, ICondition criteria, IDataOptions options, CancellationToken cancellation = default)
	{
		ArgumentNullException.ThrowIfNull(service);
		cancellation.ThrowIfCancellationRequested();
		return this.OnValidateAsync(service, method, criteria, options, cancellation);
	}

	/// <summary>准备写入数据，并验证新增、更新和增改的模型规则。</summary>
	/// <param name="service">数据服务。</param>
	/// <param name="method">服务操作。</param>
	/// <param name="schema">已解析的写入数据模式。</param>
	/// <param name="data">待写入的数据。</param>
	/// <param name="options">写入选项。</param>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>表示服务验证的任务，模型验证失败时抛出 DataArgumentException。</returns>
	public async ValueTask ValidateAsync(IDataService service, DataServiceMethod method, ISchema schema, IDataDictionary data, IDataMutateOptions options, CancellationToken cancellation = default)
	{
		ArgumentNullException.ThrowIfNull(service);
		ArgumentNullException.ThrowIfNull(data);
		cancellation.ThrowIfCancellationRequested();

		await this.OnValidateAsync(service, method, schema, data, options, cancellation);

		if(method.Kind is not (DataAccessMethod.Insert or DataAccessMethod.Update or DataAccessMethod.Upsert))
			return;

		cancellation.ThrowIfCancellationRequested();
		var context = new ModelValidatorContext(Model.GetModelType(service) ?? schema?.ModelType ?? Model.GetModelType(data.Data), data, service);
		var descriptor = Model.GetDescriptor(context.ModelType);

		if(descriptor != null)
		{
			foreach(var property in descriptor.Properties)
			{
				if((schema == null || schema.Find(property.Name) is { Ignored: false }) && (!method.IsUpdate || data.Contains(property.Name)))
					context.Members.Add(property.Name);
			}
		}

		var results = new List<ValidationResult>();

		if(!await this.TryValidateAsync(context, results, cancellation))
		{
			var error = results[0];
			var member = error.MemberNames.FirstOrDefault() ?? string.Empty;
			data.TryGetValue(member, out object value);
			throw new DataArgumentException(member, value, error.ErrorMessage);
		}
	}

	/// <summary>独立验证模型，不执行业务准备。</summary>
	/// <param name="context">模型验证上下文。</param>
	/// <param name="results">接收验证错误的集合，空值表示不收集错误。</param>
	/// <returns>验证通过返回真，否则返回假。</returns>
	public bool TryValidate(ModelValidatorContext context, ICollection<ValidationResult> results = null) => _validator.TryValidate(context, results);

	/// <summary>异步独立验证模型，不收集验证错误，也不执行业务准备。</summary>
	/// <param name="context">模型验证上下文。</param>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>表示验证是否通过的任务。</returns>
	public ValueTask<bool> TryValidateAsync(ModelValidatorContext context, CancellationToken cancellation = default) => this.TryValidateAsync(context, null, cancellation);

	/// <summary>异步独立验证模型，不执行业务准备。</summary>
	/// <param name="context">模型验证上下文。</param>
	/// <param name="results">接收验证错误的集合，空值表示不收集错误。</param>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>表示验证是否通过的任务。</returns>
	public ValueTask<bool> TryValidateAsync(ModelValidatorContext context, ICollection<ValidationResult> results, CancellationToken cancellation = default) => _validator.TryValidateAsync(context, results, cancellation);
	#endregion

	#region 虚拟方法
	/// <summary>修整指定服务操作的过滤条件。</summary>
	/// <param name="service">数据服务。</param>
	/// <param name="method">服务操作。</param>
	/// <param name="criteria">过滤条件。</param>
	/// <param name="options">操作选项。</param>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>修整后的条件，默认返回传入的条件。</returns>
	protected virtual ValueTask<ICondition> OnValidateAsync(IDataService service, DataServiceMethod method, ICondition criteria, IDataOptions options, CancellationToken cancellation) => ValueTask.FromResult(criteria);

	/// <summary>执行业务验证和字段准备，完成后由基类验证新增、更新和增改的模型数据。</summary>
	/// <param name="service">数据服务。</param>
	/// <param name="method">服务操作。</param>
	/// <param name="schema">已解析的写入数据模式。</param>
	/// <param name="data">待写入的数据。</param>
	/// <param name="options">写入选项。</param>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>表示业务准备操作的任务。</returns>
	protected virtual ValueTask OnValidateAsync(IDataService service, DataServiceMethod method, ISchema schema, IDataDictionary data, IDataMutateOptions options, CancellationToken cancellation) => ValueTask.CompletedTask;
	#endregion
}
