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
using System.Reflection;
using System.Collections.Generic;

namespace Zongsoft.Common;

partial class TypeAlias
{
	#region 解析方法
	private static TypeAliasToken ParseCore(ReadOnlySpan<char> text, bool throwException)
	{
		var context = new AliasContext(text);

		while(context.Move())
		{
			switch(context.State)
			{
				case AliasState.None:
				case AliasState.Nested:
					DoNone(ref context);
					break;
				case AliasState.Type:
					DoType(ref context);
					break;
				case AliasState.TypeFinal:
					DoTypeFinal(ref context);
					break;
				case AliasState.GenericStart:
					DoGenericStart(ref context);
					break;
				case AliasState.GenericFinal:
					DoGenericFinal(ref context);
					break;
				case AliasState.Nullable:
				case AliasState.ArrayFinal:
					DoNullable(ref context);
					break;
				case AliasState.Arrayable:
					DoArrayable(ref context);
					break;
				case AliasState.Assembly:
					DoAssembly(ref context);
					break;
				case AliasState.Ending:
					DoEnding(ref context);
					break;
			}

			if(context.State == AliasState.Error)
				break;
		}

		if(context.TryComplete(out var result))
			return result;

		if(throwException)
			throw new InvalidOperationException(context.Position == 1 ?
				Properties.Resources.TypeAlias_InvalidFirstCharacter_Message :
				string.Format(Properties.Resources.TypeAlias_InvalidSyntax_Message, context.Position));

		return default;
	}
	#endregion

	#region 状态处理
	private static void DoNone(ref AliasContext context)
	{
		if(context.IsWhitespace)
			return;

		if(context.IsNameStart)
			context.Accept(AliasState.Type);
		else
			context.Fail();
	}

	private static void DoType(ref AliasContext context)
	{
		if(context.IsNameCharacter)
			context.Accept();
		else if(context.Character == '.' && !context.IsNested)
		{
			context.Accept();

			if(context.Move() && context.IsNameStart)
				context.Accept();
			else
				context.Fail();
		}
		else
		{
			context.EndName();
			DoTypeFinal(ref context);
		}
	}

	private static void DoTypeFinal(ref AliasContext context)
	{
		if(context.Character == '<')
			context.State = AliasState.GenericStart;
		else
			DoGenericFinal(ref context);
	}

	private static void DoGenericStart(ref AliasContext context)
	{
		if(context.IsWhitespace)
			return;

		if(!context.IsNameStart)
		{
			context.Fail();
			return;
		}

		context.BeginArgument();
		context.Accept(AliasState.Type);
	}

	private static void DoGenericFinal(ref AliasContext context)
	{
		switch(context.Character)
		{
			case '+':
				context.State = AliasState.Nested;
				break;
			case '?':
				context.SetNullable();
				break;
			default:
				DoNullable(ref context);
				break;
		}
	}

	private static void DoNullable(ref AliasContext context)
	{
		if(context.Character == '[')
		{
			context.Rank = 0;
			context.State = AliasState.Arrayable;
		}
		else
			DoEnding(ref context);
	}

	private static void DoArrayable(ref AliasContext context)
	{
		// 0 表示向量 []，1 表示非向量一维数组 [*]，其余维数由逗号指定。
		if(context.Character == ']')
			context.EndArray();
		else if(context.Character == '*' && context.Rank == 0)
			context.Rank = 1;
		else if(context.Character == ',' && context.Rank != 1 && context.Rank < 32)
			context.Rank = context.Rank == 0 ? 2 : context.Rank + 1;
		else if(!context.IsWhitespace)
			context.Fail();
	}

	private static void DoAssembly(ref AliasContext context)
	{
		if(context.IsNameCharacter || context.Character == '-')
			context.Accept();
		else if(context.IsEmpty)
		{
			if(!context.IsWhitespace)
				context.Fail();
		}
		else if(context.Character == '.')
		{
			context.Accept();

			if(context.Move() && (context.IsNameCharacter || context.Character == '-'))
				context.Accept();
			else
				context.Fail();
		}
		else
		{
			context.EndAssembly();
			DoEnding(ref context);
		}
	}

