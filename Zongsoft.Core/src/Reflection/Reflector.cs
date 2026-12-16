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
using System.Runtime.CompilerServices;

namespace Zongsoft.Reflection;

public static class Reflector
{
	#region 获取方法
	public static object GetValue(this FieldInfo field, ref object target)
	{
		if(field == null)
			throw new ArgumentNullException(nameof(field));

		return field.GetGetter().Invoke(ref target);
	}

	public static object GetValue(this PropertyInfo property, ref object target, params object[] parameters)
	{
		if(property == null)
			throw new ArgumentNullException(nameof(property));

		if(!property.CanRead)
			throw new InvalidOperationException(string.Format(Properties.Resources.Error_PropertyCannotRead_Message, property.DeclaringType, property.Name));

		return property.GetGetter().Invoke(ref target, parameters);
	}

	public static object GetValue(this MemberInfo member, ref object target, params object[] parameters)
	{
		if(member == null)
			throw new ArgumentNullException(nameof(member));

		switch(member.MemberType)
		{
			case MemberTypes.Field:
				return ((FieldInfo)member).GetGetter().Invoke(ref target);
			case MemberTypes.Property:
				var property = (PropertyInfo)member;

				if(!property.CanRead)
					throw new InvalidOperationException(string.Format(Properties.Resources.Error_PropertyCannotRead_Message, property.DeclaringType, property.Name));

				return property.GetGetter().Invoke(ref target, parameters);
		}

		throw new NotSupportedException(string.Format(Properties.Resources.Reflection_UnsupportedMemberKind_Message, member.MemberType.ToString()));
	}

	public static object GetValue(ref object target, string name, params object[] parameters)
	{
		if(target == null)
			throw new ArgumentNullException(nameof(target));

		var type = (target as Type) ?? target.GetType();
		var members = string.IsNullOrEmpty(name) ?
			type.GetDefaultMembers() :
			type.GetMember(name, MemberTypes.Property | MemberTypes.Field, BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.IgnoreCase);

		if(members == null || members.Length == 0)
			throw new ArgumentException(string.Format(Properties.Resources.Reflection_MemberNotFound_Message, name, type.FullName));

		return GetValue(members[0], ref target, parameters);
	}

	public static object GetValue<T>(this FieldInfo field, ref T target)
	{
		if(field == null)
			throw new ArgumentNullException(nameof(field));

		return field.GetGetter<T>().Invoke(ref target);
	}

	public static object GetValue<T>(this PropertyInfo property, ref T target, params object[] parameters)
	{
		if(property == null)
			throw new ArgumentNullException(nameof(property));

		if(!property.CanRead)
			throw new InvalidOperationException(string.Format(Properties.Resources.Error_PropertyCannotRead_Message, property.DeclaringType, property.Name));

		return property.GetGetter<T>().Invoke(ref target, parameters);
	}

	public static object GetValue<T>(this MemberInfo member, ref T target, params object[] parameters)
	{
		if(member == null)
			throw new ArgumentNullException(nameof(member));

		switch(member.MemberType)
		{
			case MemberTypes.Field:
				return ((FieldInfo)member).GetGetter<T>().Invoke(ref target);
			case MemberTypes.Property:
				var property = (PropertyInfo)member;

				if(!property.CanRead)
					throw new InvalidOperationException(string.Format(Properties.Resources.Error_PropertyCannotRead_Message, property.DeclaringType, property.Name));

				return property.GetGetter<T>().Invoke(ref target, parameters);
		}

		throw new NotSupportedException(string.Format(Properties.Resources.Reflection_UnsupportedMemberKind_Message, member.MemberType.ToString()));
	}

	public static object GetValue<T>(ref T target, string name, params object[] parameters)
	{
		if(target == null)
			throw new ArgumentNullException(nameof(target));

		var type = target.GetType();
		var members = string.IsNullOrEmpty(name) ?
			type.GetDefaultMembers() :
			type.GetMember(name, MemberTypes.Property | MemberTypes.Field, BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.IgnoreCase);

