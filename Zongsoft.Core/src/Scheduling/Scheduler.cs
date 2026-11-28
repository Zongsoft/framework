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
using System.Collections.ObjectModel;

using Zongsoft.Services;

namespace Zongsoft.Scheduling;

/// <summary>提供当前宿主的可调度任务和调度器。</summary>
[System.Reflection.DefaultMember(nameof(Schedulables))]
[System.ComponentModel.DefaultProperty(nameof(Schedulables))]
public static class Scheduler
{
	#region 公共属性
	/// <summary>获取插件挂载的可调度任务集合。</summary>
	public static SchedulableCollection Schedulables { get; } = new();
	#endregion

	#region 公共方法
	/// <summary>获取在当前宿主中注册、能接受指定选项的调度器。</summary>
	/// <param name="options">作业的调度选项。</param>
	/// <returns>与选项契约匹配的唯一调度器。</returns>
	/// <exception cref="InvalidOperationException">没有匹配的调度器，或有多个不同的调度器可接受该选项。</exception>
	public static IScheduler GetScheduler(ISchedulerOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		var type = options.GetType();
		var services = ApplicationContext.Current.Services;
		IScheduler result = null;

		foreach(var optionType in GetOptionTypes(type))
		{
			var contract = typeof(IScheduler<>).MakeGenericType(optionType);

			foreach(IScheduler scheduler in services.ResolveAll(contract))
			{
				if(result != null && !ReferenceEquals(result, scheduler))
					throw new InvalidOperationException(string.Format(Properties.Resources.Scheduler_AmbiguousOptions_Message, type, result.GetType(), scheduler.GetType()));

				result = scheduler;
			}
		}

		return result ?? throw new InvalidOperationException(string.Format(Properties.Resources.Scheduler_UnsupportedOptions_Message, type));
	}
	#endregion

	#region 私有方法
	private static IEnumerable<Type> GetOptionTypes(Type type)
	{
		for(var current = type; current?.IsClass == true && typeof(ISchedulerOptions).IsAssignableFrom(current); current = current.BaseType)
			yield return current;

		foreach(var contract in type.GetInterfaces())
		{
			if(typeof(ISchedulerOptions).IsAssignableFrom(contract))
				yield return contract;
		}
	}
	#endregion

	#region 嵌套子类
	/// <summary>按名称保存可调度任务。</summary>
	public sealed class SchedulableCollection() : KeyedCollection<string, ISchedulable>(StringComparer.OrdinalIgnoreCase)
	{
		protected override string GetKeyForItem(ISchedulable item) => item.Name;
	}
	#endregion
}
