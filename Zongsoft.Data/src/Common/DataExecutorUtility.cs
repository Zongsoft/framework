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
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Features;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Common;

/// <summary>统一应用语句执行特性，并将实际语句交给指定执行器。</summary>
public static class DataExecutorUtility
{
	/// <summary>执行一个语句单元或语句组。</summary>
	/// <param name="context">当前数据访问上下文。</param>
	/// <param name="statement">待执行的语句或语句组。</param>
	/// <param name="executor">执行实际语句的执行器，负责从属语句的继续条件。</param>
	/// <param name="cancellation">操作的取消令牌。</param>
	/// <returns>表示执行单元完成的任务。</returns>
	/// <remarks>执行前回调按声明发现顺序调用，成功回调按相反顺序调用；异常直接传播，事务仍由调用者管理。</remarks>
	public static async ValueTask ExecuteAsync(IDataAccessContext context, IStatementBase statement, IDataExecutor executor, CancellationToken cancellation = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(statement);
		ArgumentNullException.ThrowIfNull(executor);
		cancellation.ThrowIfCancellationRequested();

		var features = new Dictionary<IStatementExecutionFeature, List<IStatementBase>>(ReferenceEqualityComparer.Instance);
		var registrations = new List<Registration>();

		foreach(var member in Enumerate(statement))
		{
			cancellation.ThrowIfCancellationRequested();
			var feature = member.Features.Get<IStatementExecutionFeature>();
			if(feature == null)
				continue;

			if(!features.TryGetValue(feature, out var declarations))
			{
				declarations = [];
				features.Add(feature, declarations);
				registrations.Add(new Registration(feature, declarations.AsReadOnly()));
			}

			declarations.Add(member);
		}

		foreach(var registration in registrations)
		{
			cancellation.ThrowIfCancellationRequested();
			await registration.Feature.OnExecutingAsync(context, registration.Statements, cancellation).ConfigureAwait(false);
		}

		await ExecuteCoreAsync(context, statement, executor, cancellation).ConfigureAwait(false);

		for(var i = registrations.Count - 1; i >= 0; i--)
		{
			cancellation.ThrowIfCancellationRequested();
			await registrations[i].Feature.OnExecutedAsync(context, registrations[i].Statements, cancellation).ConfigureAwait(false);
		}
	}

	internal static async ValueTask ExecuteCoreAsync(IDataAccessContext context, IStatementBase statement, IDataExecutor executor, CancellationToken cancellation)
	{
		cancellation.ThrowIfCancellationRequested();
		if(statement is StatementGroup group)
		{
			foreach(var member in group.Statements)
				await ExecuteCoreAsync(context, member, executor, cancellation).ConfigureAwait(false);

			if(group.HasSlaves)
			{
				foreach(var slave in group.Slaves)
					await ExecuteCoreAsync(context, slave, executor, cancellation).ConfigureAwait(false);
			}
		}
		else
			await executor.ExecuteAsync(context, statement, cancellation).ConfigureAwait(false);
	}

	private static IEnumerable<IStatementBase> Enumerate(IStatementBase statement)
	{
		yield return statement;

		if(statement is StatementGroup group)
		{
			foreach(var member in group.Statements)
			{
				foreach(var descendant in Enumerate(member))
					yield return descendant;
			}
		}

		if(statement.HasSlaves)
		{
			foreach(var slave in statement.Slaves)
			{
				foreach(var descendant in Enumerate(slave))
					yield return descendant;
			}
		}
	}

	private readonly record struct Registration(IStatementExecutionFeature Feature, IReadOnlyList<IStatementBase> Statements);
}
