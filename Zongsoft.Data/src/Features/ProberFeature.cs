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
	/// <param name="mutability">数据变化性。空值表示未知，仅声明只读时允许受限查询。</param>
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
	/// <param name="mutability">数据变化性。空值表示未知，仅声明只读时允许受限查询。</param>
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
	/// <param name="positional">驱动支持的位置占位符。</param>
	/// <param name="cancellation">取消令牌。</param>
	/// <returns>首个结果集的字段，无法确定时为空引用。</returns>
	protected async ValueTask<IReadOnlyList<Field>> ProbeTextAsync(IDataSource source, IDataCommand command, string positional, CancellationToken cancellation)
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
			if(!probe.Parameters.TryGetValue(parameter.Name, out var resolved) || resolved.Alias != parameter.Alias && (positional == null || resolved.Alias != positional))
				throw InvalidParameter(parameter.Name);
		}

		return probe.Result;
	}

	/// <summary>先校验原始占位符，再按脚本顺序绑定声明，补全相容的元数据。</summary>
	/// <param name="parameters">调用方提供的声明。</param>
	/// <param name="detected">按出现顺序探查到的参数。</param>
	/// <param name="prefixes">驱动允许在声明中使用的名称前缀。</param>
	/// <param name="comparer">驱动绑定物理名称的比较器。</param>
	/// <param name="positional">驱动的位置占位符，空值表示仅按名称匹配。</param>
	/// <returns>按脚本顺序排列的参数。</returns>
	protected static IReadOnlyList<Procedure.Parameter> ResolveParameters(IReadOnlyList<Procedure.Parameter> parameters, IEnumerable<Procedure.Parameter> detected,
		string prefixes = "", StringComparer comparer = null, string positional = null)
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

		if(positional != null && slots.Count > 0 && slots.GetAt(0).Value.Alias == positional)
		{
			for(int i = 0; i < parameters.Count; i++)
			{
				var parameter = parameters[i];
				if(i >= slots.Count || !string.IsNullOrEmpty(parameter.Alias) && parameter.Alias != positional)
					throw InvalidParameter(parameter.Name);

				slots.SetAt(i, Bind(parameter, slots.GetAt(i).Value, positional));
			}

			return [.. slots.Values];
		}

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

	#region 嵌套子类
	/// <summary>提供逐词扫描、空白与注释跳过及单语句校验。驱动负责识别具体词项。</summary>
	/// <param name="script">脚本内容。</param>
	/// <param name="strict">是否要求单条语句并拒绝歧义词法。</param>
	/// <param name="nested">是否允许嵌套块注释。</param>
	protected abstract class ScriptScanner(string script, bool strict = true, bool nested = false)
	{
		/// <summary>获取当前脚本。</summary>
		protected string Script { get; } = script;
		/// <summary>获取是否执行严格词法检查。</summary>
		protected bool Strict { get; } = strict;

		/// <summary>按出现顺序枚举参数占位符。</summary>
		/// <param name="cancellation">取消令牌。</param>
		/// <returns>包含前缀的占位符。</returns>
		public IEnumerable<string> ScanParameters(CancellationToken cancellation)
		{
			foreach(var token in this.ScanTokens(cancellation))
			{
				if(token.IsParameter)
					yield return this.Script[token.Range];
			}
		}

		/// <summary>跳过空白及注释，按顺序返回词项范围。</summary>
		/// <param name="cancellation">取消令牌。</param>
		/// <returns>词项范围以及是否为参数。</returns>
		public IEnumerable<(System.Range Range, bool IsParameter)> ScanTokens(CancellationToken cancellation)
		{
			var end = false;
			for(int index = 0; index < this.Script.Length;)
			{
				cancellation.ThrowIfCancellationRequested();
				var start = index;
				var ch = this.Script[index];

				if(char.IsWhiteSpace(ch))
				{
					index++;
					continue;
				}

				if(this.IsLineComment(index))
				{
					while(index < this.Script.Length && this.Script[index] is not ('\r' or '\n'))
						index++;

					continue;
				}

				if(ch == '/' && this.Peek(index + 1) == '*')
				{
					index = this.SkipBlock(index + 2);
					continue;
				}

				if(this.Strict && (end || ch == '\0'))
					throw UnsupportedScript();

				if(ch == ';')
					end = true;

				var parameter = this.ReadToken(ref index);
				yield return (start..index, parameter);
			}
		}

		/// <summary>读取指定位置的字符，超出末尾时返回空字符。</summary>
		/// <param name="index">字符位置。</param>
		/// <returns>该位置的字符，超出末尾时返回空字符。</returns>
		protected char Peek(int index) => index < this.Script.Length ? this.Script[index] : '\0';

		/// <summary>判断当前位置是否为行注释的开头。</summary>
		/// <param name="index">待检查的起始位置。</param>
		/// <returns>是否为行注释。</returns>
		protected virtual bool IsLineComment(int index) => this.Script[index] == '-' && this.Peek(index + 1) == '-';

		/// <summary>读取一个词项并推进位置，返回是否为参数。</summary>
		/// <param name="index">读取前为词项起点，返回时指向下一个位置。</param>
		/// <returns>词项是否为参数。</returns>
		protected virtual bool ReadToken(ref int index)
		{
			var ch = this.Script[index++];
			if(ch is '\'' or '"')
				this.SkipQuoted(ref index, ch);
			else if(this.IsName(ch))
			{
				while(index < this.Script.Length && this.IsName(this.Script[index]))
					index++;
			}

			return false;
		}

		/// <summary>判断字符是否属于普通标识符。</summary>
		/// <param name="ch">待检查的字符。</param>
		/// <returns>是否为标识符字符。</returns>
		protected virtual bool IsName(char ch) => char.IsLetterOrDigit(ch) || ch == '_';

		/// <summary>跳过带引号的内容，支持成对引号及可选的反斜杠转义。</summary>
		/// <param name="index">起始引号后的首个位置，返回时指向结束引号之后。</param>
		/// <param name="quote">引号字符。</param>
		/// <param name="escape">是否处理反斜杠转义。</param>
		protected void SkipQuoted(ref int index, char quote, bool escape = false)
		{
			while(index < this.Script.Length)
			{
				if(this.Script[index] == '\\' && index + 1 < this.Script.Length)
				{
					if(this.Strict && this.Script[index + 1] == quote)
						throw UnsupportedScript();

					if(escape)
					{
						index += 2;
						continue;
					}
				}

				if(this.Script[index++] != quote)
					continue;
				if(this.Peek(index) != quote)
					return;

				index++;
			}

			if(this.Strict)
				throw UnsupportedScript();
		}

		/// <summary>以首尾相同的标记跳过定界文本，未找到起始标记时返回假。</summary>
		/// <param name="index">首个定界符的位置，返回时指向已读取内容之后。</param>
		/// <returns>是否读到了定界文本。</returns>
		protected bool SkipDelimited(ref int index)
		{
			var start = index;
			var ch = this.Script[index++];
			while(index < this.Script.Length && (char.IsLetterOrDigit(this.Script[index]) || this.Script[index] == '_'))
				index++;

			if(this.Peek(index) != ch)
				return false;

			var delimiter = this.Script[start..++index];
			var close = this.Script.IndexOf(delimiter, index, StringComparison.Ordinal);
			if(close < 0)
				throw UnsupportedScript();

			index = close + delimiter.Length;
			return true;
		}

		private int SkipBlock(int index)
		{
			var depth = 1;
			while(index < this.Script.Length)
			{
				var ch = this.Script[index++];

				if(ch == '*' && this.Peek(index) == '/')
				{
					index++;
					if(--depth == 0)
						return index;
				}
				else if(ch == '/' && this.Peek(index) == '*' && this.Strict)
				{
					if(!nested)
						throw UnsupportedScript();

					index++;
					depth++;
				}
			}

			if(this.Strict)
				throw UnsupportedScript();

			return index;
		}
	}
	#endregion
}