		if(members == null || members.Length == 0)
			throw new ArgumentException(string.Format(Properties.Resources.Reflection_MemberNotFound_Message, name, type.FullName));

		return GetValue(members[0], ref target, parameters);
	}

	public static bool TryGetValue(this FieldInfo field, ref object target, out object value)
	{
		if(field != null)
		{
			value = field.GetGetter().Invoke(ref target);
			return true;
		}

		value = null;
		return false;
	}

	public static bool TryGetValue(this PropertyInfo property, ref object target, out object value)
	{
		return TryGetValue(property, ref target, Array.Empty<object>(), out value);
	}

	public static bool TryGetValue(this PropertyInfo property, ref object target, object[] parameters, out object value)
	{
		return PropertyInfoExtension.TryGetValue(property, ref target, parameters, out value);
	}

	public static bool TryGetValue(this MemberInfo member, ref object target, out object value)
	{
		return TryGetValue(member, ref target, Array.Empty<object>(), out value);
	}

	public static bool TryGetValue(this MemberInfo member, ref object target, object[] parameters, out object value)
	{
		value = null;

		if(member == null)
			return false;

		switch(member.MemberType)
		{
			case MemberTypes.Field:
				value = ((FieldInfo)member).GetGetter().Invoke(ref target);
				return true;
			case MemberTypes.Property:
				var property = (PropertyInfo)member;
				return PropertyInfoExtension.TryGetValue(property, ref target, parameters, out value);
		}

		return false;
	}

	public static bool TryGetValue(ref object target, string name, out object value)
	{
		return TryGetValue(ref target, name, Array.Empty<object>(), out value);
	}

	public static bool TryGetValue(ref object target, string name, object[] parameters, out object value)
	{
		value = null;

		if(target == null)
			return false;

		var type = (target as Type) ?? target.GetType();
		var members = string.IsNullOrEmpty(name) ?
			type.GetDefaultMembers() :
			type.GetMember(name, MemberTypes.Property | MemberTypes.Field, BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.IgnoreCase);

		if(members == null || members.Length == 0)
			return false;

		return TryGetValue(members[0], ref target, parameters, out value);
	}

	public static bool TryGetValue<T>(this FieldInfo field, ref T target, out object value)
	{
		if(field != null)
		{
			value = field.GetGetter<T>().Invoke(ref target);
			return true;
		}

		value = null;
		return false;
	}

	public static bool TryGetValue<T>(this PropertyInfo property, ref T target, out object value)
	{
		return TryGetValue(property, ref target, Array.Empty<object>(), out value);
	}

	public static bool TryGetValue<T>(this PropertyInfo property, ref T target, object[] parameters, out object value)
	{
		return PropertyInfoExtension.TryGetValue<T>(property, ref target, parameters, out value);
	}

	public static bool TryGetValue<T>(this MemberInfo member, ref T target, out object value)
	{
		return TryGetValue<T>(member, ref target, Array.Empty<object>(), out value);
	}

	public static bool TryGetValue<T>(this MemberInfo member, ref T target, object[] parameters, out object value)
	{
		value = null;

		if(member == null)
			return false;

		switch(member.MemberType)
		{
			case MemberTypes.Field:
				value = ((FieldInfo)member).GetGetter<T>().Invoke(ref target);
				return true;
			case MemberTypes.Property:
				var property = (PropertyInfo)member;
				return PropertyInfoExtension.TryGetValue(property, ref target, parameters, out value);
		}

		return false;
	}

	public static bool TryGetValue<T>(ref T target, string name, out object value)
	{
		return TryGetValue<T>(ref target, name, Array.Empty<object>(), out value);
	}

	public static bool TryGetValue<T>(ref T target, string name, object[] parameters, out object value)
	{
		if(target == null)
			throw new ArgumentNullException(nameof(target));

		value = null;

		var type = target.GetType();
		var members = string.IsNullOrEmpty(name) ?
			type.GetDefaultMembers() :
			type.GetMember(name, MemberTypes.Property | MemberTypes.Field, BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.IgnoreCase);

		if(members == null || members.Length == 0)
			return false;

		return TryGetValue<T>(members[0], ref target, parameters, out value);
	}
	#endregion

