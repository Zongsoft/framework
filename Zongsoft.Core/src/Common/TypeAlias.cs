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
using System.Text;
using System.Reflection;
using System.Collections;
using System.Collections.Generic;

namespace Zongsoft.Common;

public static partial class TypeAlias
{
	#region 静态字段
	private static readonly AliasCollection _aliases = new();
	private static readonly HashSet<string> _assemblies = ["mscorlib", "netstandard", "System", "System.Core", "System.Private.CoreLib"];
	#endregion

	#region 静态属性
	public static AliasCollection Aliases => _aliases;
	#endregion

	#region 别名方法
	/// <summary>获取指定类型的别名。</summary>
	/// <param name="type">指定的类型。</param>
	/// <param name="assemblyless">返回的别名是否不包含程序集名称（注：通常只在仅需简要类型别名的地方开启该参数）。</param>
	/// <returns>返回的类型别名。</returns>
	/// <remarks>别名相对类型限定名的可读性更好。
	/// 	<para>注意：可指定 <paramref name="assemblyless"/> 参数值为 <c>True</c> 而忽略类型的程序集名，但是无程序集名称的别名可能无法再解析回对应的类型。</para>
	/// </remarks>
	public static string GetAlias(this Type type, bool assemblyless = false)
	{
		if(type == null)
			return null;

		var elementType = type;
		while(elementType.IsArray)
			elementType = elementType.GetElementType();

		elementType = elementType.IsNullable(out var underlyingType) ? underlyingType : elementType;
		var alias = GetName(elementType, elementType.GenericTypeArguments, assemblyless, out var mapped);

		if(underlyingType != null)
			alias += '?';

		// 按 C# 的书写顺序，从最外层数组开始标记各层维数。
		if(type.IsArray)
		{
			if(type.IsSZArray && !type.GetElementType().IsArray)
				alias += "[]";
			else
			{
				var text = new StringBuilder(alias);

				for(var array = type; array.IsArray; array = array.GetElementType())
				{
					var rank = array.GetArrayRank();
					if(rank == 1)
						text.Append(array.IsSZArray ? "[]" : "[*]");
					else
						text.Append('[').Append(',', rank - 1).Append(']');
				}

				alias = text.ToString();
			}
		}

		if(mapped || assemblyless)
			return alias;

		var assembly = elementType.Assembly.GetName().Name;
		return _assemblies.Contains(assembly) ? alias : $"{alias}@{assembly}";
	}

	private static string GetName(Type type, ReadOnlySpan<Type> arguments, bool assemblyless, out bool mapped)
	{
		var code = Type.GetTypeCode(type);
		if(!type.IsEnum && code != TypeCode.Object)
		{
			mapped = true;
			return code.ToString();
		}

		var prototype = type.IsGenericType ? type.GetGenericTypeDefinition() : type;
		mapped = _aliases.TryGet(prototype, out var alias);

		if(!mapped)
		{
			var system = type.Namespace == nameof(System);
			var name = type.Name;
			var index = name.IndexOf('`');

			if(index > 0)
				name = name[..index];

			if(type.IsNested)
			{
				// DeclaringType 是定义。封闭类型的实参按外层到内层的顺序排列。
				var declaring = type.DeclaringType;
				var count = arguments.IsEmpty ? 0 : declaring.GetGenericArguments().Length;
				alias = $"{GetName(declaring, arguments[..count], assemblyless, out mapped)}+{name}";
				arguments = arguments[count..];
			}
			else
				alias = system || string.IsNullOrEmpty(type.Namespace) ? name : $"{type.Namespace}.{name}";

			// 系统类型的短名和嵌套短名均不能与已登记的别名冲突。
			if(system && !mapped && _aliases.TryGet(alias, out _))
				alias = $"System.{alias}";
		}

		if(arguments.IsEmpty)
			return alias;

		var text = new StringBuilder(alias).Append('<');
		for(int i = 0; i < arguments.Length; i++)
		{
			if(i > 0)
				text.Append(", ");

			text.Append(GetAlias(arguments[i], assemblyless));
		}

		return text.Append('>').ToString();
	}
	#endregion

	#region 解析方法
	public static bool TryParse(string typeName, out Type result) => TryParse(typeName, true, out result);
	public static bool TryParse(string typeName, bool ignoreCase, out Type result)
	{
		result = Parse(typeName, false, ignoreCase);
		return result != null;
	}

