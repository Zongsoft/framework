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

using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Zongsoft.Data;

/// <summary>提供独立的同步和异步模型验证功能。</summary>
/// <remarks>同时实现 <see cref="IDataServiceValidator"/> 的对象，必须在其新增、更新和增改验证入口中，在业务准备完成后执行写入范围内的模型验证。</remarks>
public interface IModelValidator
{
	/// <summary>验证模型，并将错误追加到指定集合。</summary>
	/// <param name="context">模型验证上下文。</param>
	/// <param name="results">接收验证错误的集合，空值表示不收集错误。</param>
	/// <returns>验证通过返回真；否则返回假，并在非空的结果集合中追加至少一项错误。</returns>
	/// <remarks>同步入口不阻塞等待异步验证规则。</remarks>
	bool TryValidate(ModelValidatorContext context, ICollection<ValidationResult> results = null);

	/// <summary>异步验证模型，不收集验证错误。</summary>
	/// <param name="context">模型验证上下文。</param>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>表示验证是否通过的任务。</returns>
	ValueTask<bool> TryValidateAsync(ModelValidatorContext context, CancellationToken cancellation = default) => this.TryValidateAsync(context, null, cancellation);

	/// <summary>异步验证模型，并将错误追加到指定集合。</summary>
	/// <param name="context">模型验证上下文。</param>
	/// <param name="results">接收验证错误的集合，空值表示不收集错误。</param>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>验证通过返回真；否则返回假，并在非空的结果集合中追加至少一项错误。</returns>
	ValueTask<bool> TryValidateAsync(ModelValidatorContext context, ICollection<ValidationResult> results, CancellationToken cancellation = default);
}
