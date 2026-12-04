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
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace Zongsoft.Data;

/// <summary>提供基于模型描述器、标准数据注解和模型验证接口的独立验证功能。</summary>
/// <remarks>验证依次执行成员、类型及模型接口规则；前一阶段失败不执行后一阶段。不查询数据库，不递归验证对象图。</remarks>
public sealed class ModelValidator : IModelValidator
{
	#region 单例字段
	/// <summary>获取默认的模型验证器。</summary>
	public static ModelValidator Default { get; } = new();
	#endregion

	#region 静态字段
	private static readonly ConcurrentDictionary<Type, ValidationDescriptor> _descriptors = new();
	#endregion

	#region 公共方法
	/// <summary>验证模型，失败时抛出标准验证异常。</summary>
	/// <param name="context">模型验证上下文。</param>
	public void Validate(ModelValidatorContext context)
	{
		var results = new List<ValidationResult>();
		if(!this.TryValidate(context, results))
			ThrowValidation(context, results[0]);
	}

	/// <summary>异步验证模型，失败时抛出标准验证异常。</summary>
	/// <param name="context">模型验证上下文。</param>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>表示验证操作的任务。</returns>
	public async ValueTask ValidateAsync(ModelValidatorContext context, CancellationToken cancellation = default)
	{
		var results = new List<ValidationResult>();
		if(!await this.TryValidateAsync(context, results, cancellation))
			ThrowValidation(context, results[0]);
	}

	/// <summary>同步验证模型，将失败阶段的验证结果添加到指定集合。</summary>
	/// <param name="context">模型验证上下文。</param>
	/// <param name="results">接收验证错误的集合，空值表示不收集错误。</param>
	/// <returns>验证通过返回真，否则返回假。</returns>
	/// <remarks>同步入口调用标准同步验证接口，不阻塞等待异步规则。</remarks>
	public bool TryValidate(ModelValidatorContext context, ICollection<ValidationResult> results = null)
	{
		if(!Prepare(context, results, out var descriptor, out var model, out var values))
			return false;
		if(descriptor == null)
			return true;

		var valid = true;
		var failures = results == null ? null : new List<ValidationResult>();

		foreach(var member in descriptor.Members)
		{
			if(!context.Members.Contains(member.Property.Name))
				continue;

			var validation = CreateValidationContext(context, model, member);
			var value = values.TryGetValue(member, out var supplied) ? supplied : Reflection.Reflector.GetValue(member.Property.Member, ref model);

			failures?.Clear();

			if(!Validator.TryValidateValue(value, validation, failures, member.Attributes))
			{
				AppendResults(results, failures, member.Property.Name);
				valid = false;
			}
		}

		if(!valid)
			return false;

		var modelContext = context.CreateValidationContext(model);
		if(!Validator.TryValidateValue(model, modelContext, results, descriptor.Attributes))
			return false;

		if(model is IValidatableObject validatable)
		{
			foreach(var result in validatable.Validate(modelContext) ?? [])
			{
				if(result != ValidationResult.Success)
				{
					results?.Add(result);
					valid = false;
				}
			}
		}

		return valid;
	}

	/// <summary>异步验证模型。</summary>
	/// <param name="context">模型验证上下文。</param>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>返回验证是否通过的任务。</returns>
	public ValueTask<bool> TryValidateAsync(ModelValidatorContext context, CancellationToken cancellation = default) => this.TryValidateAsync(context, null, cancellation);

	/// <summary>异步验证模型，将失败阶段的验证结果添加到指定集合。</summary>
	/// <param name="context">模型验证上下文。</param>
	/// <param name="results">接收验证错误的集合，空值表示不收集错误。</param>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>返回验证是否通过的任务。</returns>
	/// <remarks>在 .NET 11 及以上等待标准异步验证特性及模型接口；同步规则在当前调用中执行。</remarks>
	public async ValueTask<bool> TryValidateAsync(ModelValidatorContext context, ICollection<ValidationResult> results, CancellationToken cancellation = default)
	{
		cancellation.ThrowIfCancellationRequested();
		if(!Prepare(context, results, out var descriptor, out var model, out var values))
			return false;
		if(descriptor == null)
			return true;

		var valid = true;
		var failures = results == null ? null : new List<ValidationResult>();

		foreach(var member in descriptor.Members)
		{
			cancellation.ThrowIfCancellationRequested();
			if(!context.Members.Contains(member.Property.Name))
				continue;

			var validation = CreateValidationContext(context, model, member);
			var value = values.TryGetValue(member, out var supplied) ? supplied : Reflection.Reflector.GetValue(member.Property.Member, ref model);
			failures?.Clear();

			if(!await TryValidateValueAsync(value, validation, failures, member.Attributes, cancellation))
			{
				AppendResults(results, failures, member.Property.Name);
				valid = false;
			}
		}

		cancellation.ThrowIfCancellationRequested();
		if(!valid)
			return false;

		var modelContext = context.CreateValidationContext(model);
		if(!await TryValidateValueAsync(model, modelContext, results, descriptor.Attributes, cancellation))
			return false;

		#if NET11_0_OR_GREATER
		if(model is IAsyncValidatableObject asynchronous)
		{
			await foreach(var result in asynchronous.ValidateAsync(modelContext, cancellation).WithCancellation(cancellation))
			{
				cancellation.ThrowIfCancellationRequested();
				if(result != ValidationResult.Success)
				{
					results?.Add(result);
					valid = false;
				}
			}

			cancellation.ThrowIfCancellationRequested();
			return valid;
		}
		#endif

		if(model is IValidatableObject validatable)
		{
			foreach(var result in validatable.Validate(modelContext) ?? [])
			{
				cancellation.ThrowIfCancellationRequested();
				if(result != ValidationResult.Success)
				{
					results?.Add(result);
					valid = false;
				}
			}
		}

		cancellation.ThrowIfCancellationRequested();
		return valid;
	}
	#endregion

