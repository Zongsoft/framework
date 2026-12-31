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
using System.Collections;
using System.Collections.Generic;

using Zongsoft.Services;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data;

/// <summary>表示一组可以独立使用的数据实体和命令定义。</summary>
public sealed class Mapping
{
	#region 静态字段
	private static readonly LoaderCollection _loaders = new();
	#endregion

	#region 构造函数
	public Mapping(string name = null)
	{
		this.Name = name?.Trim() ?? string.Empty;
		this.Entities = new(this);
		this.Commands = new(this);
	}
	#endregion

	#region 静态成员
	public static Mapping Default => Get();
	public static Mapping Get(string name = null) => Loaders.GetMapping(name);
	public static LoaderCollection Loaders => ApplicationContext.Current?.Services.ResolveRequired<LoaderCollection>() ?? _loaders;
	#endregion

	#region 公共属性
	public string Name { get; }
	public DataEntityCollection Entities { get; }
	public DataCommandCollection Commands { get; }
	#endregion

	#region 内部方法
	internal static Mapping Select(string name, IServiceProvider<Mapping> provider = null)
	{
		provider ??= Loaders;
		return provider.GetService(name) ?? provider.GetService() ?? throw new InvalidOperationException(Properties.Resources.Mapping_MissingDefault_Message);
	}

	internal static void Bind(ref Mapping owner, Mapping mapping)
	{
		var existing = Interlocked.CompareExchange(ref owner, mapping, null);
		if(existing != null && existing != mapping)
			throw new InvalidOperationException(Properties.Resources.Mapping_OwnerReadOnly_Message);
	}
	#endregion

	#region 私有方法
	private void Merge(Loader.Result result, Dictionary<object, string> sources)
	{
		foreach(var entity in result.Entities)
		{
			if(entity.Mapping != null && entity.Mapping != this)
				throw new InvalidOperationException(Properties.Resources.Mapping_OwnerReadOnly_Message);

			if(this.Entities.TryAdd(entity))
			{
				sources[entity] = result.Identifier;
				continue;
			}

			var existing = this.Entities[entity.QualifiedName];
			// 合并属性时可能转移其归属，先保存两端的主键顺序。
			var keys = entity.HasKey ? (existing.Key ?? []).Concat(entity.Key).Select(static key => key.Name).ToArray() : null;

			foreach(var property in entity.Properties)
				existing.Properties.Replace(property);

			if(keys != null)
				existing.SetKey(keys);

			if(string.IsNullOrEmpty(existing.Alias))
				existing.Alias = entity.Alias;
			if(string.IsNullOrEmpty(existing.BaseName))
				existing.BaseName = entity.BaseName;
			if(string.IsNullOrEmpty(existing.Driver))
				existing.Driver = entity.Driver;

			sources[existing] = $"{sources[existing]}, {result.Identifier}";
		}

		foreach(var command in result.Commands)
		{
			if(!this.Commands.TryAdd(command))
				throw new DataException(string.Format(Properties.Resources.DataCommand_DuplicateMapping_Message, command, sources[this.Commands[command.QualifiedName]]));

			sources[command] = result.Identifier;
		}
	}

	private void Validate(Dictionary<object, string> sources)
	{
		foreach(var entity in this.Entities)
		{
			string member = entity.BaseName;

			try
			{
				if(!string.IsNullOrEmpty(entity.BaseName))
				{
					var ancestors = new HashSet<IDataEntity>(ReferenceEqualityComparer.Instance);
					for(var current = entity; current != null; current = DataEntityUtility.Locate(current, current.BaseName))
					{
						if(!ancestors.Add(current))
							throw new DataException(Properties.Resources.Mapping_CircularReference_Message);
					}
				}

				foreach(var property in entity.Properties)
				{
					if(property is not IDataEntityComplexProperty complex)
						continue;

					member = $"{complex.Name} -> {complex.Port}";
					_ = complex.GetTarget();

					if(complex.Constraints != null)
					{
						foreach(var constraint in complex.Constraints)
						{
							var owner = constraint.Actor == DataAssociationConstraintActor.Principal ? entity : complex.Foreign;
							if(!owner.Properties.TryGetValue(constraint.Name, out var field) || !field.IsSimplex)
								throw new DataException(string.Format(Properties.Resources.Model_InvalidAssociationConstraint_Message, constraint.Name, entity.QualifiedName, complex.Name));
						}
					}

					if(complex.Links == null)
						continue;

					foreach(var link in complex.Links)
					{
						_ = link.ForeignKey;
						_ = link.GetAnchors();
					}
				}
			}
			catch(Exception exception)
			{
				throw new DataException(string.Format(Properties.Resources.Mapping_InvalidReference_Message, this.Name, sources[entity], entity.QualifiedName, member), exception);
			}
		}
	}
	#endregion

