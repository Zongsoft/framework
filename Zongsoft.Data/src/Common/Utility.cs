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
using System.Reflection;
using System.ComponentModel;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Concurrent;

namespace Zongsoft.Data.Common;

internal static class Utility
{
	#region 静态字段
	private static readonly ConcurrentDictionary<MemberInfo, TypeConverter> _converters = new();
	#endregion

	#region 公共方法
	public static IList CreateList(Type elementType)
	{
		if(elementType == null)
			throw new ArgumentNullException(nameof(elementType));

		return (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(elementType));
	}

	public static IList CreateList(object source)
	{
		if(source == null)
			throw new ArgumentNullException(nameof(source));

		var elementType = Collections.Enumerable.IsAsyncEnumerable(source, out var type) ? type :
			Zongsoft.Common.TypeExtension.GetElementType(source.GetType());
		return elementType == null ? new List<object>() :
			(IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(elementType));
	}

	public static IAsyncEnumerable<object> EnumerateAsync(object source)
	{
		if(source is IAsyncEnumerable<object> enumerable)
			return enumerable;

		return Collections.Enumerable.IsAsyncEnumerable(source, out var elementType) ?
			(IAsyncEnumerable<object>)Activator.CreateInstance(typeof(AsyncEnumerable<>).MakeGenericType(elementType), [source]) :
			Collections.Enumerable.EnumerateAsync<object>(source);
	}

	public static DbType GetDbType(object value)
	{
		if(value == null)
			return DbType.Object;

		var type = value.GetType();

		if(type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Nullable<>))
			type = Nullable.GetUnderlyingType(type);

		if(type.IsEnum)
			type = Enum.GetUnderlyingType(type);

		switch(Type.GetTypeCode(type))
		{
			case TypeCode.Boolean:
				return DbType.Boolean;
			case TypeCode.Byte:
				return DbType.Byte;
			case TypeCode.SByte:
				return DbType.SByte;
			case TypeCode.Char:
				return DbType.StringFixedLength;
			case TypeCode.DateTime:
				return ((DateTime)value).Kind == DateTimeKind.Utc ? DbType.DateTimeOffset : DbType.DateTime;
			case TypeCode.Decimal:
				return DbType.Decimal;
			case TypeCode.Double:
				return DbType.Double;
			case TypeCode.Int16:
				return DbType.Int16;
			case TypeCode.Int32:
				return DbType.Int32;
			case TypeCode.Int64:
				return DbType.Int64;
			case TypeCode.Single:
				return DbType.Single;
			case TypeCode.String:
				return DbType.String;
			case TypeCode.UInt16:
				return DbType.UInt16;
			case TypeCode.UInt32:
				return DbType.UInt32;
			case TypeCode.UInt64:
				return DbType.UInt64;
		}

		if(type == typeof(DateOnly))
			return DbType.Date;
		else if(type == typeof(TimeOnly))
			return DbType.Time;
		else if(type == typeof(DateTimeOffset))
			return DbType.DateTimeOffset;
		else if(type == typeof(Guid))
			return DbType.Guid;
		else if(type == typeof(byte[]) || typeof(System.IO.Stream).IsAssignableFrom(type))
			return DbType.Binary;

