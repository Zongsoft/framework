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
	private static readonly AsyncLocal<ExecutionScope> _scope = new();

	/// <summary>执行一个语句单元或语句组。</summary>
	/// <param name="context">当前数据访问上下文。</param>
	/// <param name="statement">待执行的语句或语句组。</param>
	/// <param name="executor">执行实际语句的执行器，负责从属语句的继续条件。</param>
	/// <param name="cancellation">操作的取消令牌。</param>
	/// <returns>表示执行单元完成的任务。</returns>
	/// <remarks>执行前回调按声明发现顺序调用，成功回调按相反顺序调用；异常直接传播，事务仍由调用者管理。</remarks>
	public static async ValueTask ExecuteAsync(IDataAccessContext context, IStatementBase statement, IDataExecutor executor, CancellationToken cancellation = default)
	{
		ArgumentNullException.ThrowIfNull(executor);

		await ExecuteAsync(context, statement, async token =>
		{
			await ExecuteCoreAsync(context, statement, executor, token).ConfigureAwait(false);
			return true;
		}, cancellation).ConfigureAwait(false);
	}

	internal static async ValueTask<bool> ExecuteAsync(IDataAccessContext context, IStatementBase statement, Func<CancellationToken, ValueTask<bool>> execute, CancellationToken cancellation)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(statement);
		cancellation.ThrowIfCancellationRequested();

		if(IsPrepared(context, statement))
			return await execute(cancellation).ConfigureAwait(false);

		var scope = new ExecutionScope(context, _scope.Value);
		Dictionary<IStatementExecutionFeature, List<IStatementBase>> features = null;
		List<Registration> registrations = null;

		foreach(var member in Enumerate(statement))
		{
			cancellation.ThrowIfCancellationRequested();
			if(!scope.Statements.Add(member) || IsPrepared(context, member))
				continue;

			var feature = member.Features.Get<IStatementExecutionFeature>();
			if(feature == null)
				continue;

			if(features == null)
			{
				features = new(ReferenceEqualityComparer.Instance);
				registrations = [];
			}

			if(!features.TryGetValue(feature, out var declarations))
			{
				declarations = [];
				features.Add(feature, declarations);
				registrations.Add(new Registration(feature, declarations.AsReadOnly()));
			}

			declarations.Add(member);
		}

		var count = registrations?.Count ?? 0;
		var executing = false;
		_scope.Value = scope;

		try
		{
			for(var i = 0; i < count; i++)
			{
				cancellation.ThrowIfCancellationRequested();
				var registration = registrations[i];
				await registration.Feature.OnExecutingAsync(context, registration.Statements, cancellation).ConfigureAwait(false);
			}

			executing = true;
			var result = await execute(cancellation).ConfigureAwait(false);
			executing = false;

			for(var i = count - 1; i >= 0; i--)
			{
				cancellation.ThrowIfCancellationRequested();
				await registrations[i].Feature.OnExecutedAsync(context, registrations[i].Statements, cancellation).ConfigureAwait(false);
			}

			return result;
		}
		catch(Exception exception) when(!executing && context is DataExecuteContext execution)
		{
			// 语句特性可能访问其它数据源，其异常不交给当前命令的驱动转换。
			execution.ExecutionFailure = new(exception);
			throw;
		}
		finally { _scope.Value = scope.Parent; }
	}

	private static bool IsPrepared(IDataAccessContext context, IStatementBase statement)
	{
		for(var scope = _scope.Value; scope != null; scope = scope.Parent)
		{
			if(ReferenceEquals(scope.Context, context) && scope.Statements.Contains(statement))
				return true;
		}

		return false;
	}

	private static async ValueTask ExecuteCoreAsync(IDataAccessContext context, IStatementBase statement, IDataExecutor executor, CancellationToken cancellation)
	{
		cancellation.ThrowIfCancellationRequested();

		if(statement is StatementGroup group)
		{
			foreach(var member in group.Statements)
				await ExecuteAsync(context, member, executor, cancellation).ConfigureAwait(false);

			if(group.HasSlaves)
			{
				foreach(var slave in group.Slaves)
					await ExecuteAsync(context, slave, executor, cancellation).ConfigureAwait(false);
			}
		}
		else if(executor is DataExecutor dispatcher)
			await dispatcher.ExecuteCoreAsync(context, statement, cancellation).ConfigureAwait(false);
		else
			await executor.ExecuteAsync(context, statement, cancellation).ConfigureAwait(false);
	}

	//只展开分组结构，普通语句的从属执行仍由对应执行器控制。
	internal static IEnumerable<IStatementBase> Unwrap(IEnumerable<IStatementBase> statements)
	{
		foreach(var statement in statements)
		{
			if(statement is StatementGroup group)
			{
				foreach(var member in Unwrap(group.Statements))
					yield return member;

				if(group.HasSlaves)
				{
					foreach(var slave in Unwrap(group.Slaves))
						yield return slave;
				}
			}
			else
				yield return statement;
		}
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

	private sealed class ExecutionScope(IDataAccessContext context, ExecutionScope parent)
	{
		public readonly IDataAccessContext Context = context;
		public readonly ExecutionScope Parent = parent;
		public readonly HashSet<IStatementBase> Statements = new(ReferenceEqualityComparer.Instance);
	}

	private readonly record struct Registration(IStatementExecutionFeature Feature, IReadOnlyList<IStatementBase> Statements);
}