	public static Type Parse(string typeName, bool throwException = true, bool ignoreCase = true) => Parse(typeName, null, null, throwException, ignoreCase);
	public static Type Parse(string typeName, Func<AssemblyName, Assembly> assemblyResolver, Func<Assembly, string, bool, Type> typeResolver, bool throwException = true, bool ignoreCase = true)
	{
		if(string.IsNullOrEmpty(typeName))
			return throwException ? throw new ArgumentNullException(nameof(typeName)) : null;

		if(_aliases.TryGet(typeName, out var type) && !type.ContainsGenericParameters)
			return type;

		if(typeName.IndexOfAny(['`', '=']) > 0)
			return Type.GetType(typeName, assemblyResolver, typeResolver, throwException, ignoreCase);

		var token = ParseCore(typeName, throwException);
		var result = token.ToType(assemblyResolver, typeResolver, throwException, ignoreCase);

		if(result == null && throwException)
			throw new TypeLoadException(string.Format(Properties.Resources.TypeAlias_Unresolvable_Message, typeName));

		return result;
	}
	#endregion

	#region 嵌套子类
	public sealed class AliasCollection : ICollection<KeyValuePair<string, TypeInfo>>
	{
		#region 成员字段
		private readonly Dictionary<string, TypeInfo> _types = new(StringComparer.OrdinalIgnoreCase)
		{
			{ nameof(Object), typeof(object).GetTypeInfo() },
			{ nameof(DBNull), typeof(DBNull).GetTypeInfo() },
			{ nameof(String), typeof(string).GetTypeInfo() },
			{ nameof(Boolean), typeof(bool).GetTypeInfo() },
			{ nameof(Guid), typeof(Guid).GetTypeInfo() },
			{ nameof(Char), typeof(char).GetTypeInfo() },
			{ nameof(Byte), typeof(byte).GetTypeInfo() },
			{ nameof(SByte), typeof(sbyte).GetTypeInfo() },
			{ nameof(Int16), typeof(short).GetTypeInfo() },
			{ nameof(UInt16), typeof(ushort).GetTypeInfo() },
			{ nameof(Int32), typeof(int).GetTypeInfo() },
			{ nameof(UInt32), typeof(uint).GetTypeInfo() },
			{ nameof(Int64), typeof(long).GetTypeInfo() },
			{ nameof(UInt64), typeof(ulong).GetTypeInfo() },
			{ nameof(Single), typeof(float).GetTypeInfo() },
			{ nameof(Double), typeof(double).GetTypeInfo() },
			{ nameof(Decimal), typeof(decimal).GetTypeInfo() },
			{ nameof(TimeSpan), typeof(TimeSpan).GetTypeInfo() },
			{ nameof(DateOnly), typeof(DateOnly).GetTypeInfo() },
			{ nameof(TimeOnly), typeof(TimeOnly).GetTypeInfo() },
			{ nameof(DateTime), typeof(DateTime).GetTypeInfo() },
			{ nameof(DateTimeOffset), typeof(DateTimeOffset).GetTypeInfo() },

			{ "void", typeof(void).GetTypeInfo() },
			{ "bool", typeof(bool).GetTypeInfo() },
			{ "uuid", typeof(Guid).GetTypeInfo() },
			{ "float", typeof(float).GetTypeInfo() },
			{ "short", typeof(short).GetTypeInfo() },
			{ "ushort", typeof(ushort).GetTypeInfo() },
			{ "int", typeof(int).GetTypeInfo() },
			{ "integer", typeof(int).GetTypeInfo() },
			{ "uint", typeof(uint).GetTypeInfo() },
			{ "long", typeof(long).GetTypeInfo() },
			{ "ulong", typeof(ulong).GetTypeInfo() },
			{ "money", typeof(decimal).GetTypeInfo() },
			{ "currency", typeof(decimal).GetTypeInfo() },
			{ "date", typeof(DateOnly).GetTypeInfo() },
			{ "time", typeof(TimeOnly).GetTypeInfo() },
			{ "timestamp", typeof(DateTimeOffset).GetTypeInfo() },
			{ "binary", typeof(byte[]).GetTypeInfo() },
			{ "range", typeof(Zongsoft.Data.Range<>).GetTypeInfo() },
			{ "mixture", typeof(Zongsoft.Data.Mixture<>).GetTypeInfo() },

			{ nameof(IList), typeof(IList<>).GetTypeInfo() },
			{ nameof(IEnumerable), typeof(IEnumerable<>).GetTypeInfo() },
			{ nameof(ICollection), typeof(ICollection<>).GetTypeInfo() },
			{ nameof(IDictionary), typeof(IDictionary<,>).GetTypeInfo() },

			{ "List", typeof(List<>).GetTypeInfo() },
			{ "ISet", typeof(ISet<>).GetTypeInfo() },
			{ "Hashset", typeof(HashSet<>).GetTypeInfo() },
			{ "Dictionary", typeof(Dictionary<,>).GetTypeInfo() },

			{ "IReadOnlySet", typeof(IReadOnlySet<>).GetTypeInfo() },
			{ "IReadOnlyList", typeof(IReadOnlyList<>).GetTypeInfo() },
			{ "IReadOnlyCollection", typeof(IReadOnlyCollection<>).GetTypeInfo() },
			{ "IReadOnlyDictionary", typeof(IReadOnlyDictionary<,>).GetTypeInfo() },
		};

