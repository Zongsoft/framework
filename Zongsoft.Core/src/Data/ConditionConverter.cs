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
using System.Collections;
using System.Collections.Generic;

namespace Zongsoft.Data;

public class ConditionConverter : IConditionConverter
{
	#region 私有变量
	private static IConditionConverter _default;
	#endregion

	#region 单例属性
	public static IConditionConverter Default
	{
		get
		{
			if(_default == null)
				System.Threading.Interlocked.CompareExchange(ref _default, new ConditionConverter(), null);

			return _default;
		}
		set
		{
			_default = value ?? throw new ArgumentNullException();
		}
	}
	#endregion

	#region 成员字段
	private char _wildcard;
	#endregion

	#region 构造函数
	public ConditionConverter() => _wildcard = '%';
	#endregion

	#region 公共属性
	public char Wildcard
	{
		get => _wildcard;
		set => _wildcard = value;
	}
	#endregion

	#region 公共方法
	public virtual ICondition Convert(ConditionConverterContext context)
	{
		//如果当前属性类型是模型接口(条件)，则进行嵌套转换
		if(typeof(IModel).IsAssignableFrom(context.Type))
		{
			if(context.Operator is ConditionOperator.Exists or ConditionOperator.NotExists)
			{
				var filter = Criteria.Transform((IModel)context.Value);
				return filter == null ? null : new Condition(context.GetFullName(), filter, context.Operator.Value);
			}

			return Criteria.Transform((IModel)context.Value, context.GetFullName());
		}

		//判断当前属性是否可以忽略
		if(this.IsIgnorable(context))
			return null;

		ICondition result = null;
		//确定是否为区间值，如果是则返回区间条件
		if(IsRange(context.Type) && Range.HasValue(context.Value, Fallback))
			return result;

		var optor = context.Operator;

		//只有当属性没有指定运算符需要确定运算符
		if(optor == null)
		{
			optor = ConditionOperator.Equal;

			if(typeof(ICollection).IsAssignableFrom(context.Type) || Zongsoft.Common.TypeExtension.IsAssignableFrom(typeof(ICollection<>), context.Type))
				optor = ConditionOperator.In;
		}

		var value = context.Value;

		if(value is null or DBNull && !Condition.Utility.AcceptsNull(optor.Value))
			throw new DataArgumentException(context.GetFullName());

		if(optor is ConditionOperator.In or ConditionOperator.NotIn)
		{
			value = Condition.Utility.Filter(value, context.Behaviors, () => new DataArgumentException(context.GetFullName()), true);
			if(value == null)
				return null;
		}

		//如果当前属性只对应一个条件
		if(context.Names.Length == 1)
			return new Condition(context.GetFullName(), this.GetValue(optor, value), optor.Value);

		//当一个属性对应多个条件，则这些条件之间以“或”关系进行组合
		var conditions = ConditionCollection.Or();

		for(int i = 0; i < context.Names.Length; i++)
		{
			conditions.Add(new Condition(context.GetFullName(i), this.GetValue(optor, value), optor.Value));
		}

		return conditions;

		void Fallback(Func<string, Condition> factory)
		{
			if(context.Names.Length == 1)
			{
				result = factory(context.GetFullName(0));
				return;
			}

			var criteria = ConditionCollection.Or();

			for(int i = 0; i < context.Names.Length; i++)
			{
				criteria.Add(factory(context.GetFullName(i)));
			}

			result = criteria;
		}
	}
	#endregion

	#region 保护方法
	protected bool IsIgnorable(ConditionConverterContext context)
	{
		if(Condition.Utility.IsIgnored(context.Value, context.Behaviors))
			return true;

		if(IsRange(context.Type))
			return Range.IsEmpty(context.Value);

		return false;
	}
	#endregion

	#region 私有方法
	private static bool IsRange(Type type)
	{
		if(type.IsGenericType && type.IsValueType)
		{
			var prototype = type.GetGenericTypeDefinition();

			if(prototype == typeof(Nullable<>))
				return IsRange(Nullable.GetUnderlyingType(type));
			else if(prototype == typeof(Range<>))
				return true;
		}

		return false;
	}

	private object GetValue(ConditionOperator? @operator, object value)
	{
		if(value == null || System.Convert.IsDBNull(value))
			return value;

		if(@operator == ConditionOperator.Like && _wildcard != '\0')
			return value.ToString().TrimEnd(_wildcard) + _wildcard;

		return value;
	}
	#endregion

	#region 嵌套子类
	public class StringSplitter : ConditionConverter
	{
		#region 公共字段
		public readonly char[] Separators;
		#endregion

		#region 构造函数
		public StringSplitter() => this.Separators = [',', ';', '|'];
		public StringSplitter(params char[] separators) => this.Separators = separators;
		#endregion

		#region 重写方法
		public override ICondition Convert(ConditionConverterContext context)
		{
			if(context.Value is string text && !string.IsNullOrEmpty(text))
			{
				var parts = text.Split(this.Separators, StringSplitOptions.TrimEntries);
				var values = (string[])Condition.Utility.Filter(parts, context.Behaviors, () => new DataArgumentException(context.GetFullName()), true);
				if(values == null)
					return null;

				if(context.Names.Length == 1)
					return values.Length == 1 ? Condition.Equal(context.GetFullName(), values[0]) : Condition.In(context.GetFullName(), values);

				var criteria = ConditionCollection.Or();

				for(int i = 0; i < context.Names.Length; i++)
				{
					criteria.Add(
						values.Length == 1 ? Condition.Equal(context.GetFullName(i), values[0]) : Condition.In(context.GetFullName(i), values)
					);
				}

				return criteria;
			}

			return base.Convert(context);
		}
		#endregion
	}
	#endregion
}
