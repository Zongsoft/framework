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

using Zongsoft.Data.Common;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Exploring;

namespace Zongsoft.Data.Features;

/// <summary>提供当前驱动的模式探查能力。</summary>
public interface IProberFeature
{
	#region 公共方法
	/// <summary>按声明的数据变化性探查脚本的参数及首个结果集。</summary>
	/// <param name="source">所属数据源。</param>
	/// <param name="mutability">数据变化性。空值表示未知。探查不执行脚本。</param>
	/// <param name="script">待分析的脚本。</param>
	/// <param name="parameters">已知的参数声明。</param>
	/// <param name="cancellation">取消令牌。</param>
	/// <returns>匿名操作描述。</returns>
	ValueTask<Procedure> ProbeAsync(IDataSource source, DataCommandMutability? mutability, string script, IReadOnlyList<Procedure.Parameter> parameters, CancellationToken cancellation = default);

	/// <summary>按命令声明探查首个结果集的元数据。</summary>
	/// <param name="source">所属数据源。</param>
	/// <param name="command">映射中声明的命令。</param>
	/// <param name="cancellation">取消令牌。</param>
	/// <returns>首个结果集字段，无法确定时为空引用。</returns>
	ValueTask<IReadOnlyList<Field>> ProbeAsync(IDataSource source, IDataCommand command, CancellationToken cancellation = default);
	#endregion
}

/// <summary>提供脚本探查所需的参数匹配与校验。</summary>
public abstract class ProberFeature : IProberFeature
{
	#region 公共方法
	/// <summary>按声明的数据变化性探查脚本的参数及首个结果集。</summary>
	/// <param name="source">所属数据源。</param>
	/// <param name="mutability">数据变化性。空值表示未知。探查不执行脚本。</param>
	/// <param name="script">待分析的脚本。</param>
	/// <param name="parameters">已知的参数声明。</param>
	/// <param name="cancellation">取消令牌。</param>
	/// <returns>匿名操作描述。</returns>
	public abstract ValueTask<Procedure> ProbeAsync(IDataSource source, DataCommandMutability? mutability, string script, IReadOnlyList<Procedure.Parameter> parameters, CancellationToken cancellation = default);

	/// <summary>按命令声明探查首个结果集的元数据。</summary>
	/// <param name="source">所属数据源。</param>
	/// <param name="command">映射中声明的命令。</param>
	/// <param name="cancellation">取消令牌。</param>
	/// <returns>首个结果集字段，无法确定时为空引用。</returns>
	public virtual ValueTask<IReadOnlyList<Field>> ProbeAsync(IDataSource source, IDataCommand command, CancellationToken cancellation = default) => default;
	#endregion

	#region 保护方法
	/// <summary>使用映射的完整参数声明探查命名文本命令。</summary>
	/// <param name="source">所属数据源。</param>
	/// <param name="command">映射中的命令。</param>
	/// <param name="cancellation">取消令牌。</param>
	/// <returns>首个结果集的字段，无法确定时为空引用。</returns>
	protected async ValueTask<IReadOnlyList<Field>> ProbeTextAsync(IDataSource source, IDataCommand command, CancellationToken cancellation)
	{
		if(command.Type != DataCommandType.Text)
			return null;

		var script = command.Scriptor?.GetScript(source.Driver.Name);
		if(string.IsNullOrWhiteSpace(script))
			return null;

		var parameters = command.ToProcedure().Parameters;
		var probe = await this.ProbeAsync(source, command.Mutability, script, parameters, cancellation).ConfigureAwait(false);

		if(probe.Parameters.Count != parameters.Count)
			throw InvalidParameter(command.QualifiedName);

		// 命名命令按映射原样执行，不能依赖动态探查补出的物理名称。
		foreach(var parameter in parameters)
		{
			if(!probe.Parameters.TryGetValue(parameter.Name, out var resolved) || resolved.Alias != parameter.Alias)
				throw InvalidParameter(parameter.Name);
		}

		return probe.Result;
	}

