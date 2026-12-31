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
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Microsoft.Extensions.Primitives;
using Microsoft.Extensions.Caching.Memory;

namespace Zongsoft.Caching;

public class MemoryCache : IDisposable
{
	#region 单例字段
	public static readonly MemoryCache Shared = new(MemoryCacheOptions.Immutable());
	#endregion

	#region 事件声明
	private EventHandler<CacheLimitedEventArgs> _limited;
	private EventHandler<CacheEvictedEventArgs> _evicted;

	public event EventHandler<CacheLimitedEventArgs> Limited
	{
		add => this.AddHandler(ref _limited, value);
		remove => this.RemoveHandler(ref _limited, value);
	}

	public event EventHandler<CacheEvictedEventArgs> Evicted
	{
		add => this.AddHandler(ref _evicted, value);
		remove => this.RemoveHandler(ref _evicted, value);
	}
	#endregion

	#region 成员字段
	private static readonly object _ScanKey_ = new();

	private readonly Lock _sync;
	private readonly MemoryCacheOptions _options;
	private Microsoft.Extensions.Caching.Memory.MemoryCache _cache;
	#endregion

	#region 构造函数
	public MemoryCache() : this(new()) { }
	public MemoryCache(TimeSpan frequency, int limit = 0) : this(new(frequency, limit)) { }
	public MemoryCache(MemoryCacheOptions options)
	{
		_sync = new();
		_options = options ?? new MemoryCacheOptions();
		_cache = new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()
		{
			ExpirationScanFrequency = _options.ScanFrequency,
		});
	}
	#endregion

	#region 公共属性
	public int Count => Volatile.Read(ref _cache)?.Count ?? 0;
	public MemoryCacheOptions Options => _options;

	#if NET9_0_OR_GREATER
	public IEnumerable<object> Keys => Volatile.Read(ref _cache)?.Keys ?? [];
	#endif
	#endregion

	#region 私有属性
	private Microsoft.Extensions.Caching.Memory.MemoryCache Cache => Volatile.Read(ref _cache) ?? throw new ObjectDisposedException(this.GetType().FullName);
	#endregion

	#region 存在方法
	public bool Contains(object key) => key is not null && this.Cache.TryGetValue(key, out _);
	#endregion

	#region 扫描方法
	internal void Scan()
	{
		try
		{
			//查询私有的缺失键以触发后台过期检查，不访问业务条目或延长其滑动有效期
			Volatile.Read(ref _cache)?.TryGetValue(_ScanKey_, out _);
		}
		catch(ObjectDisposedException) when(Volatile.Read(ref _cache) == null)
		{
			//取得底层缓存引用后，它可能已被另一线程释放，此时无需再触发扫描。
		}
	}
	#endregion

	#region 压缩方法
	/// <summary>清理缓存。</summary>
	/// <param name="percentage">指定的清理百分比，介于<c>0</c>至<c>1</c>之间的浮点数。</param>
	/// <remarks>因为缓存不会实时清理内存，因此会存在某些过期或依赖项失效的缓存项仍然贮存在缓存中，可调用该方法触发清理动作。</remarks>
	public void Compact(double percentage = 0) => this.Cache.Compact(percentage);
	#endregion

	#region 删除方法
	public void Clear()
	{
		lock(_sync)
			this.Cache.Clear();
	}

	public void Remove(object key)
	{
		lock(_sync)
			this.Cache.Remove(key);
	}

	/// <summary>移除指定键的缓存项并返回其值。</summary>
	/// <param name="key">指定的缓存键。</param>
	/// <param name="value">返回移除的缓存值，未移除时为 <c>null</c>。</param>
	/// <returns>移除成功返回 <c>true</c>，否则返回 <c>false</c>。</returns>
	/// <remarks>删除前按引用复核缓存值，同一引用或两个空值视为相同。该操作与后台过期、压缩之间不保证原子性。</remarks>
	public bool Remove(object key, out object value)
	{
		value = null;
		if(key == null || !this.Cache.TryGetValue(key, out var previous))
			return false;

		lock(_sync)
		{
			var cache = this.Cache;
			if(!cache.TryGetValue(key, out var current) || !ReferenceEquals(previous, current))
				return false;

			cache.Remove(key);
			value = current;
			return true;
		}
	}
	#endregion

	#region 获取方法
	public object GetValue(object key) => this.Cache.Get(key);
	public TValue GetValue<TValue>(object key) => this.Cache.Get<TValue>(key);

	public bool TryGetValue(object key, out object value) => this.Cache.TryGetValue(key, out value);
	public bool TryGetValue<TValue>(object key, out TValue value) => this.Cache.TryGetValue(key, out value);
	#endregion

	#region 获取设置
	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法将其返回的结果作为缓存项值进行缓存。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">当指定键的缓存项不存在时，构建缓存值的方法。</param>
	/// <returns>返回指定键的缓存值。</returns>
	/// <remarks>提示：当指定键对应的缓存项不存在，由于本方法<paramref name="factory"/>参数返回的结果并未包含过期时间，因此如果需要指定对应的过期时间或废除依赖，请调用同名方法的其他重载。</remarks>
	public TValue GetOrCreate<TValue>(object key, Func<TValue> factory) =>
		this.GetOrCreate<TValue>(key, _ => (factory == null ? default : factory(), CachePriority.Normal, null, default, null));

	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法并根据其结果设置新建缓存项的值及相关设置。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">
	///		当指定键的缓存项不存在时构建缓存项的方法，返回结果包括：
	///		<list type="bullet">
	///			<item>
	///				<term><c>Value</c></term>
	///				<description>缓存值。</description>
	///			</item>
	///			<item>
	///				<term><c>Expiration</c></term>
	///				<description>缓存项的过期时间（支持滑动过期和绝对过期）。</description>
	///			</item>
	///		</list>
	/// </param>
	/// <returns>返回指定键的缓存值。</returns>
	public TValue GetOrCreate<TValue>(object key, Func<object, (TValue Value, Expiration Expiration)> factory) => this.GetOrCreate<TValue>(key, k =>
	{
		(var value, var expiration) = factory(k);
		return (value, CachePriority.Normal, null, expiration, null);
	});

	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法并根据其结果设置新建缓存项的值及相关设置。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">
	///		当指定键的缓存项不存在时构建缓存项的方法，返回结果包括：
	///		<list type="bullet">
	///			<item>
	///				<term><c>Value</c></term>
	///				<description>缓存值。</description>
	///			</item>
	///			<item>
	///				<term><c>Priority</c></term>
	///				<description>缓存项的优先级别。</description>
	///			</item>
	///			<item>
	///				<term><c>Expiration</c></term>
	///				<description>缓存项的过期时间（支持滑动过期和绝对过期）。</description>
	///			</item>
	///		</list>
	/// </param>
	/// <returns>返回指定键的缓存值。</returns>
	public TValue GetOrCreate<TValue>(object key, Func<object, (TValue Value, CachePriority Priority, Expiration Expiration)> factory) => this.GetOrCreate<TValue>(key, k =>
	{
		(var value, var priority, var expiration) = factory(k);
		return (value, priority, null, expiration, null);
	});

	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法并根据其结果设置新建缓存项的值及相关设置。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">
	///		当指定键的缓存项不存在时构建缓存项的方法，返回结果包括：
	///		<list type="bullet">
	///			<item>
	///				<term><c>Value</c></term>
	///				<description>缓存值。</description>
	///			</item>
	///			<item>
	///				<term><c>Expiration</c></term>
	///				<description>缓存项的过期时间（支持滑动过期和绝对过期）。</description>
	///			</item>
	///			<item>
	///				<term><c>State</c></term>
	///				<description>缓存项 <see cref="Evicted"/> 废除事件的 <see cref="CacheEvictedEventArgs.State"/> 参数值。</description>
	///			</item>
	///		</list>
	/// </param>
	/// <returns>返回指定键的缓存值。</returns>
	public TValue GetOrCreate<TValue>(object key, Func<object, (TValue Value, Expiration Expiration, object State)> factory) => this.GetOrCreate<TValue>(key, k =>
	{
		(var value, var expiration, var state) = factory(k);
		return (value, CachePriority.Normal, null, expiration, state);
	});

	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法并根据其结果设置新建缓存项的值及相关设置。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">
	///		当指定键的缓存项不存在时构建缓存项的方法，返回结果包括：
	///		<list type="bullet">
	///			<item>
	///				<term><c>Value</c></term>
	///				<description>缓存值。</description>
	///			</item>
	///			<item>
	///				<term><c>Priority</c></term>
	///				<description>缓存项的优先级别。</description>
	///			</item>
	///			<item>
	///				<term><c>Expiration</c></term>
	///				<description>缓存项的过期时间（支持滑动过期和绝对过期）。</description>
	///			</item>
	///			<item>
	///				<term><c>State</c></term>
	///				<description>缓存项 <see cref="Evicted"/> 废除事件的 <see cref="CacheEvictedEventArgs.State"/> 参数值。</description>
	///			</item>
	///		</list>
	/// </param>
	/// <returns>返回指定键的缓存值。</returns>
	public TValue GetOrCreate<TValue>(object key, Func<object, (TValue Value, CachePriority Priority, Expiration Expiration, object State)> factory) => this.GetOrCreate<TValue>(key, k =>
	{
		(var value, var priority, var expiration, var state) = factory(k);
		return (value, priority, null, expiration, state);
	});

	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法并根据其结果设置新建缓存项的值及相关设置。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">
	///		当指定键的缓存项不存在时构建缓存项的方法，返回结果包括：
	///		<list type="bullet">
	///			<item>
	///				<term><c>Value</c></term>
	///				<description>缓存值。</description>
	///			</item>
	///			<item>
	///				<term><c>Dependency</c></term>
	///				<description>缓存项的废除依赖。</description>
	///			</item>
	///		</list>
	/// </param>
	/// <returns>返回指定键的缓存值。</returns>
	public TValue GetOrCreate<TValue>(object key, Func<object, (TValue Value, IChangeToken Dependency)> factory) => this.GetOrCreate<TValue>(key, k =>
	{
		(var value, var dependency) = factory(k);
		return (value, CachePriority.Normal, dependency, default, null);
	});

	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法并根据其结果设置新建缓存项的值及相关设置。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">
	///		当指定键的缓存项不存在时构建缓存项的方法，返回结果包括：
	///		<list type="bullet">
	///			<item>
	///				<term><c>Value</c></term>
	///				<description>缓存值。</description>
	///			</item>
	///			<item>
	///				<term><c>Priority</c></term>
	///				<description>缓存项的优先级别。</description>
	///			</item>
	///			<item>
	///				<term><c>Dependency</c></term>
	///				<description>缓存项的废除依赖。</description>
	///			</item>
	///		</list>
	/// </param>
	/// <returns>返回指定键的缓存值。</returns>
	public TValue GetOrCreate<TValue>(object key, Func<object, (TValue Value, CachePriority Priority, IChangeToken Dependency)> factory) => this.GetOrCreate<TValue>(key, k =>
	{
		(var value, var priority, var dependency) = factory(k);
		return (value, priority, dependency, default, null);
	});

	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法并根据其结果设置新建缓存项的值及相关设置。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">
	///		当指定键的缓存项不存在时构建缓存项的方法，返回结果包括：
	///		<list type="bullet">
	///			<item>
	///				<term><c>Value</c></term>
	///				<description>缓存值。</description>
	///			</item>
	///			<item>
	///				<term><c>Dependency</c></term>
	///				<description>缓存项的废除依赖。</description>
	///			</item>
	///			<item>
	///				<term><c>State</c></term>
	///				<description>缓存项 <see cref="Evicted"/> 废除事件的 <see cref="CacheEvictedEventArgs.State"/> 参数值。</description>
	///			</item>
	///		</list>
	/// </param>
	/// <returns>返回指定键的缓存值。</returns>
	public TValue GetOrCreate<TValue>(object key, Func<object, (TValue Value, IChangeToken Dependency, object State)> factory) => this.GetOrCreate<TValue>(key, k =>
	{
		(var value, var dependency, var state) = factory(k);
		return (value, CachePriority.Normal, dependency, default, state);
	});

	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法并根据其结果设置新建缓存项的值及相关设置。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">
	///		当指定键的缓存项不存在时构建缓存项的方法，返回结果包括：
	///		<list type="bullet">
	///			<item>
	///				<term><c>Value</c></term>
	///				<description>缓存值。</description>
	///			</item>
	///			<item>
	///				<term><c>Priority</c></term>
	///				<description>缓存项的优先级别。</description>
	///			</item>
	///			<item>
	///				<term><c>Dependency</c></term>
	///				<description>缓存项的废除依赖。</description>
	///			</item>
	///			<item>
	///				<term><c>State</c></term>
	///				<description>缓存项 <see cref="Evicted"/> 废除事件的 <see cref="CacheEvictedEventArgs.State"/> 参数值。</description>
	///			</item>
	///		</list>
	/// </param>
	/// <returns>返回指定键的缓存值。</returns>
	public TValue GetOrCreate<TValue>(object key, Func<object, (TValue Value, CachePriority Priority, IChangeToken Dependency, object State)> factory) => this.GetOrCreate<TValue>(key, k =>
	{
		(var value, var priority, var dependency, var state) = factory(k);
		return (value, priority, dependency, default, state);
	});

	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法并根据其结果设置新建缓存项的值及相关设置。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">
	///		当指定键的缓存项不存在时构建缓存项的方法，返回结果包括：
	///		<list type="bullet">
	///			<item>
	///				<term><c>Value</c></term>
	///				<description>缓存值。</description>
	///			</item>
	///			<item>
	///				<term><c>Dependency</c></term>
	///				<description>缓存项的废除依赖。</description>
	///			</item>
	///			<item>
	///				<term><c>Expiration</c></term>
	///				<description>缓存项的过期时间（支持滑动过期和绝对过期）。</description>
	///			</item>
	///		</list>
	/// </param>
	/// <returns>返回指定键的缓存值。</returns>
	public TValue GetOrCreate<TValue>(object key, Func<object, (TValue Value, IChangeToken Dependency, Expiration Expiration)> factory) => this.GetOrCreate<TValue>(key, k =>
	{
		(var value, var dependency, var expiration) = factory(k);
		return (value, CachePriority.Normal, dependency, expiration, null);
	});

	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法并根据其结果设置新建缓存项的值及相关设置。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">
	///		当指定键的缓存项不存在时构建缓存项的方法，返回结果包括：
	///		<list type="bullet">
	///			<item>
	///				<term><c>Value</c></term>
	///				<description>缓存值。</description>
	///			</item>
	///			<item>
	///				<term><c>Priority</c></term>
	///				<description>缓存项的优先级别。</description>
	///			</item>
	///			<item>
	///				<term><c>Dependency</c></term>
	///				<description>缓存项的废除依赖。</description>
	///			</item>
	///			<item>
	///				<term><c>Expiration</c></term>
	///				<description>缓存项的过期时间（支持滑动过期和绝对过期）。</description>
	///			</item>
	///		</list>
	/// </param>
	/// <returns>返回指定键的缓存值。</returns>
	public TValue GetOrCreate<TValue>(object key, Func<object, (TValue Value, CachePriority Priority, IChangeToken Dependency, Expiration Expiration)> factory) => this.GetOrCreate<TValue>(key, k =>
	{
		(var value, var priority, var dependency, var expiration) = factory(k);
		return (value, priority, dependency, expiration, null);
	});

	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法并根据其结果设置新建缓存项的值及相关设置。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">
	///		当指定键的缓存项不存在时构建缓存项的方法，返回结果包括：
	///		<list type="bullet">
	///			<item>
	///				<term><c>Value</c></term>
	///				<description>缓存值。</description>
	///			</item>
	///			<item>
	///				<term><c>Dependency</c></term>
	///				<description>缓存项的废除依赖。</description>
	///			</item>
	///			<item>
	///				<term><c>Expiration</c></term>
	///				<description>缓存项的过期时间（支持滑动过期和绝对过期）。</description>
	///			</item>
	///			<item>
	///				<term><c>State</c></term>
	///				<description>缓存项 <see cref="Evicted"/> 废除事件的 <see cref="CacheEvictedEventArgs.State"/> 参数值。</description>
	///			</item>
	///		</list>
	/// </param>
	/// <returns>返回指定键的缓存值。</returns>
	public TValue GetOrCreate<TValue>(object key, Func<object, (TValue Value, IChangeToken Dependency, Expiration Expiration, object State)> factory) => this.GetOrCreate<TValue>(key, k =>
	{
		(var value, var dependency, var expiration, var state) = factory(k);
		return (value, CachePriority.Normal, dependency, expiration, state);
	});

	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法并根据其结果设置新建缓存项的值及相关设置。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">
	///		当指定键的缓存项不存在时构建缓存项的方法，返回结果包括：
	///		<list type="bullet">
	///			<item>
	///				<term><c>Value</c></term>
	///				<description>缓存值。</description>
	///			</item>
	///			<item>
	///				<term><c>Priority</c></term>
	///				<description>缓存项的优先级别。</description>
	///			</item>
	///			<item>
	///				<term><c>Dependency</c></term>
	///				<description>缓存项的废除依赖。</description>
	///			</item>
	///			<item>
	///				<term><c>Expiration</c></term>
	///				<description>缓存项的过期时间（支持滑动过期和绝对过期）。</description>
	///			</item>
	///			<item>
	///				<term><c>State</c></term>
	///				<description>缓存项 <see cref="Evicted"/> 废除事件的 <see cref="CacheEvictedEventArgs.State"/> 参数值。</description>
	///			</item>
	///		</list>
	/// </param>
	/// <returns>返回指定键的缓存值。</returns>
	public TValue GetOrCreate<TValue>(object key, Func<object, (TValue Value, CachePriority Priority, IChangeToken Dependency, Expiration Expiration, object State)> factory)
	{
		if(!this.Cache.TryGetValue(key, out var result))
		{
			(var value, var priority, var dependency, var expiration, var state) = factory(key);
			result = value;
			this.CreateEntry(key, result, priority, dependency, expiration, state);
		}

		this.CheckLimit();
		return (TValue)result;
	}

	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法将其返回的结果作为缓存项值进行缓存。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">当指定键的缓存项不存在时，构建缓存值的异步方法。</param>
	/// <returns>返回指定键的缓存值的异步任务。</returns>
	/// <remarks>提示：当指定键对应的缓存项不存在，由于本方法<paramref name="factory"/>参数返回的结果并未包含过期时间，因此如果需要指定对应的过期时间或废除依赖，请调用同名方法的其他重载。</remarks>
	public ValueTask<TValue> GetOrCreateAsync<TValue>(object key, Func<Task<TValue>> factory) => this.GetOrCreateAsync<TValue>(key, _ => (factory == null ? default : factory(), CachePriority.Normal, null, default, null));

	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法并根据其结果设置新建缓存项的值及相关设置。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">
	///		当指定键的缓存项不存在时构建缓存项的异步方法，返回结果包括：
	///		<list type="bullet">
	///			<item>
	///				<term><c>Value</c></term>
	///				<description>缓存值的异步任务。</description>
	///			</item>
	///			<item>
	///				<term><c>Expiration</c></term>
	///				<description>缓存项的过期时间（支持滑动过期和绝对过期）。</description>
	///			</item>
	///		</list>
	/// </param>
	/// <returns>返回指定键的缓存值的异步任务。</returns>
	public ValueTask<TValue> GetOrCreateAsync<TValue>(object key, Func<object, (Task<TValue> Value, Expiration Expiration)> factory) => this.GetOrCreateAsync<TValue>(key, k =>
	{
		(var value, var expiration) = factory(k);
		return (value, CachePriority.Normal, null, expiration, null);
	});

	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法并根据其结果设置新建缓存项的值及相关设置。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">
	///		当指定键的缓存项不存在时构建缓存项的异步方法，返回结果包括：
	///		<list type="bullet">
	///			<item>
	///				<term><c>Value</c></term>
	///				<description>缓存值的异步任务。</description>
	///			</item>
	///			<item>
	///				<term><c>Priority</c></term>
	///				<description>缓存项的优先级别。</description>
	///			</item>
	///			<item>
	///				<term><c>Expiration</c></term>
	///				<description>缓存项的过期时间（支持滑动过期和绝对过期）。</description>
	///			</item>
	///		</list>
	/// </param>
	/// <returns>返回指定键的缓存值的异步任务。</returns>
	public ValueTask<TValue> GetOrCreateAsync<TValue>(object key, Func<object, (Task<TValue> Value, CachePriority Priority, Expiration Expiration)> factory) => this.GetOrCreateAsync<TValue>(key, k =>
	{
		(var value, var priority, var expiration) = factory(k);
		return (value, priority, null, expiration, null);
	});

	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法并根据其结果设置新建缓存项的值及相关设置。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">
	///		当指定键的缓存项不存在时构建缓存项的异步方法，返回结果包括：
	///		<list type="bullet">
	///			<item>
	///				<term><c>Value</c></term>
	///				<description>缓存值的异步任务。</description>
	///			</item>
	///			<item>
	///				<term><c>Expiration</c></term>
	///				<description>缓存项的过期时间（支持滑动过期和绝对过期）。</description>
	///			</item>
	///			<item>
	///				<term><c>State</c></term>
	///				<description>缓存项 <see cref="Evicted"/> 废除事件的 <see cref="CacheEvictedEventArgs.State"/> 参数值。</description>
	///			</item>
	///		</list>
	/// </param>
	/// <returns>返回指定键的缓存值的异步任务。</returns>
	public ValueTask<TValue> GetOrCreateAsync<TValue>(object key, Func<object, (Task<TValue> Value, Expiration Expiration, object State)> factory) => this.GetOrCreateAsync<TValue>(key, k =>
	{
		(var value, var expiration, var state) = factory(k);
		return (value, CachePriority.Normal, null, expiration, state);
	});

	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法并根据其结果设置新建缓存项的值及相关设置。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">
	///		当指定键的缓存项不存在时构建缓存项的异步方法，返回结果包括：
	///		<list type="bullet">
	///			<item>
	///				<term><c>Value</c></term>
	///				<description>缓存值的异步任务。</description>
	///			</item>
	///			<item>
	///				<term><c>Priority</c></term>
	///				<description>缓存项的优先级别。</description>
	///			</item>
	///			<item>
	///				<term><c>Expiration</c></term>
	///				<description>缓存项的过期时间（支持滑动过期和绝对过期）。</description>
	///			</item>
	///			<item>
	///				<term><c>State</c></term>
	///				<description>缓存项 <see cref="Evicted"/> 废除事件的 <see cref="CacheEvictedEventArgs.State"/> 参数值。</description>
	///			</item>
	///		</list>
	/// </param>
	/// <returns>返回指定键的缓存值的异步任务。</returns>
	public ValueTask<TValue> GetOrCreateAsync<TValue>(object key, Func<object, (Task<TValue> Value, CachePriority Priority, Expiration Expiration, object State)> factory) => this.GetOrCreateAsync<TValue>(key, k =>
	{
		(var value, var priority, var expiration, var state) = factory(k);
		return (value, priority, null, expiration, state);
	});

	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法并根据其结果设置新建缓存项的值及相关设置。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">
	///		当指定键的缓存项不存在时构建缓存项的异步方法，返回结果包括：
	///		<list type="bullet">
	///			<item>
	///				<term><c>Value</c></term>
	///				<description>缓存值的异步任务。</description>
	///			</item>
	///			<item>
	///				<term><c>Dependency</c></term>
	///				<description>缓存项的废除依赖。</description>
	///			</item>
	///		</list>
	/// </param>
	/// <returns>返回指定键的缓存值的异步任务。</returns>
	public ValueTask<TValue> GetOrCreateAsync<TValue>(object key, Func<object, (Task<TValue> Value, IChangeToken Dependency)> factory) => this.GetOrCreateAsync<TValue>(key, k =>
	{
		(var value, var dependency) = factory(k);
		return (value, CachePriority.Normal, dependency, default, null);
	});

	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法并根据其结果设置新建缓存项的值及相关设置。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">
	///		当指定键的缓存项不存在时构建缓存项的异步方法，返回结果包括：
	///		<list type="bullet">
	///			<item>
	///				<term><c>Value</c></term>
	///				<description>缓存值的异步任务。</description>
	///			</item>
	///			<item>
	///				<term><c>Priority</c></term>
	///				<description>缓存项的优先级别。</description>
	///			</item>
	///			<item>
	///				<term><c>Dependency</c></term>
	///				<description>缓存项的废除依赖。</description>
	///			</item>
	///		</list>
	/// </param>
	/// <returns>返回指定键的缓存值的异步任务。</returns>
	public ValueTask<TValue> GetOrCreateAsync<TValue>(object key, Func<object, (Task<TValue> Value, CachePriority Priority, IChangeToken Dependency)> factory) => this.GetOrCreateAsync<TValue>(key, k =>
	{
		(var value, var priority, var dependency) = factory(k);
		return (value, priority, dependency, default, null);
	});

	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法并根据其结果设置新建缓存项的值及相关设置。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">
	///		当指定键的缓存项不存在时构建缓存项的异步方法，返回结果包括：
	///		<list type="bullet">
	///			<item>
	///				<term><c>Value</c></term>
	///				<description>缓存值的异步任务。</description>
	///			</item>
	///			<item>
	///				<term><c>Dependency</c></term>
	///				<description>缓存项的废除依赖。</description>
	///			</item>
	///			<item>
	///				<term><c>State</c></term>
	///				<description>缓存项 <see cref="Evicted"/> 废除事件的 <see cref="CacheEvictedEventArgs.State"/> 参数值。</description>
	///			</item>
	///		</list>
	/// </param>
	/// <returns>返回指定键的缓存值的异步任务。</returns>
	public ValueTask<TValue> GetOrCreateAsync<TValue>(object key, Func<object, (Task<TValue> Value, IChangeToken Dependency, object State)> factory) => this.GetOrCreateAsync<TValue>(key, k =>
	{
		(var value, var dependency, var state) = factory(k);
		return (value, CachePriority.Normal, dependency, default, state);
	});

	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法并根据其结果设置新建缓存项的值及相关设置。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">
	///		当指定键的缓存项不存在时构建缓存项的异步方法，返回结果包括：
	///		<list type="bullet">
	///			<item>
	///				<term><c>Value</c></term>
	///				<description>缓存值的异步任务。</description>
	///			</item>
	///			<item>
	///				<term><c>Priority</c></term>
	///				<description>缓存项的优先级别。</description>
	///			</item>
	///			<item>
	///				<term><c>Dependency</c></term>
	///				<description>缓存项的废除依赖。</description>
	///			</item>
	///			<item>
	///				<term><c>State</c></term>
	///				<description>缓存项 <see cref="Evicted"/> 废除事件的 <see cref="CacheEvictedEventArgs.State"/> 参数值。</description>
	///			</item>
	///		</list>
	/// </param>
	/// <returns>返回指定键的缓存值的异步任务。</returns>
	public ValueTask<TValue> GetOrCreateAsync<TValue>(object key, Func<object, (Task<TValue> Value, CachePriority Priority, IChangeToken Dependency, object State)> factory) => this.GetOrCreateAsync<TValue>(key, k =>
	{
		(var value, var priority, var dependency, var state) = factory(k);
		return (value, priority, dependency, default, state);
	});

	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法并根据其结果设置新建缓存项的值及相关设置。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">
	///		当指定键的缓存项不存在时构建缓存项的异步方法，返回结果包括：
	///		<list type="bullet">
	///			<item>
	///				<term><c>Value</c></term>
	///				<description>缓存值的异步任务。</description>
	///			</item>
	///			<item>
	///				<term><c>Dependency</c></term>
	///				<description>缓存项的废除依赖。</description>
	///			</item>
	///			<item>
	///				<term><c>Expiration</c></term>
	///				<description>缓存项的过期时间（支持滑动过期和绝对过期）。</description>
	///			</item>
	///		</list>
	/// </param>
	/// <returns>返回指定键的缓存值的异步任务。</returns>
	public ValueTask<TValue> GetOrCreateAsync<TValue>(object key, Func<object, (Task<TValue> Value, IChangeToken Dependency, Expiration Expiration)> factory) => this.GetOrCreateAsync<TValue>(key, k =>
	{
		(var value, var dependency, var expiration) = factory(k);
		return (value, CachePriority.Normal, dependency, expiration, null);
	});

	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法并根据其结果设置新建缓存项的值及相关设置。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">
	///		当指定键的缓存项不存在时构建缓存项的异步方法，返回结果包括：
	///		<list type="bullet">
	///			<item>
	///				<term><c>Value</c></term>
	///				<description>缓存值的异步任务。</description>
	///			</item>
	///			<item>
	///				<term><c>Priority</c></term>
	///				<description>缓存项的优先级别。</description>
	///			</item>
	///			<item>
	///				<term><c>Dependency</c></term>
	///				<description>缓存项的废除依赖。</description>
	///			</item>
	///			<item>
	///				<term><c>Expiration</c></term>
	///				<description>缓存项的过期时间（支持滑动过期和绝对过期）。</description>
	///			</item>
	///		</list>
	/// </param>
	/// <returns>返回指定键的缓存值的异步任务。</returns>
	public ValueTask<TValue> GetOrCreateAsync<TValue>(object key, Func<object, (Task<TValue> Value, CachePriority Priority, IChangeToken Dependency, Expiration Expiration)> factory) => this.GetOrCreateAsync<TValue>(key, k =>
	{
		(var value, var priority, var dependency, var expiration) = factory(k);
		return (value, priority, dependency, expiration, null);
	});

	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法并根据其结果设置新建缓存项的值及相关设置。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">
	///		当指定键的缓存项不存在时构建缓存项的异步方法，返回结果包括：
	///		<list type="bullet">
	///			<item>
	///				<term><c>Value</c></term>
	///				<description>缓存值的异步任务。</description>
	///			</item>
	///			<item>
	///				<term><c>Dependency</c></term>
	///				<description>缓存项的废除依赖。</description>
	///			</item>
	///			<item>
	///				<term><c>Expiration</c></term>
	///				<description>缓存项的过期时间（支持滑动过期和绝对过期）。</description>
	///			</item>
	///			<item>
	///				<term><c>State</c></term>
	///				<description>缓存项 <see cref="Evicted"/> 废除事件的 <see cref="CacheEvictedEventArgs.State"/> 参数值。</description>
	///			</item>
	///		</list>
	/// </param>
	/// <returns>返回指定键的缓存值的异步任务。</returns>
	public ValueTask<TValue> GetOrCreateAsync<TValue>(object key, Func<object, (Task<TValue> Value, IChangeToken Dependency, Expiration Expiration, object State)> factory) => this.GetOrCreateAsync<TValue>(key, k =>
	{
		(var value, var dependency, var expiration, var state) = factory(k);
		return (value, CachePriority.Normal, dependency, expiration, state);
	});

	/// <summary>获取指定键对应的缓存项，如果指定键的缓存项不存在则调用<paramref name="factory"/>参数的构建方法并根据其结果设置新建缓存项的值及相关设置。</summary>
	/// <typeparam name="TValue">泛型参数，表示缓存值的类型。</typeparam>
	/// <param name="key">指定的缓存项的键。</param>
	/// <param name="factory">
	///		当指定键的缓存项不存在时构建缓存项的异步方法，返回结果包括：
	///		<list type="bullet">
	///			<item>
	///				<term><c>Value</c></term>
	///				<description>缓存值的异步任务。</description>
	///			</item>
	///			<item>
	///				<term><c>Priority</c></term>
	///				<description>缓存项的优先级别。</description>
	///			</item>
	///			<item>
	///				<term><c>Dependency</c></term>
	///				<description>缓存项的废除依赖。</description>
	///			</item>
	///			<item>
	///				<term><c>Expiration</c></term>
	///				<description>缓存项的过期时间（支持滑动过期和绝对过期）。</description>
	///			</item>
	///			<item>
	///				<term><c>State</c></term>
	///				<description>缓存项 <see cref="Evicted"/> 废除事件的 <see cref="CacheEvictedEventArgs.State"/> 参数值。</description>
	///			</item>
	///		</list>
	/// </param>
	/// <returns>返回指定键的缓存值的异步任务。</returns>
	public async ValueTask<TValue> GetOrCreateAsync<TValue>(object key, Func<object, (Task<TValue> Value, CachePriority Priority, IChangeToken Dependency, Expiration Expiration, object State)> factory)
	{
		if(!this.Cache.TryGetValue(key, out var result))
		{
			(var value, var priority, var dependency, var expiration, var state) = factory(key);
			result = await value.ConfigureAwait(false);
			this.CreateEntry(key, result, priority, dependency, expiration, state);
		}

		this.CheckLimit();
		return (TValue)result;
	}
	#endregion

	#region 设置方法
	public void SetValue<TValue>(object key, TValue value, object state = null) => this.SetValue(key, value, CachePriority.Normal, state);
	public void SetValue<TValue>(object key, TValue value, CachePriority priority, object state = null) => this.SetEntry(key, value, priority, null, null, state);

	public void SetValue<TValue>(object key, TValue value, Expiration expiration, object state = null) => this.SetValue(key, value, CachePriority.Normal, expiration, state);
	public void SetValue<TValue>(object key, TValue value, CachePriority priority, Expiration expiration, object state = null) => this.SetEntry(key, value, priority, null, expiration, state);

	public void SetValue<TValue>(object key, TValue value, IChangeToken dependency, object state = null) => this.SetValue(key, value, CachePriority.Normal, dependency, state);
	public void SetValue<TValue>(object key, TValue value, CachePriority priority, IChangeToken dependency, object state = null) => this.SetValue(key, value, priority, dependency, default, state);

	public void SetValue<TValue>(object key, TValue value, IChangeToken dependency, Expiration expiration, object state = null) => this.SetValue(key, value, CachePriority.Normal, dependency, expiration, state);
	public void SetValue<TValue>(object key, TValue value, CachePriority priority, IChangeToken dependency, Expiration expiration, object state = null) => this.SetEntry(key, value, priority, dependency, expiration, state);
	#endregion

	#region 事件触发
	private void AddHandler<TArgs>(ref EventHandler<TArgs> handlers, EventHandler<TArgs> handler)
	{
		lock(_sync)
		{
			ObjectDisposedException.ThrowIf(_cache == null, this);
			handlers += handler;
		}
	}

	private void RemoveHandler<TArgs>(ref EventHandler<TArgs> handlers, EventHandler<TArgs> handler)
	{
		lock(_sync)
			handlers -= handler;
	}

	protected virtual void OnLimited(CacheLimitedEventArgs args) => Volatile.Read(ref _limited)?.Invoke(this, args);
	protected virtual void OnEvicted(CacheEvictedEventArgs args) => Volatile.Read(ref _evicted)?.Invoke(this, args);
	private void OnEvicted(object key, object value, EvictionReason reason, object state)
	{
		if(Volatile.Read(ref _cache) != null)
			this.OnEvicted(new CacheEvictedEventArgs(key, value, GetReason(reason), state));
	}
	#endregion

	#region 私有方法
	private void SetEntry(object key, object value, CachePriority priority, IChangeToken dependency, Expiration? expiration, object state)
	{
		ObjectDisposedException.ThrowIf(Volatile.Read(ref _cache) == null, this);
		ArgumentNullException.ThrowIfNull(key);

		//超限事件允许清空缓存，通知完成后再提交本项
		try
		{
			this.CheckLimit(1);
		}
		finally
		{
			this.CreateEntry(key, value, priority, dependency, expiration, state);
		}
	}

	private void CreateEntry(object key, object value, CachePriority priority, IChangeToken dependency, Expiration? expiration, object state)
	{
		lock(_sync)
		{
			//工厂或超限事件可能已释放缓存
			if(_cache == null)
				return;

			using var entry = _cache.CreateEntry(key);
			entry.Priority = GetPriority(priority);

			if(expiration is { } expiry)
			{
				if(expiry.IsSliding(out var sliding))
					entry.SlidingExpiration = sliding;
				if(expiry.IsAbsolute(out var absolute))
					entry.AbsoluteExpiration = absolute;
			}

			if(dependency != null)
			{
				var change = new Dependency(this, dependency);
				entry.AddExpirationToken(change);
				entry.RegisterPostEvictionCallback(change.OnEvicted, state);
			}
			else if(expiration == null ? state != null : expiration.Value.HasValue)
				entry.RegisterPostEvictionCallback(this.OnEvicted, state);

			entry.Value = value;
		}
	}

	private void CheckLimit(int pending = 0)
	{
		if(!_options.HasLimit(out var limit) || Volatile.Read(ref _cache) is not { } cache)
			return;

		var count = cache.Count + pending;
		if(count > limit)
			this.OnLimited(new CacheLimitedEventArgs(count - limit, count));
	}

	[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
	private static CacheItemPriority GetPriority(CachePriority priority) => priority switch
	{
		CachePriority.Normal => CacheItemPriority.Normal,
		CachePriority.Low => CacheItemPriority.Low,
		CachePriority.High => CacheItemPriority.High,
		CachePriority.NeverRemove => CacheItemPriority.NeverRemove,
		_ => CacheItemPriority.Normal,
	};

	[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
	private static CacheEvictedReason GetReason(EvictionReason reason) => reason switch
	{
		EvictionReason.Removed => CacheEvictedReason.Removed,
		EvictionReason.Expired => CacheEvictedReason.Expired,
		EvictionReason.Capacity => CacheEvictedReason.Overfull,
		EvictionReason.Replaced => CacheEvictedReason.Replaced,
		EvictionReason.TokenExpired => CacheEvictedReason.Depended,
		_ => CacheEvictedReason.None,
	};
	#endregion

	#region 处置方法
	public void Dispose()
	{
		//确保单例的共享内存缓存实例不能被释放
		if(object.ReferenceEquals(this, Shared))
			return;

		this.Dispose(true);
		GC.SuppressFinalize(this);
	}

	protected virtual void Dispose(bool disposing)
	{
		Microsoft.Extensions.Caching.Memory.MemoryCache cache;

		lock(_sync)
		{
			cache = _cache;
			if(cache == null)
				return;

			_limited = null;
			_evicted = null;
			Volatile.Write(ref _cache, null);
		}

		//底层缓存仅在移除条目时注销变更回调
		using(cache)
			cache.Clear();
	}
	#endregion

	#region 嵌套子类
	private sealed class Dependency(MemoryCache owner, IChangeToken token) : IChangeToken, IDisposable
	{
		//空值表示尚未登记，当前实例表示已释放
		private IDisposable _registration;

		public bool HasChanged => token.HasChanged;
		public bool ActiveChangeCallbacks => token.ActiveChangeCallbacks;

		public IDisposable RegisterChangeCallback(Action<object> callback, object state)
		{
			var registration = token.RegisterChangeCallback(callback, state);

			//条目可能在底层缓存挂接令牌之前已被逐出
			if(Interlocked.CompareExchange(ref _registration, registration, null) != null)
				Release(registration);

			return this;
		}

		public void Dispose()
		{
			var registration = Interlocked.Exchange(ref _registration, this);
			if(!ReferenceEquals(registration, this))
				Release(registration);
		}

		public void OnEvicted(object key, object value, EvictionReason reason, object state)
		{
			this.Dispose();
			owner.OnEvicted(key, value, reason, state);
		}

		private static void Release(IDisposable registration)
		{
			try
			{
				registration?.Dispose();
			}
			catch(Exception error)
			{
				try
				{
					System.Diagnostics.Trace.TraceError(error.ToString());
				}
				catch { } //诊断监听器不能中断其他条目的清理
			}
		}
	}
	#endregion

	#region 嵌套结构
	public readonly struct Expiration : IEquatable<Expiration>
	{
		#region 私有字段
		private readonly TimeSpan _sliding;
		private readonly DateTimeOffset _absolute;
		#endregion

		#region 构造函数
		public Expiration(TimeSpan value) : this(value, DateTimeOffset.MinValue) { }
		public Expiration(DateTimeOffset value) : this(value, TimeSpan.Zero) { }

		public Expiration(TimeSpan sliding, DateTimeOffset absolute)
		{
			_sliding = sliding;
			_absolute = absolute;
		}

		public Expiration(DateTimeOffset absolute, TimeSpan sliding)
		{
			_sliding = sliding;
			_absolute = absolute;
		}
		#endregion

		#region 公共属性
		public bool IsEmpty => _sliding <= TimeSpan.Zero && _absolute <= DateTimeOffset.MinValue;
		public bool HasValue => _sliding > TimeSpan.Zero || _absolute > DateTimeOffset.MinValue;
		#endregion

		#region 公共方法
		public bool IsSliding(out TimeSpan value)
		{
			value = _sliding;
			return value > TimeSpan.Zero;
		}

		public bool IsAbsolute(out DateTimeOffset value)
		{
			value = _absolute;
			return _absolute > DateTimeOffset.MinValue;
		}
		#endregion

		#region 重写方法
		public bool Equals(Expiration other) => this._sliding == other._sliding && this._absolute == other._absolute;
		public override bool Equals(object obj) => obj is Expiration other && this.Equals(other);
		public override int GetHashCode() => HashCode.Combine(_sliding, _absolute);
		public override string ToString()
		{
			if(_sliding > TimeSpan.Zero)
			{
				if(_absolute > DateTimeOffset.MinValue)
					return $"Sliding: {_sliding}; Absolute: {_absolute}";
				else
					return $"Sliding: {_sliding}";
			}

			return _absolute > DateTimeOffset.MinValue ? $"Absolute: {_absolute}" : string.Empty;
		}
		#endregion

		#region 符号重写
		public static bool operator ==(Expiration left, Expiration right) => left.Equals(right);
		public static bool operator !=(Expiration left, Expiration right) => !(left == right);

		public static implicit operator Expiration(TimeSpan value) => new(value);
		public static implicit operator Expiration(DateTime value) => new(value);
		public static implicit operator Expiration(DateTimeOffset value) => new(value);
		public static implicit operator Expiration(ValueTuple<TimeSpan, DateTime> value) => new(value.Item1, value.Item2);
		public static implicit operator Expiration(ValueTuple<TimeSpan, DateTimeOffset> value) => new(value.Item1, value.Item2);
		public static implicit operator Expiration(ValueTuple<DateTime, TimeSpan> value) => new(value.Item1, value.Item2);
		public static implicit operator Expiration(ValueTuple<DateTimeOffset, TimeSpan> value) => new(value.Item1, value.Item2);
		#endregion
	}
	#endregion
}
