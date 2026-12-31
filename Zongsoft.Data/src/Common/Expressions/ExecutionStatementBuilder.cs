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
using System.Data;
using System.Threading;
using System.Globalization;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.Common.Expressions;

public class ExecutionStatementBuilder : IStatementBuilder<DataExecuteContext>
{
	#region 公共方法
	/// <summary>根据执行上下文生成命令语句，并按执行选项绑定参数。</summary>
	/// <param name="context">命令执行上下文。</param>
	/// <param name="cancellation">用于取消枚举的令牌。</param>
	/// <returns>返回已绑定参数的命令语句序列。</returns>
	public IAsyncEnumerable<IStatementBase> BuildAsync(DataExecuteContext context, CancellationToken cancellation = default) =>
		Collections.Enumerable.EnumerateAsync<IStatementBase>(this.Build(context), cancellation);
	#endregion

	#region 虚拟方法
	protected virtual ExecutionStatement CreateStatement(DataExecuteContext context) => new(context.Command);
	#endregion

	#region 私有方法
	private IEnumerable<IStatementBase> Build(DataExecuteContext context)
	{
		var statement = this.CreateStatement(context);
		statement.ParameterOffset = statement.Parameters.Count;

		if(context.Options.Strict)
			BindStrictly(context, statement);
		else
			Bind(context, statement);

		yield return statement;
	}

	private static void Bind(DataExecuteContext context, ExecutionStatement statement)
	{
		// 预置参数只供构建器使用，调用方只能按声明的逻辑名传值。
		var resolve = statement.ParameterOffset != 0;
		foreach(var parameter in context.Command.Parameters)
		{
			var expression = Expression.Parameter(parameter);
			if(!string.IsNullOrEmpty(parameter.Alias))
				expression.Name = parameter.Alias;

			resolve |= expression.Name != parameter.Name || expression.Name == ParameterExpression.ANONYMOUS;
			statement.Parameters.Add(expression);
		}

		if(statement.Parameters.Count == 0)
			return;

		if(context.Parameters is not null and not ICollection<Parameter>)
			statement.Outputs = [];

		Utility.ForEachParameter(context.Parameters, (Statement: statement, Resolve: resolve), static (state, input) =>
		{
			if(input?.Direction is ParameterDirection.Output or ParameterDirection.InputOutput or ParameterDirection.ReturnValue)
				state.Statement.Outputs?.Add(input);

			if(input?.Direction is not (ParameterDirection.Input or ParameterDirection.InputOutput))
				return;

			var name = state.Resolve ? state.Statement.GetParameterName(input.Name) : input.Name;
			if(name != null && state.Statement.Parameters.TryGetValue(name, out var parameter))
				parameter.Value = input.Value;
		});
	}

	private static void BindStrictly(DataExecuteContext context, ExecutionStatement statement)
	{
		var inputs = new Dictionary<string, Parameter>(StringComparer.OrdinalIgnoreCase);

		Utility.ForEachParameter(context.Parameters, (Targets: context.Command.Parameters, Inputs: inputs), static (state, input) =>
		{
			if(input == null)
				throw new ArgumentException(Properties.Resources.ExecutionStatement_NullParameter_Message, nameof(DataExecuteContext.Parameters));

			if(!state.Targets.TryGetValue(input.Name, out var target))
				throw new ArgumentException(Properties.Resources.ExecutionStatement_UnknownParameter_Message, input.Name);

			if(input.Direction != target.Direction)
				throw new ArgumentException(
					string.Format(CultureInfo.CurrentCulture, Properties.Resources.ExecutionStatement_InvalidDirection_Message, target.Direction),
					input.Name);

			if(!state.Inputs.TryAdd(input.Name, input))
				throw new ArgumentException(Properties.Resources.ExecutionStatement_DuplicateParameter_Message, input.Name);
		});

		// 执行前回调也可启用严格绑定，此时上下文构造时尚未快照参数。
		if(context.Parameters is not null and not ICollection<Parameter>)
			statement.Outputs = inputs.Values;

		foreach(var target in context.Command.Parameters)
		{
			var name = string.IsNullOrEmpty(target.Alias) ? target.Name : target.Alias;
			var expression = new ParameterExpression(target) { Name = name };
			statement.Parameters.Add(expression);

			if(target.Direction is ParameterDirection.Output or ParameterDirection.ReturnValue)
				continue;

			if(!inputs.TryGetValue(target.Name, out var input) && !target.HasDefaultValue)
				throw new ArgumentException(Properties.Resources.ExecutionStatement_MissingParameter_Message, target.Name);

			expression.Value = ConvertValue(target, input == null ? target.Value : input.Value);
		}
	}

	private static object ConvertValue(IDataCommandParameter target, object value)
	{
		if(value is null or DBNull)
		{
			if(target.Nullable == false)
				throw new ArgumentNullException(target.Name);

			return DBNull.Value;
		}

		if(target.Type.IsArray || target.Type.DbType == DbType.Object)
			return value;

		var type = target.Type.DbType switch
		{
			DbType.Date => typeof(DateOnly),
			DbType.Time => typeof(TimeOnly),
			DbType.DateTime or DbType.DateTime2 when value is DateTimeOffset => throw InvalidType(),
			_ => target.Type.DbType.AsType(),
		};

		if(!type.IsInstanceOfType(value))
		{
			if(type == typeof(DateTimeOffset) && value is DateTime timestamp)
			{
				if(timestamp.Kind == DateTimeKind.Unspecified)
					throw InvalidType();

				value = new DateTimeOffset(timestamp);
			}
			else if(!Zongsoft.Common.Convert.TryConvertValue(value, type, out value))
				throw InvalidType();
		}

		if(target.Length > 0 && (value is string text && text.Length > target.Length || value is byte[] bytes && bytes.Length > target.Length))
			throw new ArgumentOutOfRangeException(target.Name,
				string.Format(CultureInfo.CurrentCulture, Properties.Resources.ExecutionStatement_ValueTooLong_Message, target.Length));

		return value;

		ArgumentException InvalidType() => new(
			string.Format(CultureInfo.CurrentCulture, Properties.Resources.ExecutionStatement_InvalidType_Message, target.Type), target.Name);
	}
	#endregion
}