	/// <summary>先校验原始占位符，再按脚本顺序绑定声明，补全相容的元数据。</summary>
	/// <param name="parameters">调用方提供的声明。</param>
	/// <param name="detected">按出现顺序探查到的参数。</param>
	/// <param name="prefixes">驱动允许在声明中使用的名称前缀。</param>
	/// <param name="comparer">驱动绑定物理名称的比较器。</param>
	/// <returns>按脚本顺序排列的参数。</returns>
	protected static IReadOnlyList<Procedure.Parameter> ResolveParameters(IReadOnlyList<Procedure.Parameter> parameters, IEnumerable<Procedure.Parameter> detected,
		string prefixes = "", StringComparer comparer = null)
	{
		var slots = new OrderedDictionary<string, Procedure.Parameter>(StringComparer.OrdinalIgnoreCase);
		foreach(var item in detected)
		{
			if(slots.TryAdd(item.Name, item))
				continue;

			var other = slots[item.Name];
			if(other.Name != item.Name || other.Alias != item.Alias || other.Type != item.Type || other.Nullable != item.Nullable ||
			   other.Length != item.Length || other.Precision != item.Precision || other.Scale != item.Scale)
				throw InvalidParameter(item.Name);
		}

		if(parameters.Count == 0)
			return [.. slots.Values];

		comparer ??= StringComparer.Ordinal;
		var matched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		foreach(var parameter in parameters)
		{
			var name = string.IsNullOrEmpty(parameter.Alias) ? parameter.Name : parameter.Alias;
			var key = prefixes.Contains(name[0]) ? name[1..] : name;

			if(!matched.Add(key) || !slots.TryGetValue(key, out var slot) || key != name && slot.Alias != null && name != slot.Alias)
				throw InvalidParameter(parameter.Name);

			var alias = parameter.Alias;
			if(!comparer.Equals(key, slot.Name))
			{
				if(!string.IsNullOrEmpty(alias))
					throw InvalidParameter(parameter.Name);

				alias = slot.Alias ?? slot.Name;
			}

			slots[key] = Bind(parameter, slot, alias);
		}

		return [.. slots.Values];
	}

	private static Procedure.Parameter Bind(Procedure.Parameter parameter, Procedure.Parameter detected, string alias)
	{
		var type = parameter.Type == DataType.Object ? detected.Type : parameter.Type;
		var compatible = type == detected.Type;
		var length = parameter.Length ?? (compatible ? detected.Length : null);
		var precision = parameter.Precision ?? (compatible ? detected.Precision : null);
		var scale = parameter.Scale ?? (compatible ? detected.Scale : null);
		var nullable = parameter.Nullable ?? (compatible ? detected.Nullable : null);

		if(type == parameter.Type && alias == parameter.Alias && length == parameter.Length &&
		   precision == parameter.Precision && scale == parameter.Scale && nullable == parameter.Nullable)
			return parameter;

		return new(parameter.Name, type, parameter.Direction)
		{
			Alias = alias,
			Title = parameter.Title,
			Description = parameter.Description,
			Length = length,
			Precision = precision,
			Scale = scale,
			Nullable = nullable,
			DefaultValue = parameter.HasDefaultValue ? parameter.DefaultValue : Type.Missing,
		};
	}

	/// <summary>创建无法识别或匹配参数的异常。</summary>
	/// <param name="name">参数名称。</param>
	/// <returns>参数异常。</returns>
	protected static ArgumentException InvalidParameter(string name) => new(string.Format(Properties.Resources.Prober_InvalidParameter_Message, name), name);

	/// <summary>创建无法可靠分析脚本的异常。</summary>
	/// <returns>不支持该脚本的异常。</returns>
	protected static NotSupportedException UnsupportedScript() => new(Properties.Resources.Prober_UnsupportedScript_Message);
	#endregion
}