	private static void DoEnding(ref AliasContext context)
	{
		if(context.IsWhitespace)
			return;

		switch(context.Character)
		{
			case ',' or '>' when context.HasParent:
				context.EndArgument();
				break;
			case ',' or '@' when context.State != AliasState.Ending:
				context.State = AliasState.Assembly;
				break;
			default:
				context.Fail();
				break;
		}
	}
	#endregion

	#region 嵌套结构
	private struct TypeAliasToken
	{
		#region 成员字段
		private List<TypeAliasToken> _arguments;
		private List<(string Name, int Offset)> _nested;
		private List<int> _ranks;
		#endregion

		#region 公共字段
		public string Name;
		public string Assembly;
		public bool Nullable;
		#endregion

		#region 公共方法
		public void AddName(string name)
		{
			if(this.Name == null)
				this.Name = name;
			else
				(_nested ??= []).Add((name, _arguments?.Count ?? 0));
		}

		public void AddArgument(TypeAliasToken argument) => (_arguments ??= []).Add(argument);
		public void AddArray(int rank) => (_ranks ??= []).Add(rank);

		public readonly Type ToType(Func<AssemblyName, Assembly> assemblyResolver, Func<Assembly, string, bool, Type> typeResolver, bool throwException, bool ignoreCase)
		{
			if(this.Name == null)
				return null;

			var count = _arguments?.Count ?? 0;
			var type = this.GetDefinition(count, assemblyResolver, typeResolver, throwException, ignoreCase);
			if(type == null)
				return null;

			Type[] arguments = null;
			if(count > 0)
			{
				arguments = new Type[count];

				for(int i = 0; i < count; i++)
				{
					arguments[i] = _arguments[i].ToType(assemblyResolver, typeResolver, throwException, ignoreCase);
					if(arguments[i] == null)
						return null;
				}
			}

			try
			{
				if(arguments != null)
					type = type.MakeGenericType(arguments);

				if(this.Nullable)
					type = typeof(Nullable<>).MakeGenericType(type);

				// C# 先写外层数组，构造类型时从最内层开始。
				if(_ranks != null)
				{
					for(int i = _ranks.Count - 1; i >= 0; i--)
						type = _ranks[i] == 0 ? type.MakeArrayType() : type.MakeArrayType(_ranks[i]);
				}

				return type.ContainsGenericParameters ? null : type;
			}
			catch(Exception ex) when(!throwException && ex is ArgumentException or TypeLoadException or NotSupportedException)
			{
				return null;
			}
		}
		#endregion

		#region 私有方法
		private readonly Type GetDefinition(int count, Func<AssemblyName, Assembly> assemblyResolver, Func<Assembly, string, bool, Type> typeResolver, bool throwException, bool ignoreCase)
		{
			var type = this.GetMappedType(out var start);
			var arity = _nested != null && start < _nested.Count ? _nested[start].Offset : count;

			if(type == null)
			{
				var name = this.Name.Contains('.') ? this.Name : $"System.{this.Name}";

				if(arity > 0)
					name += $"`{arity}";

				if(this.Assembly != null)
					name += $", {this.Assembly}";

				type = assemblyResolver == null && typeResolver == null ?
					Type.GetType(name, throwException, ignoreCase) :
					Type.GetType(name, assemblyResolver, typeResolver, throwException, ignoreCase);
			}

			if(type == null || (type.IsGenericTypeDefinition ? type.GetGenericArguments().Length : 0) != arity)
				return null;

			if(_nested == null)
				return type;

			//每一层的类型名只带本层声明的泛型参数个数，最终构造时则需要所有外层实参
			for(int i = start; i < _nested.Count; i++)
			{
				var (name, offset) = _nested[i];
				arity = (i + 1 < _nested.Count ? _nested[i + 1].Offset : count) - offset;
				type = GetNestedType(type, arity == 0 ? name : $"{name}`{arity}", throwException, ignoreCase);

				if(type == null)
					return null;
			}

			return type;
		}