	#region 设置方法
	public static bool SetValue(this FieldInfo field, ref object target, object value) => SetValue(field, ref target, _ => value);
	public static bool SetValue(this FieldInfo field, ref object target, Func<Type, object> valueFactory)
	{
		if(field == null)
			throw new ArgumentNullException(nameof(field));

		if(field.IsInitOnly)
			return false;

		field.GetSetter().Invoke(ref target, valueFactory?.Invoke(field.FieldType));
		return true;
	}

	public static bool SetValue(this PropertyInfo property, ref object target, object value, params object[] parameters) => SetValue(property, ref target, _ => value, parameters);
	public static bool SetValue(this PropertyInfo property, ref object target, Func<Type, object> valueFactory, params object[] parameters)
	{
		if(property == null)
			throw new ArgumentNullException(nameof(property));

		if(property.CanWrite)
			property.GetSetter().Invoke(ref target, valueFactory?.Invoke(property.PropertyType), parameters);

		return property.CanWrite;
	}

	public static bool SetValue(this MemberInfo member, ref object target, object value, params object[] parameters) => SetValue(member, ref target, _ => value, parameters);
	public static bool SetValue(this MemberInfo member, ref object target, Func<Type, object> valueFactory, params object[] parameters)
	{
		if(member == null)
			throw new ArgumentNullException(nameof(member));

		switch(member.MemberType)
		{
			case MemberTypes.Field:
				var field = (FieldInfo)member;

				if(field.IsInitOnly)
					return false;

				field.GetSetter().Invoke(ref target, valueFactory?.Invoke(field.FieldType));
				return true;
			case MemberTypes.Property:
				var property = (PropertyInfo)member;

				if(property.CanWrite)
					property.GetSetter().Invoke(ref target, valueFactory?.Invoke(property.PropertyType), parameters);

				return property.CanWrite;
			default:
				throw new NotSupportedException(string.Format(Properties.Resources.Reflection_UnsupportedMemberKind_Message, member.MemberType));
		}
	}

	public static bool SetValue(ref object target, string name, object value, params object[] parameters) => SetValue(ref target, name, _ => value, parameters);
	public static bool SetValue(ref object target, string name, Func<Type, object> valueFactory, params object[] parameters)
	{
		if(target == null)
			throw new ArgumentNullException(nameof(target));

		var type = (target as Type) ?? target.GetType();
		var members = string.IsNullOrEmpty(name) ?
			type.GetDefaultMembers() :
			type.GetMember(name, MemberTypes.Property | MemberTypes.Field, BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.IgnoreCase);

		if(members == null || members.Length == 0)
			throw new ArgumentException(string.Format(Properties.Resources.Reflection_MemberNotFound_Message, name, type.FullName));

		return SetValue(members[0], ref target, valueFactory?.Invoke(members[0].GetMemberType()), parameters);
	}

	public static bool SetValue<T>(this FieldInfo field, ref T target, object value) => SetValue<T>(field, ref target, _ => value);
	public static bool SetValue<T>(this FieldInfo field, ref T target, Func<Type, object> valueFactory)
	{
		if(field == null)
			throw new ArgumentNullException(nameof(field));

		if(field.IsInitOnly)
			return false;

		field.GetSetter<T>().Invoke(ref target, valueFactory?.Invoke(field.FieldType));
		return true;
	}

	public static bool SetValue<T>(this PropertyInfo property, ref T target, object value, params object[] parameters) => SetValue<T>(property, ref target, _ => value, parameters);
	public static bool SetValue<T>(this PropertyInfo property, ref T target, Func<Type, object> valueFactory, params object[] parameters)
	{
		if(property == null)
			throw new ArgumentNullException(nameof(property));

		if(property.CanWrite)
			property.GetSetter<T>().Invoke(ref target, valueFactory?.Invoke(property.PropertyType), parameters);

		return property.CanWrite;
	}

