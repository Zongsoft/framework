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
using System.Text;
using System.Reflection;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Collections.ObjectModel;

using Microsoft.Extensions.DependencyInjection;

namespace Zongsoft.Quantities;

partial class Unit
{
	#region 成员字段
	private static IServiceProvider _services;
	#endregion

	#region 扩展集合
	internal static IServiceProvider ServiceProvider => Volatile.Read(ref _services);
	/// <summary>获取当前有效的单位提供程序集合。</summary>
	public static UnitProviderCollection Providers { get; } = new();
	/// <summary>获取当前有效的单位换算器集合。</summary>
	public static UnitConverterCollection Converters { get; } = new();
	#endregion

	#region 公共方法
	/// <summary>获取当前可用的单位快照，按忽略大小写的代号访问。</summary>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>按代号索引的单位目录。</returns>
	public static ValueTask<IReadOnlyDictionary<string, IUnit>> GetAsync(CancellationToken cancellation = default)
	{
		cancellation.ThrowIfCancellationRequested();
		return GetAsync(Providers.GetSnapshot(ServiceProvider), cancellation);
	}

	/// <summary>获取内置单位和指定来源提供的单位快照。</summary>
	/// <param name="predicate">选择本次查询使用的提供程序。</param>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>按代号索引的单位目录。</returns>
	public static ValueTask<IReadOnlyDictionary<string, IUnit>> GetAsync(Predicate<IUnitProvider> predicate, CancellationToken cancellation)
	{
		ArgumentNullException.ThrowIfNull(predicate);
		cancellation.ThrowIfCancellationRequested();
		var providers = Providers.GetSnapshot(ServiceProvider);
		return GetAsync(Array.FindAll(providers, predicate), cancellation);
	}

	/// <summary>查找单位，代号未知时返回空值。</summary>
	/// <param name="code">稳定单位代号。</param>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>匹配的单位，未找到时为空。</returns>
	public static async ValueTask<IUnit> FindAsync(string code, CancellationToken cancellation = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(code);
		var units = await GetAsync(cancellation);
		return units.TryGetValue(code.Trim(), out var unit) ? unit : null;
	}

	/// <summary>尝试按代号或符号识别单位。</summary>
	/// <param name="text">单位代号或符号。</param>
	/// <param name="units">按代号索引的单位目录，为空引用时使用内置单位。</param>
	/// <param name="unit">唯一匹配的单位，未匹配或有歧义时为空。</param>
	/// <returns>找到唯一匹配的单位时返回真。</returns>
	public static bool TryResolve(ReadOnlySpan<char> text, IReadOnlyDictionary<string, IUnit> units, out IUnit unit) =>
		TryResolve(text, units, null, out unit);

	/// <summary>按代号、区分大小写的符号、别称或指定语言的名称识别单位。</summary>
	/// <param name="text">待识别的单位文本。</param>
	/// <param name="units">按代号索引的单位目录，为空引用时使用内置单位。</param>
	/// <param name="culture">单位名称的来源语言，为空引用时仍识别代号、符号和别称。</param>
	/// <param name="unit">唯一匹配的单位，未匹配或有歧义时为空。</param>
	/// <returns>找到唯一匹配的单位时返回真。</returns>
	public static bool TryResolve(ReadOnlySpan<char> text, IReadOnlyDictionary<string, IUnit> units, CultureInfo culture, out IUnit unit)
	{
		unit = null;
		text = text.Trim();
		if(text.IsEmpty)
			return false;

		var token = text.ToString();
		IUnit byCode;

		if(units == null)
		{
			TryParse(text, out var builtin);
			byCode = builtin;
		}
		else if(!units.TryGetValue(token, out byCode))
			byCode = units.Values.FirstOrDefault(candidate => StringComparer.OrdinalIgnoreCase.Equals(token, candidate.Code));

		// 当代号本身也是符号时，保留 s/S、h/H、t/T 的大小写含义。
		if(byCode is not null && (token == byCode.Code || byCode.Symbol == null ||
			!string.Equals(token, byCode.Symbol, StringComparison.OrdinalIgnoreCase)))
		{
			unit = byCode;
			return true;
		}

		string symbol;

		try
		{
			symbol = token.Normalize(NormalizationForm.FormKC).Replace('∕', '/');
		}
		catch(ArgumentException)
		{
			return false;
		}

		var candidates = units == null ? All : units.Values;
		foreach(var candidate in candidates)
		{
			var matchesSymbol = !string.IsNullOrEmpty(candidate.Symbol) && symbol == candidate.Symbol.Normalize(NormalizationForm.FormKC).Replace('∕', '/');
			if(!matchesSymbol && !candidate.Aliases.Contains(token, StringComparer.Ordinal) && (culture == null || !string.Equals(token, candidate.GetName(culture), StringComparison.OrdinalIgnoreCase)))
				continue;

			if(unit is not null)
			{
				unit = null;
				return false;
			}

			unit = candidate;
		}

		unit ??= byCode;
		return unit is not null;
	}

