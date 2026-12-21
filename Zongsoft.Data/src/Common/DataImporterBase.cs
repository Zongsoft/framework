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
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Reflection;
using Zongsoft.Collections;

namespace Zongsoft.Data.Common;

public abstract class DataImporterBase : IDataImporter
{
	#region 导入方法
	public ValueTask ImportAsync(DataImportContext context, CancellationToken cancellation = default) =>
		context.Session.ImportAsync(context, this, cancellation);

	internal ValueTask ImportCoreAsync(DataImportContext context, CancellationToken cancellation) =>
		this.OnImportAsync(context, GetMembers(context), cancellation);
	#endregion

	#region 保护方法
	protected static IAsyncEnumerable<object> GetRecordsAsync(DataImportContext context) => Utility.EnumerateAsync(context.Data);
	#endregion

	#region 抽象方法
	/// <summary>将指定成员的数据批量写入目标实体，并更新导入上下文中的记录数。</summary>
	/// <param name="context">当前导入上下文。</param>
	/// <param name="members">按导入顺序排列的成员集合。</param>
	/// <param name="cancellation">用于取消导入操作的令牌。</param>
	/// <returns>表示异步导入操作的任务。</returns>
	protected abstract ValueTask OnImportAsync(DataImportContext context, MemberCollection members, CancellationToken cancellation = default);
	#endregion

	#region 私有方法
	private static MemberCollection GetMembers(DataImportContext context)
	{
		var members = new MemberCollection();

		if(typeof(System.Collections.IDictionary).IsAssignableFrom(context.ModelType))
			GenerateMembersWithoutInfo(context, members);
		else
			GenerateMembersWithInfo(context, members);

		return members.Count > 0 ? members :
			throw new DataOperationException(string.Format(Properties.Resources.DataImporter_MembersUndetermined_Message, context.ModelType));

		static MemberInfo GetMemberInfo(Type type, string name) =>
			(MemberInfo)type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance) ??
			(MemberInfo)type.GetField(name, BindingFlags.Public | BindingFlags.Instance);

		static void GenerateMembersWithInfo(DataImportContext context, MemberCollection members)
		{
			if(context.Members == null || context.Members.Length == 0)
			{
				foreach(var property in context.Entity.Properties)
				{
					if(property.IsComplex)
						continue;

					var info = GetMemberInfo(context.ModelType, property.Name);
					if(info != null)
						members.Add(new Member(context, (Metadata.IDataEntitySimplexProperty)property, info));
				}
			}
			else
			{
				for(int i = 0; i < context.Members.Length; i++)
				{
					if(context.Entity.Properties.TryGetValue(context.Members[i], out var property))
					{
						if(property.IsComplex)
							throw new DataException(string.Format(Properties.Resources.DataImporter_NavigationPropertyUnsupported_Message, property.Name));

						var info = GetMemberInfo(context.ModelType, property.Name);
						if(info != null)
							members.Add(new Member(context, (Metadata.IDataEntitySimplexProperty)property, info));
					}
				}
			}
		}