	public static bool SetValue<T>(this MemberInfo member, ref T target, object value, params object[] parameters) => SetValue<T>(member, ref target, _ => value, parameters);
	public static bool SetValue<T>(this MemberInfo member, ref T target, Func<Type, object> valueFactory, params object[] parameters)
	{
		if(member == null)
			throw new ArgumentNullException(nameof(member));

		switch(member.MemberType)
		{
			case MemberTypes.Field:
				var field = (FieldInfo)member;

				if(field.IsInitOnly)
					return false;

				field.GetSetter<T>().Invoke(ref target, valueFactory?.Invoke(field.FieldType));
				return true;
			case MemberTypes.Property:
				var property = (PropertyInfo)member;

				if(property.CanWrite)
					property.GetSetter<T>().Invoke(ref target, valueFactory?.Invoke(property.PropertyType), parameters);

				return property.CanWrite;
			default:
				throw new NotSupportedException(string.Format(Properties.Resources.Reflection_UnsupportedMemberKind_Message, member.MemberType));
		}
	}

	public static bool SetValue<T>(ref T target, string name, object value, params object[] parameters) => SetValue<T>(ref target, name, _ => value, parameters);
	public static bool SetValue<T>(ref T target, string name, Func<Type, object> valueFactory, params object[] parameters)
	{
		if(target == null)
			throw new ArgumentNullException(nameof(target));

		var type = target.GetType();
		var members = string.IsNullOrEmpty(name) ?
			type.GetDefaultMembers() :
			type.GetMember(name, MemberTypes.Property | MemberTypes.Field, BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.IgnoreCase);

		if(members == null || members.Length == 0)
			throw new ArgumentException(string.Format(Properties.Resources.Reflection_MemberNotFound_Message, name, type.FullName));

		return SetValue(members[0], ref target, valueFactory?.Invoke(members[0].GetMemberType()), parameters);
	}

	public static bool TrySetValue(this FieldInfo field, ref object target, object value) => TrySetValue(field, ref target, _ => value);
	public static bool TrySetValue(this FieldInfo field, ref object target, Func<Type, object> valueFactory)
	{
		if(field == null || field.IsInitOnly)
			return false;

		field.GetSetter().Invoke(ref target, valueFactory?.Invoke(field.FieldType));
		return true;
	}

	public static bool TrySetValue(this PropertyInfo property, ref object target, object value, params object[] parameters) => TrySetValue(property, ref target, _ => value, parameters);
	public static bool TrySetValue(this PropertyInfo property, ref object target, Func<Type, object> valueFactory, params object[] parameters)
	{
		if(property == null || !property.CanWrite)
			return false;

		return PropertyInfoExtension.TrySetValue(property, ref target, valueFactory?.Invoke(property.PropertyType), parameters);
	}

	public static bool TrySetValue(this MemberInfo member, ref object target, object value, params object[] parameters) => TrySetValue(member, ref target, _ => value, parameters);
	public static bool TrySetValue(this MemberInfo member, ref object target, Func<Type, object> valueFactory, params object[] parameters)
	{
		if(member == null)
			return false;

		switch(member.MemberType)
		{
			case MemberTypes.Field:
				var field = (FieldInfo)member;

				if(field.IsInitOnly)
					return false;

				field.GetSetter().Invoke(ref target, valueFactory?.Invoke(field.FieldType));

				return true;
			case MemberTypes.Property:
				var property = (PropertyInfo)member;

				if(!property.CanWrite)
					return false;

				return PropertyInfoExtension.TrySetValue(property, ref target, valueFactory?.Invoke(property.PropertyType), parameters);
		}

		return false;
	}

	public static bool TrySetValue(ref object target, string name, object value, params object[] parameters) => TrySetValue(ref target, name, _ => value, parameters);
	public static bool TrySetValue(ref object target, string name, Func<Type, object> valueFactory, params object[] parameters)
	{
		if(target == null)
			return false;

		var type = (target as Type) ?? target.GetType();
		var members = string.IsNullOrEmpty(name) ?
			type.GetDefaultMembers() :
			type.GetMember(name, MemberTypes.Property | MemberTypes.Field, BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.IgnoreCase);

		if(members == null || members.Length == 0)
			return false;

		return TrySetValue(members[0], ref target, valueFactory?.Invoke(members[0].GetMemberType()), parameters);
	}

