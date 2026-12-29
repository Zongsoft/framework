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

using Zongsoft.Collections;
using Zongsoft.Expressions;

namespace Zongsoft.Data;

partial class Condition
{
	/// <summary>表示一次解析、可重复绑定的查询条件表达式。</summary>
	public sealed class Expression : ISpanParsable<Expression>
	{
		#region 成员字段
		private readonly Func<Parameters, ICondition> _bind;
		#endregion

		#region 构造函数
		internal Expression(Term[] terms, Func<Parameters, ICondition> bind)
		{
			this.Terms = Array.AsReadOnly(terms);
			_bind = bind;
		}
		#endregion

		#region 公共成员
		/// <summary>获取按原文起点排列的条件项，包括关联和聚合过滤中的子条件项。</summary>
		public IReadOnlyList<Term> Terms { get; }

		/// <summary>使用本次提供的参数生成独立的条件。全部条件均被忽略时返回空引用。</summary>
		/// <param name="parameters">本次绑定的参数值。</param>
		/// <returns>本次生成的查询条件，全部忽略时为空。</returns>
		public ICondition Bind(Parameters parameters = null) => _bind(parameters);
		#endregion

		#region 静态方法
		/// <summary>按默认行为解析条件表达式。</summary>
		/// <param name="text">待解析的条件表达式。</param>
		/// <returns>解析后的条件表达式。</returns>
		public static Expression Parse(ReadOnlySpan<char> text) => Parse(text, ConditionBehaviors.None);

		/// <summary>为所有条件项指定相同的行为。</summary>
		/// <param name="text">待解析的条件表达式。</param>
		/// <param name="behaviors">应用到各条件项的行为。</param>
		/// <returns>解析后的条件表达式。</returns>
		public static Expression Parse(ReadOnlySpan<char> text, ConditionBehaviors behaviors) =>
			TryParse(text, out var result, out var error, behaviors) ? result : throw new SyntaxException(error.Message);

		/// <summary>在解析时为每个条件项选择一次行为。</summary>
		/// <param name="text">待解析的条件表达式。</param>
		/// <param name="behaviors">为每个条件项选择行为的委托。</param>
		/// <returns>解析后的条件表达式。</returns>
		public static Expression Parse(ReadOnlySpan<char> text, Func<Term, ConditionBehaviors> behaviors) =>
			TryParse(text, out var result, out var error, behaviors) ? result : throw new SyntaxException(error.Message);

		/// <summary>尝试解析条件表达式。</summary>
		/// <param name="text">待解析的条件表达式。</param>
		/// <param name="result">解析成功时返回的表达式。</param>
		/// <returns>解析成功则返回真，否则返回假。</returns>
		public static bool TryParse(ReadOnlySpan<char> text, out Expression result) => TryParse(text, out result, out _);

		/// <summary>尝试解析条件表达式并返回首个语法错误。</summary>
		/// <param name="text">待解析的条件表达式。</param>
		/// <param name="result">解析成功时返回的表达式。</param>
		/// <param name="error">解析失败时返回的错误。</param>
		/// <param name="behaviors">应用到各条件项的行为。</param>
		/// <returns>解析成功则返回真，否则返回假。</returns>
		public static bool TryParse(ReadOnlySpan<char> text, out Expression result, out Error error, ConditionBehaviors behaviors = ConditionBehaviors.None) =>
			Parser.TryParse(text, behaviors, null, out result, out error);

		/// <summary>尝试解析条件表达式，解析成功后为各个条件项选择行为。</summary>
		/// <param name="text">待解析的条件表达式。</param>
		/// <param name="result">解析成功时返回的表达式。</param>
		/// <param name="error">解析失败时返回的错误。</param>
		/// <param name="behaviors">为每个条件项选择行为的委托。</param>
		/// <returns>解析成功则返回真，否则返回假。</returns>
		public static bool TryParse(ReadOnlySpan<char> text, out Expression result, out Error error, Func<Term, ConditionBehaviors> behaviors) =>
			Parser.TryParse(text, ConditionBehaviors.None, behaviors, out result, out error);
		#endregion

		#region 显式实现
		static Expression IParsable<Expression>.Parse(string text, IFormatProvider provider) => Parse(text);
		static bool IParsable<Expression>.TryParse(string text, IFormatProvider provider, out Expression result) => TryParse(text, out result);
		static Expression ISpanParsable<Expression>.Parse(ReadOnlySpan<char> text, IFormatProvider provider) => Parse(text);
		static bool ISpanParsable<Expression>.TryParse(ReadOnlySpan<char> text, IFormatProvider provider, out Expression result) => TryParse(text, out result);
		#endregion

