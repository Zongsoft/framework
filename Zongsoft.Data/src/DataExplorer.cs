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
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Common;
using Zongsoft.Data.Features;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Exploring;

namespace Zongsoft.Data;

internal sealed class DataExplorer(DataAccessor accessor) : IDataExplorer
{
	#region 成员字段
	private Snapshot _snapshot;
	#endregion

	#region 公共属性
	public DataProberCollection Probers
	{
		get
		{
			ObjectDisposedException.ThrowIf(accessor.IsDisposed, accessor);
			return this.GetSnapshot().Probers;
		}
	}
	#endregion

	#region 公共方法
	public ValueTask<Tablature> GetTablatureAsync(string name, CancellationToken cancellation = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ObjectDisposedException.ThrowIf(accessor.IsDisposed, accessor);
		cancellation.ThrowIfCancellationRequested();

		return ValueTask.FromResult(accessor.Mapping.Entities.TryGetValue(name, out var entity) ? entity.ToTablature() : null);
	}

	public IAsyncEnumerable<Tablature> GetTablaturesAsync(CancellationToken cancellation = default)
	{
		ObjectDisposedException.ThrowIf(accessor.IsDisposed, accessor);
		return Collections.Enumerable.EnumerateAsync<Tablature>(accessor.Mapping.Entities.Select(static entity => entity.ToTablature()), cancellation);
	}

	public async ValueTask<Procedure> GetProcedureAsync(string name, CancellationToken cancellation = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ObjectDisposedException.ThrowIf(accessor.IsDisposed, accessor);
		cancellation.ThrowIfCancellationRequested();

		if(!accessor.Mapping.Commands.TryGetValue(name, out var command) || command.IsAnonymous)
			return null;

		var snapshot = this.GetSnapshot();
		var driver = DataSourceSelector.GetDriver(command, snapshot.DefaultDriver, snapshot.Drivers);

		return driver != null && snapshot.Probers.TryGetValue(driver, out var prober) ?
			await ((DataProber)prober).ProbeAsync(command, cancellation).ConfigureAwait(false) :
			command.ToProcedure();
	}

	public IAsyncEnumerable<Procedure> GetProceduresAsync(CancellationToken cancellation = default)
	{
		ObjectDisposedException.ThrowIf(accessor.IsDisposed, accessor);
		var commands = accessor.Mapping.Commands.Where(static command => !command.IsAnonymous);
		return Collections.Enumerable.EnumerateAsync<Procedure>(commands.Select(static command => command.ToProcedure()), cancellation);
	}
	#endregion

	#region 私有方法
	private Snapshot GetSnapshot() => LazyInitializer.EnsureInitialized(ref _snapshot, this.CreateSnapshot);
	private Snapshot CreateSnapshot()
	{
		var sources = accessor.Provider.Multiplexer.Provider.GetSources(accessor.Name).ToArray();
		var drivers = sources.Select(static source => source.Driver.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
		var probers = sources
			.OrderBy(static source => source.Name?.Contains(DataSource.SEPARATOR) == true)
			.ThenByDescending(static source => source.Mode.HasFlag(DataAccessMode.Read))
			.DistinctBy(static source => source.Driver.Name, StringComparer.OrdinalIgnoreCase)
			.Select(source => new DataProber(accessor, source, source.Features?.Get<IProberFeature>()));

		return new(DataSourceSelector.GetDefaultDriver(sources), drivers, new(probers));
	}
	#endregion

	#region 嵌套子类
	private sealed record Snapshot(string DefaultDriver, HashSet<string> Drivers, DataProberCollection Probers);
	private sealed class DataProber(DataAccessor owner, IDataSource source, IProberFeature feature) : IDataProber
	{
		public string Driver => source.Driver.Name;

		public async ValueTask<Procedure> ProbeAsync(DataCommandMutability? mutability, string script, IEnumerable<Procedure.Parameter> parameters = null, CancellationToken cancellation = default)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(script);
			ObjectDisposedException.ThrowIf(owner.IsDisposed, owner);
			cancellation.ThrowIfCancellationRequested();

			if(feature == null)
				return new Procedure(parameters ?? []) { Mutability = mutability };

			IReadOnlyList<Procedure.Parameter> declarations = parameters == null ? [] :
				parameters as Collections.ReadOnlyNamedCollection<Procedure.Parameter> ?? new Collections.ReadOnlyNamedCollection<Procedure.Parameter>(parameters, static parameter => parameter.Name);
			return await feature.ProbeAsync(source, mutability, script, declarations, cancellation).ConfigureAwait(false);
		}

		public async ValueTask<Procedure> ProbeAsync(IDataCommand command, CancellationToken cancellation)
		{
			var fields = feature == null ? null : await feature.ProbeAsync(source, command, cancellation).ConfigureAwait(false);
			return command.ToProcedure(fields);
		}
	}
	#endregion
}