		private readonly Type GetMappedType(out int start)
		{
			start = 0;
			var name = this.Name;
			_aliases.TryGet(name, out var type);

			if(_nested == null)
				return type;

			// 已登记的别名本身可以包含加号。优先匹配第一组泛型实参之前的最长别名。
			for(int i = 0; i < _nested.Count && _nested[i].Offset == 0; i++)
			{
				name += $"+{_nested[i].Name}";

				if(_aliases.TryGet(name, out var mapped))
				{
					type = mapped;
					start = i + 1;
				}
			}

			return type;
		}

		private static Type GetNestedType(Type type, string name, bool throwException, bool ignoreCase)
		{
			const BindingFlags FLAGS = BindingFlags.Public | BindingFlags.NonPublic;
			var nested = type.GetNestedType(name, FLAGS);

			if(nested != null || !ignoreCase)
				return nested;

			try
			{
				return type.GetNestedType(name, FLAGS | BindingFlags.IgnoreCase);
			}
			catch(AmbiguousMatchException) when(!throwException)
			{
				return null;
			}
		}
		#endregion
	}

	private enum AliasState
	{
		None,
		Type,
		TypeFinal,
		Nested,
		GenericStart,
		GenericFinal,
		Nullable,
		Arrayable,
		ArrayFinal,
		Assembly,
		Ending,
		Error,
	}

	private ref struct AliasContext
	{
		#region 成员字段
		private readonly ReadOnlySpan<char> _text;
		private int _start;
		private int _length;
		private TypeAliasToken _current;
		private Stack<TypeAliasToken> _stack;
		#endregion

		#region 构造函数
		public AliasContext(ReadOnlySpan<char> text) => _text = text;
		#endregion

		#region 公共属性
		public AliasState State { get; set; }
		public int Rank { get; set; }
		public int Position { get; private set; }
		public char Character { get; private set; }
		public readonly bool IsEmpty => _length == 0;
		public readonly bool IsNested => _current.Name != null;
		public readonly bool HasParent => _stack?.Count > 0;
		public readonly bool IsWhitespace => char.IsWhiteSpace(this.Character);
		public readonly bool IsNameStart => char.IsLetter(this.Character) || this.Character == '_';
		public readonly bool IsNameCharacter => char.IsLetterOrDigit(this.Character) || this.Character == '_';
		#endregion

		#region 公共方法
		public bool Move()
		{
			if(++this.Position > _text.Length)
				return false;

			this.Character = _text[this.Position - 1];
			return true;
		}

		public void Fail() => this.State = AliasState.Error;
		public void Accept()
		{
			if(_length == 0)
				_start = this.Position - 1;

			_length++;
		}

		public void Accept(AliasState state)
		{
			this.Accept();
			this.State = state;
		}

		public void EndName()
		{
			_current.AddName(this.Take());
			this.State = AliasState.TypeFinal;
		}

		public void EndAssembly()
		{
			_current.Assembly = this.Take();
			this.State = AliasState.Ending;
		}

		public void BeginArgument()
		{
			(_stack ??= new()).Push(_current);
			_current = default;
		}

		public void EndArgument()
		{
			var parent = _stack.Pop();
			parent.AddArgument(_current);
			_current = parent;
			this.State = this.Character == ',' ? AliasState.GenericStart : AliasState.GenericFinal;
		}

		public void SetNullable()
		{
			_current.Nullable = true;
			this.State = AliasState.Nullable;
		}

		public void EndArray()
		{
			_current.AddArray(this.Rank);
			this.State = AliasState.ArrayFinal;
		}

		public bool TryComplete(out TypeAliasToken result)
		{
			result = default;

			if(this.HasParent)
				return false;

			if(this.State == AliasState.Type)
				this.EndName();
			else if(this.State == AliasState.Assembly && !this.IsEmpty)
				this.EndAssembly();

			if(this.State is not (AliasState.TypeFinal or AliasState.GenericFinal or AliasState.Nullable or AliasState.ArrayFinal or AliasState.Ending))
				return false;

			result = _current;
			return true;
		}
		#endregion

		#region 私有方法
		private string Take()
		{
			var value = _text.Slice(_start, _length);
			_length = 0;
			return value.ToString();
		}
		#endregion
	}
	#endregion
}
