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
using System.Threading;
using System.Collections.Generic;

using Microsoft.Extensions.Primitives;
using Microsoft.Extensions.Configuration;

using Zongsoft.Data;
using Zongsoft.Reflection;

namespace Zongsoft.Configuration.Models;

/// <summary>将模型记录投影为可替换的配置快照。</summary>
public class ModelConfigurationProvider<TModel> : IConfigurationProvider
{
	#region 成员字段
	private readonly ModelConfigurationSource<TModel> _source;
	private readonly object _sync = new();
	private Dictionary<string, string> _data;
	private ConfigurationReloadToken _reloadToken = new();
	#endregion

	#region 构造函数
	/// <summary>根据配置源创建提供程序。</summary>
	/// <param name="source">初始模型记录和映射。</param>
	public ModelConfigurationProvider(ModelConfigurationSource<TModel> source)
	{
		_source = source ?? throw new ArgumentNullException(nameof(source));
		_data = this.CreateSnapshot(source.Models);
	}
	#endregion

	#region 公共方法
	/// <summary>从当前快照读取配置值。</summary>
	/// <param name="key">配置键。</param>
	/// <param name="value">找到的配置值。</param>
	/// <returns>快照包含该键时为真。</returns>
	public virtual bool TryGet(string key, out string value) =>
		Volatile.Read(ref _data).TryGetValue(ConfigurationUtility.GetConfigurationPath(key), out value);

	/// <summary>修改内存快照中的配置值。</summary>
	/// <param name="key">配置键。</param>
	/// <param name="value">要写入内存的值。</param>
	public virtual void Set(string key, string value)
	{
		key = ConfigurationUtility.GetConfigurationPath(key);

		lock(_sync)
		{
			if(_data.TryGetValue(key, out var current) && current == value)
				return;

			var data = new Dictionary<string, string>(_data, StringComparer.OrdinalIgnoreCase) { [key] = value };
			Volatile.Write(ref _data, data);
		}

		this.OnReload();
	}

	/// <summary>发布完整的模型快照。省略原有键可恢复低优先级来源的值。</summary>
	/// <param name="models">已经读取完成的模型记录。</param>
	public void Replace(IEnumerable<TModel> models)
	{
		ArgumentNullException.ThrowIfNull(models);

		var data = this.CreateSnapshot(models);

		lock(_sync)
		{
			if(data.Count == _data.Count && data.All(entry => _data.TryGetValue(entry.Key, out var value) && value == entry.Value))
				return;

			Volatile.Write(ref _data, data);
		}

		this.OnReload();
	}

	/// <inheritdoc />
	public virtual void Load() { }

	/// <summary>获取指定配置节点的直接子键。</summary>
	/// <param name="earlierKeys">已读取的其他提供程序的子键。</param>
	/// <param name="parentPath">父节点路径，为空时读取根节点。</param>
	/// <returns>合并后按配置键顺序排列的子键。</returns>
	public virtual IEnumerable<string> GetChildKeys(IEnumerable<string> earlierKeys, string parentPath)
	{
		var prefix = parentPath == null ? string.Empty : parentPath + ConfigurationPath.KeyDelimiter;

		return Volatile.Read(ref _data)
			.Where(entry => entry.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
			.Select(entry => Segment(entry.Key, prefix.Length))
			.Concat(earlierKeys)
			.OrderBy(key => key, ConfigurationKeyComparer.Instance);
	}

	/// <summary>获取当前快照的重载通知令牌。</summary>
	/// <returns>下一次快照变更时激发的令牌。</returns>
	public IChangeToken GetReloadToken() => Volatile.Read(ref _reloadToken);
	#endregion

	#region 保护方法
	protected void OnReload() => Interlocked.Exchange(ref _reloadToken, new ConfigurationReloadToken()).OnReload();
	#endregion

	#region 私有方法
	private Dictionary<string, string> CreateSnapshot(IEnumerable<TModel> models)
	{
		var data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

		if(models == null)
			return data;

		foreach(var model in models)
		{
			var target = model;
			if(!TryGetValue(ref target, _source.Mapping.Key, out var key))
				continue;

			var path = ConfigurationUtility.GetConfigurationPath(key?.ToString());
			if(path.Length > 0 && TryGetValue(ref target, _source.Mapping.Value, out var value))
				data.Add(path, value?.ToString());
		}

		return data;
	}

	private static bool TryGetValue(ref TModel target, string name, out object value)
	{
		if(target is null)
		{
			value = null;
			return false;
		}

		return target switch
		{
			IModel model => model.TryGetValue(name, out value),
			IDataDictionary dictionary => dictionary.TryGetValue(name, out value),
			_ => Reflector.TryGetValue(ref target, name, out value),
		};
	}

	private static string Segment(string key, int prefixLength)
	{
		var index = key.IndexOf(ConfigurationPath.KeyDelimiter, prefixLength);
		return index < 0 ? key[prefixLength..] : key[prefixLength..index];
	}
	#endregion
}