	#region 嵌套接口
	internal interface IMember
	{
		void Bind(Mapping mapping);
	}
	#endregion

	#region 嵌套子类
	public sealed class LoaderCollection : IReadOnlyCollection<Loader>, IServiceProvider<Mapping>
	{
		private readonly Loader[] _loaders;
		private readonly AsyncLocal<bool> _loading = new();
		private Lazy<Dictionary<string, Mapping>> _mappings;

		public LoaderCollection(params IEnumerable<Loader> loaders)
		{
			ArgumentNullException.ThrowIfNull(loaders);

			_loaders = loaders
				.Distinct<Loader>(ReferenceEqualityComparer.Instance)
				.OrderBy(loader => loader?.Priority ?? throw new ArgumentNullException(nameof(loaders)))
				.ToArray();

			_mappings = new(this.Load);
		}

		public int Count => _loaders.Length;

		public Mapping GetMapping(string name = null)
		{
			var mappings = Volatile.Read(ref _mappings);
			if(_loading.Value && !mappings.IsValueCreated)
				throw new InvalidOperationException(Properties.Resources.Mapping_CircularReference_Message);

			try
			{
				return mappings.Value.GetValueOrDefault(name?.Trim() ?? string.Empty);
			}
			catch
			{
				//等待者保留本轮结果，只有后续查找才进入新一轮
				Interlocked.CompareExchange(ref _mappings, new(this.Load), mappings);
				throw;
			}
		}

		private Dictionary<string, Mapping> Load()
		{
			_loading.Value = true;

			try
			{
				var mappings = new Dictionary<string, Mapping>(StringComparer.OrdinalIgnoreCase) { [string.Empty] = new() };
				var sources = new Dictionary<object, string>(ReferenceEqualityComparer.Instance);

				foreach(var loader in _loaders)
				{
					string name = null, identifier = null;

					try
					{
						foreach(var result in loader.OnLoad())
						{
							name = result.Name;
							identifier = result.Identifier;

							if(!mappings.TryGetValue(name, out var mapping))
								mappings.Add(name, mapping = new(name));

							mapping.Merge(result, sources);
							name = identifier = null;
						}
					}
					catch(Exception exception)
					{
						throw new DataException(string.Format(Properties.Resources.Mapping_LoadFailed_Message, loader.GetType(), identifier, name), exception);
					}
				}

				foreach(var mapping in mappings.Values)
					mapping.Validate(sources);

				return mappings;
			}
			finally
			{
				_loading.Value = false;
			}
		}

		Mapping IServiceProvider<Mapping>.GetService(string name) => this.GetMapping(name);
		IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();
		public IEnumerator<Loader> GetEnumerator() => ((IEnumerable<Loader>)_loaders).GetEnumerator();
	}

	public abstract class Loader(int priority = 0)
	{
		public int Priority { get; } = priority;
		protected internal abstract IEnumerable<Result> OnLoad();

		public readonly struct Result(string name, string identifier, IEnumerable<IDataEntity> entities = null, IEnumerable<IDataCommand> commands = null)
		{
			public string Name { get; } = name?.Trim() ?? string.Empty;
			public string Identifier { get; } = identifier;
			public IEnumerable<IDataEntity> Entities { get; } = entities ?? [];
			public IEnumerable<IDataCommand> Commands { get; } = commands ?? [];

			public override string ToString() => this.Identifier;
		}
	}
	#endregion
}