		return DbType.Object;
	}

	public static TypeConverter GetConverter(this MemberInfo member)
	{
		if(member == null)
			return null;

		return _converters.GetOrAdd(member, Zongsoft.Common.Convert.GetTypeConverter(member, true));
	}
	#endregion

	#region 内部方法
	internal static object GetMemberValue(ref object target, string name)
	{
		if(target is IModel model)
			return model.TryGetValue(name, out var value) ? value : null;

		if(target is IDictionary<string, object> generic)
			return generic.TryGetValue(name, out var value) ? value : null;

		if(target is IDictionary classic)
			return classic.Contains(name) ? classic[name] : null;

		return Reflection.Reflector.GetValue(ref target, name);
	}

	internal static object GetDefaultValue(DbType dbType, bool nullable = false)
	{
		if(nullable)
			return null;

		return dbType switch
		{
			DbType.Byte => (byte)0,
			DbType.SByte => (sbyte)0,
			DbType.Int16 => (short)0,
			DbType.UInt16 => (ushort)0,
			DbType.Int32 => 0,
			DbType.UInt32 => 0,
			DbType.Int64 => 0,
			DbType.UInt64 => 0,
			DbType.Single => 0,
			DbType.Double => 0,
			DbType.Decimal => 0m,
			DbType.Currency => 0m,
			DbType.Boolean => false,
			DbType.Date => DateTime.Today,
			DbType.Time => DateTime.Now,
			DbType.DateTime => DateTime.Now,
			DbType.DateTime2 => DateTime.Now,
			DbType.DateTimeOffset => DateTime.UtcNow,
			DbType.Guid => Guid.Empty,
			_ => null,
		};
	}

	internal static bool TryGetMemberValue(ref object target, string name, out object value)
	{
		if(target is IModel model)
			return model.TryGetValue(name, out value);

		if(target is IDictionary<string, object> generic)
			return generic.TryGetValue(name, out value);

		if(target is IDictionary classic)
		{
			if(classic.Contains(name))
			{
				value = classic[name];
				return true;
			}

			value = null;
			return false;
		}

		return Reflection.Reflector.TryGetValue(ref target, name, out value);
	}

	internal static bool TrySetMemberValue(ref object target, string name, object value)
	{
		if(target == null)
			return false;

		if(target is IModel model)
			return model.TrySetValue(name, value);

		if(target is IDictionary<string, object> generic)
		{
			generic[name] = value;
			return true;
		}

		if(target is IDictionary classic)
		{
			classic[name] = value;
			return true;
		}

		return Reflection.Reflector.TrySetValue(ref target, name, value);
	}

	internal static bool IsGenerateRequired(ref object data, string name)
	{
		//注意：数据为空必须返回真
		if(data == null)
			return true;

		return data switch
		{
			IModel model => model.HasChanges(name),
			IDataDictionary dictionary => dictionary.HasChanges(name),
			IDictionary<string, object> generic => generic.ContainsKey(name),
			IDictionary classic => classic.Contains(name),
			_ => true,
		};
	}

	internal static Parameter[] SnapshotParameters(IEnumerable<Parameter> parameters)
	{
		if(parameters == null)
			return null;
		if(parameters is Parameter[] array)
			return array;
		if(parameters is ICollection<Parameter> collection)
			return System.Linq.Enumerable.ToArray(collection);

		var inputs = new List<Parameter>();
		ForEachParameter(parameters, inputs, static (list, input) => list.Add(input));
		return inputs.ToArray();
	}

	internal static void ForEachParameter<TState>(IEnumerable<Parameter> parameters, TState state, Action<TState, Parameter> action)
	{
		if(parameters == null)
			return;

		if(parameters is Parameter[] array)
		{
			foreach(var parameter in array)
				action(state, parameter);

			return;
		}

		var iterator = parameters.GetEnumerator();

		try
		{
			while(iterator.MoveNext())
				action(state, iterator.Current);
		}
		catch(Exception exception)
		{
			DataSession.ReleaseInputAfterFailure(iterator, exception);
			throw;
		}

		iterator.Dispose();
	}

	internal static bool IsMultiple(object data, out IEnumerable enumerable) => (enumerable = data as IEnumerable) != null && data is not IDataDictionary and not IDictionary and not IDictionary<string, object>;
	internal static int GetRecordCount(object data, out ICollection result)
	{
		if(data == null)
		{
			result = null;
			return 0;
		}

		if(data is IDataDictionary)
		{
			result = null;
			return 1;
		}

		if(data is ICollection collection)
		{
			result = null;
			return collection.Count;
		}

		if(data is IEnumerable enumerable)
		{
			var list = Utility.CreateList(data);

			var enumerator = enumerable.GetEnumerator();
			ReadBatch(ref enumerator, list);

			result = list;
			return list.Count;
		}

		result = null;
		return 1;
	}

	// 读满一批时保留枚举器供下一批使用。输入结束或失败时在此归还，提前退出由调用方归还。
	internal static bool ReadBatch(ref IEnumerator input, IList batch, int size = 0)
	{
		try
		{
			while(input.MoveNext())
			{
				batch.Add(input.Current);
				if(batch.Count == size)
					return true;
			}
		}
		catch(Exception exception)
		{
			var failed = input;
			input = null;
			DataSession.ReleaseInputAfterFailure(failed, exception);
			throw;
		}

		var completed = input;
		input = null;
		(completed as IDisposable)?.Dispose();
		return false;
	}

	internal static bool IsLinked(SchemaMember owner, Metadata.IDataEntitySimplexProperty property)
	{
		if(owner == null || owner.Token.Property.IsSimplex)
			return false;

		var links = ((Metadata.IDataEntityComplexProperty)owner.Token.Property).Links;

		for(int i = 0; i < links.Length; i++)
		{
			if(object.Equals(links[i].ForeignKey, property))
				return true;
		}

		return false;
	}
	#endregion

	#region 嵌套子类
	private sealed class AsyncEnumerable<T>(IAsyncEnumerable<T> source) : IAsyncEnumerable<object>
	{
		public IAsyncEnumerator<object> GetAsyncEnumerator(CancellationToken cancellation = default) =>
			Collections.Enumerable.Cast(source).GetAsyncEnumerator(cancellation);
	}
	#endregion
}