	/// <summary>换算已注册的单位，未知代号引发异常，缺少换算规则时返回空值。</summary>
	/// <param name="value">待换算的数值。</param>
	/// <param name="source">来源单位代号。</param>
	/// <param name="target">目标单位。</param>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>换算结果，缺少适用规则时为空。</returns>
	public static ValueTask<Quantity?> ConvertAsync(object value, string source, string target, CancellationToken cancellation = default)
	{
		cancellation.ThrowIfCancellationRequested();
		var services = ServiceProvider;
		return ConvertAsync(value, source, target, Providers.GetSnapshot(services), Converters.GetExtensions(services), services, cancellation);
	}

	/// <summary>在一次换算中使用指定的单位提供程序和换算器。</summary>
	/// <param name="value">待换算的数值。</param>
	/// <param name="source">来源单位代号。</param>
	/// <param name="target">目标单位代号。</param>
	/// <param name="providers">本次换算使用的单位提供程序。</param>
	/// <param name="converters">本次换算使用的换算器。</param>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>换算结果，缺少适用规则时为空。</returns>
	public static ValueTask<Quantity?> ConvertAsync(object value, string source, string target, IEnumerable<IUnitProvider> providers, IEnumerable<IUnitConverter> converters, CancellationToken cancellation = default)
	{
		cancellation.ThrowIfCancellationRequested();
		return ConvertAsync(value, source, target,
			providers?.Distinct<IUnitProvider>(ReferenceEqualityComparer.Instance).ToArray() ?? [],
			converters?.Distinct<IUnitConverter>(ReferenceEqualityComparer.Instance).ToArray() ?? [], null, cancellation);
	}

	/// <summary>在目录中按代号查找来源和目标单位并换算数量。</summary>
	/// <param name="quantity">待换算的数量。</param>
	/// <param name="target">目标单位代号。</param>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>换算结果，缺少适用规则时为空。</returns>
	public static ValueTask<Quantity?> ConvertAsync(Quantity quantity, string target, CancellationToken cancellation = default)
	{
		if(quantity.Unit is null)
			throw new ArgumentException(Properties.Resources.InvalidFormat_Message, nameof(quantity));

		return ConvertAsync(quantity.Value, quantity.Unit.Code, target, cancellation);
	}

	/// <summary>使用数量的来源单位实例和指定的目标单位实例换算，无需注册单位。</summary>
	/// <param name="quantity">待换算的数量。</param>
	/// <param name="target">目标单位实例。</param>
	/// <param name="cancellation">取消标记。</param>
	/// <returns>使用目标单位实例的数量，缺少适用规则时为空。</returns>
	public static ValueTask<Quantity?> ConvertAsync(Quantity quantity, IUnit target, CancellationToken cancellation = default)
	{
		cancellation.ThrowIfCancellationRequested();
		ArgumentNullException.ThrowIfNull(target);

		if(quantity.Unit is null)
			throw new ArgumentException(Properties.Resources.InvalidFormat_Message, nameof(quantity));

		var services = ServiceProvider;
		return ConvertAsync(quantity, target, Converters.GetExtensions(services), services, cancellation);
	}
	#endregion