	#region 私有方法
	private static void AppendResults(ICollection<ValidationResult> results, IEnumerable<ValidationResult> failures, string member)
	{
		if(results == null)
			return;

		foreach(var failure in failures)
			results.Add(failure.MemberNames.Any() ? failure : new ValidationResult(failure.ErrorMessage, [member]));
	}

	private static bool Prepare(ModelValidatorContext context, ICollection<ValidationResult> results, out ValidationDescriptor descriptor, out object model, out Dictionary<ValidationMemberDescriptor, object> values)
	{
		ArgumentNullException.ThrowIfNull(context);

		model = null;
		values = null;
		descriptor = _descriptors.GetOrAdd(context.ModelType, type => new ValidationDescriptor(type));

		if(!descriptor.HasValidators && context.Data.Data is not IValidatableObject)
		{
			descriptor = null;
			return true;
		}

		values = new();

		var valid = true;

		foreach(var member in descriptor.Members)
		{
			var property = member.Property;
			if(!context.Members.Contains(property.Name) || !context.Data.Contains(property.Name))
				continue;

			var value = context.Data.GetValue(property.Name);
			var type = property.Type;

			//转换仅用于验证，明确提交的 null 与未提交成员保持区别。
			if((value == null && type.IsValueType && Nullable.GetUnderlyingType(type) == null) || !Common.Convert.TryConvertValue(value, type, out var converted))
			{
				results?.Add(new ValidationResult(Properties.Resources.DataArgumentException_Message, [property.Name]));
				valid = false;
			}
			else
				values.Add(member, converted);
		}

		if(valid)
			model = descriptor.CreateModel(context);

		return valid;
	}

	private static ValidationContext CreateValidationContext(ModelValidatorContext context, object model, ValidationMemberDescriptor member)
	{
		var validation = context.CreateValidationContext(model);
		validation.MemberName = member.Property.Name;
		validation.DisplayName = member.Display?.GetName() ?? member.DisplayName ?? member.Property.Label ?? member.Property.Name;
		return validation;
	}

	private static ValueTask<bool> TryValidateValueAsync(object value, ValidationContext context, ICollection<ValidationResult> results, ValidationAttribute[] attributes, CancellationToken cancellation)
	{
		cancellation.ThrowIfCancellationRequested();
		#if NET11_0_OR_GREATER
		return new(Validator.TryValidateValueAsync(value, context, results, attributes, cancellation));
		#else
		return ValueTask.FromResult(Validator.TryValidateValue(value, context, results, attributes));
		#endif
	}

	private static void ThrowValidation(ModelValidatorContext context, ValidationResult result)
	{
		var member = result.MemberNames.FirstOrDefault();
		object value = context.Data.Data;

		if(!string.IsNullOrEmpty(member))
			context.Data.TryGetValue(member, out value);

		throw new ValidationException(result, null, value);
	}

	private static object CreateModel<T>(ModelValidatorContext context)
	{
		if(context.Data.Data is T model)
			return model;

		var descriptor = Model.GetDescriptor<T>();
		if(descriptor == null)
			return context.Data.AsModel<T>();

		var values = context.Data
			.Where(entry => descriptor.Properties.Contains(entry.Key) && context.Members.Contains(entry.Key))
			.ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.OrdinalIgnoreCase);

		return DataDictionary.GetDictionary(values).AsModel<T>();
	}
	#endregion

	#region 嵌套类型
	private sealed class ValidationDescriptor
	{
		public ValidationDescriptor(Type type)
		{
			this.Attributes = Attribute.GetCustomAttributes(type, typeof(ValidationAttribute), true).Cast<ValidationAttribute>().ToArray();
			this.Members = Model.GetDescriptor(type)?.Properties
				.Select(property => new ValidationMemberDescriptor(property))
				.Where(member => member.Attributes.Length > 0).ToArray() ?? [];
			this.HasValidators = this.Attributes.Length > 0 || this.Members.Length > 0 || typeof(IValidatableObject).IsAssignableFrom(type);
			this.CreateModel = typeof(ModelValidator).GetMethod(nameof(ModelValidator.CreateModel), BindingFlags.Static | BindingFlags.NonPublic)
				.MakeGenericMethod(type).CreateDelegate<Func<ModelValidatorContext, object>>();
		}

		public bool HasValidators { get; }
		public ValidationAttribute[] Attributes { get; }
		public ValidationMemberDescriptor[] Members { get; }
		public Func<ModelValidatorContext, object> CreateModel { get; }
	}

	private sealed class ValidationMemberDescriptor
	{
		public ValidationMemberDescriptor(ModelPropertyDescriptor property)
		{
			this.Property = property;
			this.Display = property.Member.GetCustomAttribute<DisplayAttribute>(true);
			this.DisplayName = property.Member.GetCustomAttribute<DisplayNameAttribute>(true)?.DisplayName;
			this.Attributes = Attribute.GetCustomAttributes(property.Member, typeof(ValidationAttribute), true).Cast<ValidationAttribute>().ToArray();
		}

		public ModelPropertyDescriptor Property { get; }
		public ValidationAttribute[] Attributes { get; }
		public DisplayAttribute Display { get; }
		public string DisplayName { get; }
	}
	#endregion
}