		private readonly Dictionary<Type, string> _aliases = new()
		{
			{ typeof(void), "void" },
			{ typeof(object), nameof(Object) },
			{ typeof(Guid), nameof(Guid) },
			{ typeof(TimeSpan), nameof(TimeSpan) },
			{ typeof(DateOnly), "Date" },
			{ typeof(TimeOnly), "Time" },
			{ typeof(DateTimeOffset), "Timestamp" },
			{ typeof(Zongsoft.Data.Range<>), "Range" },
			{ typeof(Zongsoft.Data.Mixture<>), "Mixture" },

			{ typeof(IList<>), nameof(IList) },
			{ typeof(IEnumerable<>), nameof(IEnumerable) },
			{ typeof(ICollection<>), nameof(ICollection) },
			{ typeof(IDictionary<,>), nameof(IDictionary) },

			{ typeof(List<>), "List" },
			{ typeof(ISet<>), "ISet" },
			{ typeof(HashSet<>), "Hashset" },
			{ typeof(Dictionary<,>), "Dictionary" },

			{ typeof(IReadOnlySet<>), "IReadOnlySet" },
			{ typeof(IReadOnlyList<>), "IReadOnlyList" },
			{ typeof(IReadOnlyCollection<>), "IReadOnlyCollection" },
			{ typeof(IReadOnlyDictionary<,>), "IReadOnlyDictionary" },
		};
		#endregion

		#region 公共属性
		public int Count => _types.Count;
		public TypeInfo this[string name] => name != null && _types.TryGetValue(name, out var type) ? type : null;
		public string this[Type type] => type != null && _aliases.TryGetValue(type, out var alias) ? alias : null;
		#endregion

		#region 公共方法
		public bool Map(string name, Type type)
		{
			if(string.IsNullOrEmpty(name) || type == null || type.IsPrimitive)
				return false;

			return _types.TryAdd(name, type.GetTypeInfo()) && _aliases.TryAdd(type, name);
		}

		internal bool TryGet(string name, out TypeInfo type) => _types.TryGetValue(name, out type);
		internal bool TryGet(Type type, out string alias) => _aliases.TryGetValue(type, out alias);
		#endregion

		#region 显式实现
		bool ICollection<KeyValuePair<string, TypeInfo>>.IsReadOnly => false;
		void ICollection<KeyValuePair<string, TypeInfo>>.Add(KeyValuePair<string, TypeInfo> item) => this.Map(item.Key, item.Value);
		void ICollection<KeyValuePair<string, TypeInfo>>.Clear() => throw new NotSupportedException();
		bool ICollection<KeyValuePair<string, TypeInfo>>.Remove(KeyValuePair<string, TypeInfo> item) => throw new NotSupportedException();
		bool ICollection<KeyValuePair<string, TypeInfo>>.Contains(KeyValuePair<string, TypeInfo> item) => _types.ContainsKey(item.Key);
		void ICollection<KeyValuePair<string, TypeInfo>>.CopyTo(KeyValuePair<string, TypeInfo>[] array, int arrayIndex) => ((ICollection<KeyValuePair<string, TypeInfo>>)_types).CopyTo(array, arrayIndex);
		#endregion

		#region 枚举遍历
		IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();
		public IEnumerator<KeyValuePair<string, TypeInfo>> GetEnumerator() => _types.GetEnumerator();
		#endregion
	}
	#endregion
}