	public static bool TrySetValue<T>(this FieldInfo field, ref T target, object value) => TrySetValue<T>(field, ref target, _ => value);
	public static bool TrySetValue<T>(this FieldInfo field, ref T target, Func<Type, object> valueFactory)
	{
		if(field == null || field.IsInitOnly)
			return false;

		field.GetSetter<T>().Invoke(ref target, valueFactory?.Invoke(field.FieldType));
		return true;
	}

	public static bool TrySetValue<T>(this PropertyInfo property, ref T target, object value, params object[] parameters) => TrySetValue<T>(property, ref target, _ => value, parameters);
	public static bool TrySetValue<T>(this PropertyInfo property, ref T target, Func<Type, object> valueFactory, params object[] parameters)
	{
		if(property == null || !property.CanWrite)
			return false;

		return PropertyInfoExtension.TrySetValue(property, ref target, valueFactory?.Invoke(property.PropertyType), parameters);
	}

	public static bool TrySetValue<T>(this MemberInfo member, ref T target, object value, params object[] parameters) => TrySetValue<T>(member, ref target, _ => value, parameters);
	public static bool TrySetValue<T>(this MemberInfo member, ref T target, Func<Type, object> valueFactory, params object[] parameters)
	{
		if(member == null)
			return false;

		switch(member.MemberType)
		{
			case MemberTypes.Field:
				var field = (FieldInfo)member;

				if(field.IsInitOnly)
					return false;

				field.GetSetter<T>().Invoke(ref target, valueFactory?.Invoke(field.FieldType));

				return true;
			case MemberTypes.Property:
				var property = (PropertyInfo)member;

				if(!property.CanWrite)
					return false;

				return PropertyInfoExtension.TrySetValue(property, ref target, valueFactory?.Invoke(property.PropertyType), parameters);
		}

		return false;
	}

	public static bool TrySetValue<T>(ref T target, string name, object value, params object[] parameters) => TrySetValue<T>(ref target, name, _ => value, parameters);
	public static bool TrySetValue<T>(ref T target, string name, Func<Type, object> valueFactory, params object[] parameters)
	{
		if(target == null)
			return false;

		var type = target.GetType();
		var members = string.IsNullOrEmpty(name) ?
			type.GetDefaultMembers() :
			type.GetMember(name, MemberTypes.Property | MemberTypes.Field, BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.IgnoreCase);

		if(members == null || members.Length == 0)
			return false;

		return TrySetValue<T>(members[0], ref target, valueFactory?.Invoke(members[0].GetMemberType()), parameters);
	}
	#endregion

	#region 辅助方法
	internal static object GetTarget<T>(T target, Type declaringType)
	{
		object instance = target;

		if(instance == null)
			throw new NullReferenceException();

		if(!declaringType.IsInstanceOfType(instance))
			throw new InvalidCastException();

		//非泛型访问器在结构体的副本上操作，保持其他装箱引用不变。
		return !typeof(T).IsValueType && declaringType.IsValueType ? RuntimeHelpers.GetObjectValue(instance) : instance;
	}

	internal static object ConvertValue(object value, Type type)
	{
		if(type.IsValueType)
		{
			var underlying = Nullable.GetUnderlyingType(type);
			return value == null && underlying != null ? null : Convert.ChangeType(value, underlying ?? type);
		}

		if(value != null && !type.IsInstanceOfType(value))
			throw new InvalidCastException();

		return value;
	}

	internal static Type GetMemberType(this MemberInfo member) => member.MemberType switch
	{
		MemberTypes.Field => ((FieldInfo)member).FieldType,
		MemberTypes.Property => ((PropertyInfo)member).PropertyType,
		MemberTypes.Method => ((MethodInfo)member).ReturnType,
		MemberTypes.Event => ((EventInfo)member).EventHandlerType,
		MemberTypes.TypeInfo => member as Type,
		_ => null,
	};
	#endregion
}