		static void GenerateMembersWithoutInfo(DataImportContext context, MemberCollection members)
		{
			if(context.Members == null || context.Members.Length == 0)
			{
				foreach(var property in context.Entity.Properties)
				{
					if(property.IsComplex)
						continue;

					members.Add(new Member(context, (Metadata.IDataEntitySimplexProperty)property, null));
				}
			}
			else
			{
				for(int i = 0; i < context.Members.Length; i++)
				{
					if(context.Entity.Properties.TryGetValue(context.Members[i], out var property))
					{
						if(property.IsComplex)
							throw new DataException(string.Format(Properties.Resources.DataImporter_NavigationPropertyUnsupported_Message, property.Name));

						members.Add(new Member(context, (Metadata.IDataEntitySimplexProperty)property, null));
					}
				}
			}
		}
	}
	#endregion

	#region 嵌套结构
	public sealed class Member
	{
		#region 私有变量
		private readonly DataImportContextBase _context;
		private readonly IDataValidator _validator;
		private readonly Delegate _getter;
		private readonly Delegate _setter;
		private readonly bool _isIndexer;
		#endregion

		#region 构造函数
		public Member(DataImportContextBase context, Metadata.IDataEntityProperty property, MemberInfo member)
		{
			_context = context ?? throw new ArgumentNullException(nameof(context));
			_validator = DataEnvironment.Validators.GetValidator(context);
			this.Property = property ?? throw new ArgumentNullException(nameof(property));
			this.Name = property.Name;

			switch(member)
			{
				case FieldInfo fieldInfo:
					this.Type = fieldInfo.FieldType;
					_getter = fieldInfo.GetGetter();
					_setter = fieldInfo.GetSetter();
					break;
				case PropertyInfo propertyInfo:
					this.Type = propertyInfo.PropertyType;
					_getter = propertyInfo.GetGetter();
					_setter = propertyInfo.GetSetter();
					_isIndexer = propertyInfo.GetIndexParameters().Length > 0;
					break;
				default:
					if(member != null)
						throw new ArgumentException(string.Format(Properties.Resources.DataImporter_InvalidMember_Message, member.Name));
					break;
			}
		}
		#endregion

		#region 公共字段
		public readonly string Name;
		public readonly Type Type;
		public readonly Metadata.IDataEntityProperty Property;
		#endregion

		#region 公共方法
		public bool IsSimplex(out Metadata.IDataEntitySimplexProperty simplex)
		{
			simplex = this.Property as Metadata.IDataEntitySimplexProperty;
			return simplex != null;
		}

		public bool IsComplex(out Metadata.IDataEntityComplexProperty complex)
		{
			complex = this.Property as Metadata.IDataEntityComplexProperty;
			return complex != null;
		}

		/// <summary>读取待导入的成员值并应用序号、验证和默认值规则。</summary>
		/// <param name="target">当前导入记录。</param>
		/// <param name="cancellation">取消令牌。</param>
		/// <returns>返回更新后的记录和成员值。后续成员应使用返回的记录。</returns>
		public async ValueTask<MemberValue> GetValueAsync(object target, CancellationToken cancellation = default)
		{
			object value;

			if(!this.IsSimplex(out var property))
				return new MemberValue { Target = target };

			//判断当前属性是否使用序号
			if(CanSequence(property.Sequence))
			{
				//获取目标的当前属性值，如果获取失败或其值为空或数字零，则递增该字段序号
				if(!this.TryGetMemberValue(ref target, out value) || value == null || Convert.IsDBNull(value) || Zongsoft.Common.Convert.IsZero(value))
				{
					//递增当前属性对应的序号
					var id = await _context.DataAccess.Sequencer.IncreaseAsync(property, 1, cancellation).ConfigureAwait(false);

					//尝试将递增的序号值写入到目标对象的属性
					this.SetMemberValue(ref target, Zongsoft.Common.Convert.ConvertValue(id, this.Type));

					//返回最新的序号值
					return new MemberValue { Target = target, Value = Convert.ChangeType(id, property.Type.DbType.AsType()) };
				}
			}

			//验证当前属性是否需要强制更新其值
			var result = _validator == null ? default : await _validator.OnImportAsync(_context, this.Property, cancellation).ConfigureAwait(false);
			if(result.HasValue)
			{
				value = result.Value;

				//尝试验证器返回的值写入到目标对象的属性
				this.SetMemberValue(ref target, value);

				//返回验证后的值
				return new MemberValue { Target = target, Value = ConvertValue(value, property.Type, property.Length, property.Nullable) };
			}

			if(!this.TryGetMemberValue(ref target, out value))
				value = property.DefaultValue;
			else if((value is null or DBNull) && (property.Type.DbType is DbType.Date or DbType.Time))
				return new MemberValue { Target = target, Value = null };
			else if(value == null || value is string { Length: 0 })
				value = property.DefaultValue;

			return new MemberValue { Target = target, Value = ConvertValue(value, property.Type, property.Length, property.Nullable) };

			static object ConvertValue(object value, DbType type, int length, bool nullable)
			{
				//处理枚举类型的值，将枚举类型转换为其基元类型
				if(value is not null && value.GetType().IsEnum)
					return Convert.ChangeType(value, Enum.GetUnderlyingType(value.GetType()));

				//如果待转换的值为字符串且字段类型为字符串类型且指定了长度限制，则进行截取处理
				if(value is string text && length > 0 && IsString(type))
					return text.Length > length ? text[..length] : text;

				//如果待转换的值不为空且当前字段不允许空，则尝试获取其类型的默认值
				return value == null && !nullable ? Zongsoft.Common.TypeExtension.GetDefaultValue(DataUtility.AsType(type)) : value;
			}

			static bool IsString(DbType dbType) =>
				dbType == DbType.AnsiString ||
				dbType == DbType.AnsiStringFixedLength ||
				dbType == DbType.String ||
				dbType == DbType.StringFixedLength ||
				dbType == DbType.Xml;
		}
		#endregion

		#region 重写方法
		public override string ToString() => this.Property.ToString();
		#endregion

		#region 私有方法
		private bool TryGetMemberValue(ref object target, out object value)
		{
			if(target is System.Collections.IDictionary dictionary)
				return dictionary.TryGetValue(this.Name, out value);

			if(_getter is FieldInfoExtension.Getter getter)
				value = getter.Invoke(ref target);
			else
				value = _isIndexer ?
					((PropertyInfoExtension.Getter)_getter).Invoke(ref target, this.Name) :
					((PropertyInfoExtension.Getter)_getter).Invoke(ref target);

			return true;
		}

		private void SetMemberValue(ref object target, object value)
		{
			if(target is System.Collections.IDictionary dictionary)
			{
				dictionary[this.Name] = value;
				return;
			}

			if(_setter is FieldInfoExtension.Setter setter)
				setter.Invoke(ref target, value);
			else if(_isIndexer)
				((PropertyInfoExtension.Setter)_setter).Invoke(ref target, value, this.Name);
			else
				((PropertyInfoExtension.Setter)_setter).Invoke(ref target, value);
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
		private static bool CanSequence(Metadata.IDataEntityPropertySequence sequence) =>
			sequence != null &&
			sequence.IsExternal &&
			(sequence.References == null || sequence.References.Length == 0);
		#endregion
	}

	/// <summary>表示导入字段取值后的当前数据对象与数据库字段值。</summary>
	public struct MemberValue(object target, object value)
	{
		/// <summary>获取或设置完成字段回写后的当前数据对象。</summary>
		public object Target = target;
		/// <summary>获取或设置转换后写入数据库的字段值。</summary>
		public object Value = value;
	}

	public sealed class MemberCollection : System.Collections.ObjectModel.KeyedCollection<string, Member>
	{
		protected override string GetKeyForItem(Member member) => member.Name;
	}
	#endregion
}
