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
using System.Collections.Generic;

namespace Zongsoft.Data.Common;

public class DataSourceSelector : IDataSourceSelector
{
	#region 成员字段
	private readonly string _defaultDriver;
	private readonly HashSet<IDataSource> _sources;
	private readonly Dictionary<string, DataSourceWeighter> _weighters;
	#endregion

	#region 构造函数
	/// <summary>创建数据源选择器，按驱动和读写模式选择数据源。</summary>
	/// <param name="sources">可供选择的数据源集合。</param>
	/// <exception cref="ArgumentNullException"><paramref name="sources"/> 为空。</exception>
	public DataSourceSelector(IReadOnlyCollection<IDataSource> sources)
	{
		ArgumentNullException.ThrowIfNull(sources);

		_sources = new HashSet<IDataSource>(sources, ReferenceEqualityComparer.Instance);

		_defaultDriver = GetDefaultDriver(sources);
		_weighters = new Dictionary<string, DataSourceWeighter>(StringComparer.OrdinalIgnoreCase);

		foreach(var group in sources.GroupBy(source => source.Driver.Name, StringComparer.OrdinalIgnoreCase))
			_weighters[group.Key] = new DataSourceWeighter(group);
	}
	#endregion

	#region 公共方法
	public IDataSource GetSource(IDataAccessContextBase context)
	{
		var driver = this.GetDriver(context);

		if(driver != null && _weighters.TryGetValue(driver, out var weighter))
			return weighter.Get(context);

		return null;
	}
	#endregion

	#region 内部方法
	internal static string GetDefaultDriver(IEnumerable<IDataSource> sources)
	{
		string first = null;

		foreach(var source in sources)
		{
			first ??= source.Driver.Name;
			if(!source.Name.Contains(DataSource.SEPARATOR))
				return source.Driver.Name;
		}

		return first;
	}

	// 命令执行和元数据探查共用驱动选择规则，只有执行才参与数据源加权。
	internal static string GetDriver(Metadata.IDataCommand command, string defaultDriver, ICollection<string> available)
	{
		var drivers = command?.Scriptor?.Drivers;
		if(drivers == null || drivers.Count == 0)
			return defaultDriver;

		if(!string.IsNullOrEmpty(defaultDriver) && drivers.Contains(defaultDriver))
			return defaultDriver;

		foreach(var driver in drivers)
		{
			if(available.Contains(driver))
				return driver;
		}

		return command.Type == Metadata.DataCommandType.Text ? null : defaultDriver;
	}

	//事务只能复用当前选择器持有且满足驱动和读写要求的同一来源。
	internal bool CanUse(IDataAccessContextBase context, IDataSource source) =>
		_sources.Contains(source) && source.Mode.HasFlag(GetMode(context)) &&
		string.Equals(this.GetDriver(context), source.Driver.Name, StringComparison.OrdinalIgnoreCase);
	#endregion

	#region 私有方法
	private static DataAccessMode GetMode(IDataAccessContextBase context) =>
		TransactionContext.Current != null || IsWriting(context) ? DataAccessMode.Write : DataAccessMode.Read;

	internal static bool IsWriting(IDataAccessContextBase context) => context.Method switch
	{
		DataAccessMethod.Select or DataAccessMethod.Exists or DataAccessMethod.Aggregate => false,
		DataAccessMethod.Execute when((DataExecuteContextBase)context).Command.Mutability == Metadata.DataCommandMutability.None => false,
		_ => true,
	};

	private string GetDriver(IDataAccessContextBase context) => context is DataExecuteContextBase execution ?
		GetDriver(execution.Command, _defaultDriver, _weighters.Keys) :
		string.IsNullOrEmpty(context.Driver) ? _defaultDriver : context.Driver;
	#endregion

	#region 加权计重
	private class DataSourceWeighter
	{
		private readonly Components.Weighter<IDataSource> _readables;
		private readonly Components.Weighter<IDataSource> _writables;

		public DataSourceWeighter(IEnumerable<IDataSource> sources)
		{
			_readables = new Components.Weighter<IDataSource>(sources.Where(source => (source.Mode & DataAccessMode.Read) == DataAccessMode.Read), source => GetWeight(source));
			_writables = new Components.Weighter<IDataSource>(sources.Where(source => (source.Mode & DataAccessMode.Write) == DataAccessMode.Write), source => GetWeight(source));
		}

		public IDataSource Get(IDataAccessContextBase context) => GetMode(context) == DataAccessMode.Read ? _readables.Get() : _writables.Get();

		private static int GetWeight(IDataSource source, int defaultValue = 100) =>
			source.Properties.TryGetValue("weight", out var value) && Zongsoft.Common.Convert.TryConvertValue<int>(value, out var weight) ? Math.Max(weight, 0) : defaultValue;
	}
	#endregion
}