		#region 嵌套类型
		/// <summary>表示一个条件项。引用清单不重复收录子条件的引用。</summary>
		public readonly struct Term
		{
			internal Term(ConditionOperator @operator, ConditionBehaviors behaviors, IReadOnlyList<Field> fields, IReadOnlyList<Parameter> parameters, int offset, int length)
			{
				this.Operator = @operator;
				this.Behaviors = behaviors;
				this.Fields = fields;
				this.Parameters = parameters;
				this.Offset = offset;
				this.Length = length;
			}

			/// <summary>获取当前条件项的比较、集合、范围或存在判断操作符。</summary>
			public ConditionOperator Operator { get; }

			/// <summary>获取解析时为当前条件项确定的参数处理行为。</summary>
			public ConditionBehaviors Behaviors { get; }

			/// <summary>获取当前条件项按原文顺序出现的字段引用，保留重复引用，不含子条件项的字段。</summary>
			public IReadOnlyList<Field> Fields { get; }

			/// <summary>获取当前条件项按原文顺序出现的参数引用，保留重复引用，不含子条件项的参数。</summary>
			public IReadOnlyList<Parameter> Parameters { get; }

			/// <summary>获取当前条件项在表达式原文中从零开始的 UTF-16 偏移量。</summary>
			public int Offset { get; }

			/// <summary>获取当前条件项在原文中占用的 UTF-16 代码单元数，包括操作元和子条件。</summary>
			public int Length { get; }

			/// <summary>返回当前条件项的诊断文本。</summary>
			/// <returns>包含原文区间、操作符、参数处理行为以及字段和参数引用的文本。</returns>
			public override string ToString() =>
				$"[{this.Offset}..{this.Offset + this.Length}) {this.Operator} ({this.Behaviors}) " +
				$"Fields=[{string.Join(", ", this.Fields ?? [])}] Parameters=[{string.Join(", ", this.Parameters ?? [])}]";
		}

		/// <summary>表示相对于当前关联作用域的一次字段引用。</summary>
		public readonly struct Field
		{
			internal Field(string name, string path, bool direct, int offset, int length)
			{
				this.Name = name;
				this.Path = path;
				this.IsDirect = direct;
				this.Offset = offset;
				this.Length = length;
			}

			/// <summary>获取相对于当前关联作用域的字段名，可包含多级成员路径。</summary>
			public string Name { get; }

			/// <summary>获取从根实体到当前关联作用域的路径。根作用域的路径为空。</summary>
			public string Path { get; }

			/// <summary>获取一个值，指示字段是否直接作为条件操作元。运算、函数及聚合内部的字段引用返回假。</summary>
			public bool IsDirect { get; }

			/// <summary>获取字段引用在表达式原文中从零开始的 UTF-16 偏移量。</summary>
			public int Offset { get; }

			/// <summary>获取字段引用在原文中占用的 UTF-16 代码单元数，包括路径分隔符及转义标记。</summary>
			public int Length { get; }

			/// <summary>获取从根实体开始的完整字段名。</summary>
			/// <returns>由 <see cref="Path"/> 和 <see cref="Name"/> 以句点连接的字段名。路径为空时返回字段名本身。</returns>
			public string GetFullName() => string.IsNullOrEmpty(this.Path) ? this.Name : this.Path + '.' + this.Name;

			/// <summary>返回当前字段引用的诊断文本。</summary>
			/// <returns>从根实体开始的完整字段名。</returns>
			public override string ToString() => this.GetFullName() ?? string.Empty;
		}

		/// <summary>表示一次参数引用。名称不含前缀，原文位置包含前缀。</summary>
		public readonly struct Parameter
		{
			internal Parameter(string name, ParameterKind kind, int index, int offset, int length)
			{
				this.Name = name;
				this.Kind = kind;
				this.Index = index;
				this.Offset = offset;
				this.Length = length;
			}

			/// <summary>获取参数名称，不含前缀 <c>@</c>。</summary>
			public string Name { get; }

			/// <summary>获取本次引用要求的参数值形态，即标量、范围或集合。</summary>
			public ParameterKind Kind { get; }

			/// <summary>获取参数在当前条件项中从零开始的输入位置。</summary>
			/// <remarks>集合元素按书写顺序计数，常量也占位。范围下界和上界分别为 0 和 1。运算和函数内部的引用为 -1。</remarks>
			public int Index { get; }

			/// <summary>获取一个值，指示参数是否为直接输入。仅直接输入应用当前条件项的忽略规则。</summary>
			public bool IsDirect => this.Index >= 0;

			/// <summary>获取参数前缀 <c>@</c> 在表达式原文中从零开始的 UTF-16 偏移量。</summary>
			public int Offset { get; }

			/// <summary>获取参数引用在原文中占用的 UTF-16 代码单元数，包括前缀 <c>@</c>。</summary>
			public int Length { get; }

			/// <summary>返回当前参数引用的诊断文本。</summary>
			/// <returns>包含参数名称、值形态和输入位置的文本。</returns>
			public override string ToString() => $"@{this.Name} ({this.Kind}, Index={this.Index})";
		}

		/// <summary>指定当前参数引用需要的值形态。</summary>
		public enum ParameterKind
		{
			/// <summary>要求单个标量值，用于比较、运算、函数参数、集合元素或范围边界。</summary>
			Scalar,

			/// <summary>要求一个 <see cref="Zongsoft.Data.Range{T}"/> 值，作为 <c>BETWEEN</c> 的完整范围。</summary>
			Range,

			/// <summary>要求一个标量值集合，作为 <c>IN</c> 或 <c>NOT IN</c> 的完整候选值集合。</summary>
			Collection,
		}

		/// <summary>表示首个解析错误，位置和长度按原文的 UTF-16 代码单元计数。</summary>
		public readonly record struct Error(string Code, int Offset, int Length, string Message);
		#endregion
	}
}