	#region 私有方法
	private static async ValueTask<IReadOnlyDictionary<string, IUnit>> GetAsync(IUnitProvider[] providers, CancellationToken cancellation)
	{
		cancellation.ThrowIfCancellationRequested();
		var units = new Dictionary<string, IUnit>(StringComparer.OrdinalIgnoreCase);
		var owners = new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase);

		foreach(var unit in Unit.All)
			Add(unit, typeof(Unit));

		foreach(var provider in providers)
		{
			await foreach(var unit in provider.GetAsync(cancellation).WithCancellation(cancellation))
				Add(unit, provider.GetType());
		}

		return new ReadOnlyDictionary<string, IUnit>(units);

		void Add(IUnit unit, Type owner)
		{
			ArgumentNullException.ThrowIfNull(unit);
			ArgumentException.ThrowIfNullOrWhiteSpace(unit.Code);
			ArgumentException.ThrowIfNullOrWhiteSpace(unit.Name);

			if(unit.Code != unit.Code.Trim() || unit.Code.Any(character => !char.IsAscii(character) || char.IsControl(character)))
				throw new ArgumentException(Properties.Resources.InvalidFormat_Message, nameof(unit.Code));

			if(!units.TryAdd(unit.Code, unit))
				throw new InvalidOperationException(string.Format(Properties.Resources.Unit_Duplicate_Message, unit.Code, owners[unit.Code], owner));

			owners.Add(unit.Code, owner);
		}
	}

	private static async ValueTask<Quantity?> ConvertAsync(object value, string source, string target, IUnitProvider[] providers, IUnitConverter[] converters, IServiceProvider services, CancellationToken cancellation)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(source);
		ArgumentException.ThrowIfNullOrWhiteSpace(target);

		var units = await GetAsync(providers, cancellation);
		var from = units[source.Trim()];
		var to = units[target.Trim()];

		return await ConvertAsync(new Quantity(value, from), to, converters, services, cancellation);
	}

	private static async ValueTask<Quantity?> ConvertAsync(Quantity quantity, IUnit target, IUnitConverter[] converters, IServiceProvider services, CancellationToken cancellation)
	{
		if(string.Equals(quantity.Unit.Code, target.Code, StringComparison.OrdinalIgnoreCase))
			return new Quantity(quantity.Value, target);

		var declared = GetDeclaredConverters(quantity.Unit, target, converters, services);
		return await TryConvertAsync(quantity, target, declared, cancellation) ??
			await TryConvertAsync(quantity, target, converters.Where(item => !declared.Contains(item)), cancellation);
	}

	private static HashSet<IUnitConverter> GetDeclaredConverters(IUnit source, IUnit target, IUnitConverter[] extensions, IServiceProvider services)
	{
		var declared = new HashSet<IUnitConverter>(ReferenceEqualityComparer.Instance);
		var sourceType = Declare(source);
		var targetType = Declare(target);
		Resolve(sourceType);

		if(targetType != sourceType)
			Resolve(targetType);

		return declared;

		Type Declare(IUnit unit)
		{
			if(unit.Converter is IUnitConverter converter)
			{
				declared.Add(converter);
				return null;
			}

			for(var type = unit.GetType(); type != null; type = type.BaseType)
			{
				if(type.GetCustomAttribute<UnitConverterAttribute>(false) is { } attribute)
					return attribute.ConverterType;
			}

			return null;
		}

		void Resolve(Type type)
		{
			if(type == null)
				return;

			foreach(var converter in extensions)
			{
				if(type.IsInstanceOfType(converter))
					declared.Add(converter);
			}

			if(!declared.Any(type.IsInstanceOfType))
				declared.Add((IUnitConverter)(services?.GetService(type) ?? Activator.CreateInstance(type)));
		}
	}

	private static async ValueTask<Quantity?> TryConvertAsync(Quantity input, IUnit to, IEnumerable<IUnitConverter> converters, CancellationToken cancellation)
	{
		Quantity? result = null;

		foreach(var converter in converters)
		{
			var converted = await converter.ConvertAsync(input, to, cancellation);
			if(!converted.HasValue)
				continue;

			var code = converted.Value.Unit?.Code;
			if(!string.Equals(code, to.Code, StringComparison.OrdinalIgnoreCase))
				throw new InvalidOperationException(string.Format(Properties.Resources.Unit_UnexpectedConversionUnit_Message, converter.GetType(), code ?? string.Empty, to.Code));

			if(result.HasValue)
				throw new InvalidOperationException(string.Format(Properties.Resources.Unit_AmbiguousConversion_Message, input.Unit.Code, to.Code));

			result = converted;
		}

		return result.HasValue ? new Quantity(Quantity.PreserveType(input.Value, result.Value.Value), to) : null;
	}
	#endregion

	#region 扩展注册
	internal static void AddExtension<T>(List<(IServiceProvider Owner, T Item)> registrations, T item) where T : class
	{
		ArgumentNullException.ThrowIfNull(item);

		lock(registrations)
		{
			var owner = ServiceProvider;

			if(FindRegistration(registrations, owner, item) < 0)
				registrations.Add((owner, item));
		}
	}

	internal static bool RemoveExtension<T>(List<(IServiceProvider Owner, T Item)> registrations, T item) where T : class
	{
		lock(registrations)
		{
			var index = FindRegistration(registrations, ServiceProvider, item);

			if(index < 0)
				return false;

			registrations.RemoveAt(index);
			return true;
		}
	}

	internal static void RemoveOwnedExtensions<T>(List<(IServiceProvider Owner, T Item)> registrations, IServiceProvider owner) where T : class
	{
		lock(registrations)
			registrations.RemoveAll(entry => ReferenceEquals(entry.Owner, owner));
	}

	internal static T[] GetExtensionSnapshot<T>(List<(IServiceProvider Owner, T Item)> registrations, IServiceProvider services) where T : class
	{
		T[] items;

		lock(registrations)
			items = registrations.Where(entry => entry.Owner is null || ReferenceEquals(entry.Owner, services)).Select(entry => entry.Item).ToArray();

		return services is null ? items : items.Concat(services.GetServices<T>()).Distinct<T>(ReferenceEqualityComparer.Instance).ToArray();
	}

	private static int FindRegistration<T>(List<(IServiceProvider Owner, T Item)> registrations, IServiceProvider owner, T item) where T : class =>
		registrations.FindIndex(entry => (entry.Owner is null || ReferenceEquals(entry.Owner, owner)) && ReferenceEquals(entry.Item, item));
	#endregion

	#region 初始化器
	[Zongsoft.Services.Service<Zongsoft.Services.IApplicationInitializer>]
	public sealed class Initializer : Zongsoft.Services.IApplicationInitializer, IDisposable
	{
		private IServiceProvider _owner;

		public void Initialize(Zongsoft.Services.IApplicationContext context)
		{
			ArgumentNullException.ThrowIfNull(context);
			_owner = context.Services;
			Volatile.Write(ref _services, _owner);
		}

		public void Dispose()
		{
			var owner = Interlocked.Exchange(ref _owner, null);
			if(owner is null)
				return;

			Interlocked.CompareExchange(ref _services, null, owner);
			Providers.RemoveOwned(owner);
			Converters.RemoveOwned(owner);
		}
	}
	#endregion
}
