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

using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.Common.Expressions;

public class JoinClause : ISource
{
	#region 常量定义
	private const string INHERIT_SYMBOL = "$";
	#endregion

	#region 私有变量
	private string _path;
	#endregion

	#region 构造函数
	public JoinClause(string name, ISource target, JoinType type = JoinType.Left)
	{
		this.Name = name ?? string.Empty;
		this.Target = target ?? throw new ArgumentNullException(nameof(target));
		this.Conditions = ConditionExpression.And();
		this.Type = type;
	}
	#endregion

	#region 公共属性
	/// <summary>获取关联子句的标识名。</summary>
	/// <remarks>在概念层生成中通过该属性来表示导航属性的名称。</remarks>
	public string Name { get; }

	/// <summary>获取关联子句的别名，即关联的目标表（源）的别名。</summary>
	public string Alias { get => this.Target.Alias; }

	/// <summary>获取关联的目标表（源）。</summary>
	public ISource Target { get; }

	/// <summary>获取关联的种类。</summary>
	public JoinType Type { get; }

	/// <summary>获取关联的连接条件集。</summary>
	public ConditionExpression Conditions { get; }
	#endregion

	#region 公共方法
	/// <summary>创建一个关联当前关联子句的字段标识。</summary>
	/// <param name="name">指定的字段名称。</param>
	/// <param name="alias">指定的字段别名。</param>
	/// <returns>返回创建成功的字段标识。</returns>
	public FieldIdentifier CreateField(string name, string alias = null)
	{
		if(string.IsNullOrWhiteSpace(alias) && string.IsNullOrEmpty(this.Name))
			alias = this.Name + "." + name;

		return new FieldIdentifier(this, name, alias);
	}

	public FieldIdentifier CreateField(IDataEntityProperty property)
	{
		if(property == null)
			throw new ArgumentNullException(nameof(property));

		return new FieldIdentifier(this, property.GetFieldName(out var alias), alias)
		{
			Token = new DataEntityPropertyToken(property)
		};
	}
	#endregion

	#region 重写方法
	public override string ToString()
	{
		var alias = this.Alias;

		if(string.IsNullOrEmpty(alias))
			return $"{this.Name}@{this.Type}";
		else
			return $"{this.Name}({alias})@{this.Type}";
	}
	#endregion

	#region 静态方法
	/// <summary>获取指定继承表的关联子句名称。</summary>
	/// <param name="entity">指定要关联的继承表实体（父实体）。</param>
	/// <param name="fullPath">指定的继承表所对应成员完整路径。</param>
	/// <returns>返回关联子句的名称。</returns>
	internal static string GetName(IDataEntity entity, string fullPath) => $"{fullPath}{INHERIT_SYMBOL}{entity.Name}";

	/// <summary>获取指定导航属性的关联子句名称。</summary>
	/// <param name="source">当前导航属性所在的数据源。</param>
	/// <param name="complex">指定要关联的导航属性。</param>
	/// <param name="fullPath">指定的导航属性对应的成员完整路径。</param>
	/// <returns>返回关联子句的名称。</returns>
	internal static string GetName(ISource source, IDataEntityComplexProperty complex, string fullPath)
	{
		if(!string.IsNullOrEmpty(fullPath))
			return fullPath;

		return source is JoinClause { Name.Length: > 0 } join ? $"{join._path ?? join.Name}.{complex.Name}" : complex.Name;
	}

	/// <summary>获取指定导航属性的聚合关联子句名称。</summary>
	/// <param name="navigation">指定的导航属性名。</param>
	/// <returns>返回聚合关联子句的名称。</returns>
	internal static string GetAggregateName(string navigation) => navigation + ".*";

	/// <summary>创建指定表与它父类（如果有的话）的继承关联子句。</summary>
	/// <param name="table">指定要创建的关联子句的子表标识。</param>
	/// <param name="fullPath">指定的 <paramref name="table"/> 参数对应的成员完整路径。</param>
	/// <param name="targetFinder">关联目标的查找器函数。</param>
	/// <param name="targetCreator">关联目标表的创建器函数。</param>
	/// <returns>返回创建的继承表关联子句，如果指定的表实体没有父实体则返回空(<c>null</c>)。</returns>
	internal static JoinClause Create(TableIdentifier table, string fullPath, Func<string, JoinClause> targetFinder, Func<IDataEntity, TableIdentifier> targetCreator)
	{
		if(table.Entity == null)
			throw new DataException(string.Format(Properties.Resources.TableIdentifier_MissingEntityProperty_Message, table));

		//获取指定表的父实体
		var super = table.Entity.GetBaseEntity();

		//如果指定的表标识没有父类则返回空
		if(super == null)
			return null;

		//获取待创建的关联子句的名称
		var name = GetName(super, fullPath);

		if(targetFinder != null)
		{
			var result = targetFinder(name);

			if(result != null)
				return result;
		}

		//为当前导航属性创建关联子句的表标识
		var target = targetCreator(super);

		//生成当前继承表对应的关联子句
		var joining = new JoinClause(name, target, JoinType.Left);

		for(int i = 0; i < super.Key.Length; i++)
		{
			joining.Conditions.Add(
				Expression.Equal(
					table.CreateField(table.Entity.Key[i]),
					target.CreateField(target.Entity.Key[i])));
		}

		return joining;
	}

	/// <summary>创建指定源与实体的继承关联子句。</summary>
	/// <param name="source">指定要创建关联子句的源。</param>
	/// <param name="target">指定要创建关联子句的目标实体。</param>
	/// <param name="fullPath">指定的 <paramref name="target"/> 参数对应的目标实体关联的成员的完整路径。</param>
	/// <param name="targetFinder">待创建关联子句是否存在的判断函数。</param>
	/// <param name="targetCreator">创建关联子句时目标表标识的生成函数。</param>
	/// <returns>返回创建的继承表关联子句。</returns>
	internal static JoinClause Create(ISource source, IDataEntity target, string fullPath, Func<string, JoinClause> targetFinder, Func<IDataEntity, TableIdentifier> targetCreator)
	{
		//定义要创建关联的名称
		var name = GetName(target, fullPath);

		if(targetFinder != null)
		{
			var result = targetFinder(name);

			if(result != null)
				return result;
		}

		var sourceTable = GetTable(source) ?? throw new ArgumentNullException(
			nameof(source),
			string.Format(Properties.Resources.JoinClause_SourceTableNotFound_Message, source));
		var targetTable = targetCreator(target);
		var joining = new JoinClause(name, targetTable, JoinType.Left);

		for(int i = 0; i < target.Key.Length; i++)
		{
			joining.Conditions.Add(
				Expression.Equal(
					targetTable.CreateField(target.Key[i]),
					sourceTable.CreateField(sourceTable.Entity.Key[i])));
		}

		return joining;
	}

	/// <summary>创建导航属性的关联子句。</summary>
	/// <param name="source">指定要创建关联子句的源。</param>
	/// <param name="complex">指定要创建关联子句对应的导航属性。</param>
	/// <param name="fullPath">指定的 <paramref name="complex"/> 参数对应的成员完整路径。</param>
	/// <param name="targetFinder">待创建关联子句是否存在的判断函数。</param>
	/// <param name="targetCreator">创建关联子句时目标表标识的生成函数。</param>
	/// <param name="path">正在展开锚点的导航属性集合。</param>
	/// <returns>返回创建的导航关联子句。</returns>
	internal static IEnumerable<JoinClause> Create(ISource source, IDataEntityComplexProperty complex, string fullPath, Func<string, JoinClause> targetFinder, Func<IDataEntity, TableIdentifier> targetCreator, HashSet<IDataEntityComplexProperty> path = null)
	{
		var fullName = GetName(source, complex, fullPath);
		var name = fullName;

		foreach(var navigation in complex.GetAssociations())
		{
			var joining = targetFinder?.Invoke(name);

			//复用已存在的关联，继续沿跳跃属性查找最终目标。
			if(joining == null)
			{
				var target = targetCreator(navigation.Foreign);
				joining = new JoinClause(name, target, navigation.Multiplicity == DataAssociationMultiplicity.One ? JoinType.Inner : JoinType.Left);

				foreach(var join in joining.Bind(source, navigation, targetFinder, targetCreator, path))
					yield return join;
			}

			//中间表以跳转名区分锚点，末端恢复原导航的逻辑路径。
			joining._path ??= navigation.ForeignProperty is IDataEntityComplexProperty next ? $"{name}-{next.Name}" : fullName;
			yield return joining;
			source = joining;
			name = joining._path;
		}
	}

	//直接关联明细，或按全部外键预先汇总关联行数。
	internal static JoinClause JoinAggregate(IStatement statement, Aliaser aliaser, string navigation, bool grouped)
	{
		var name = GetAggregateName(navigation);
		if(statement.From.TryGetValue(name, out var existing))
			return (JoinClause)existing;

		var entity = statement.Table.Entity;
		if(!entity.Properties.TryGetValue(navigation, out var property))
			throw new DataException(string.Format(Properties.Resources.DataEntity_FieldNotFound_Message, navigation, entity.Name));

		if(property is not IDataEntityComplexProperty complex)
			throw new DataException(string.Format(Properties.Resources.DataEntity_SimplePropertyNavigation_Message, navigation));

		if(complex.Entity != entity || complex.ForeignProperty != null || complex.Links is not { Length: > 0 } ||
			Array.Exists(complex.Links, link => link == null || !complex.Foreign.Properties.TryGetValue(link.Foreign, out var key) ||
				!key.IsSimplex || key != link.ForeignKey))
			throw new DataException(string.Format(Properties.Resources.Aggregate_InvalidAssociation_Message, navigation));

		var summary = grouped ? new SelectStatement(complex.Foreign, aliaser.Generate()) { GroupBy = new() } : null;
		var joining = new JoinClause(name, (ISource)summary ?? new TableIdentifier(complex.Foreign, aliaser.Generate()), grouped ? JoinType.Left : JoinType.Inner);

		foreach(var join in joining.Bind(statement.Table, complex,
			key => statement.From.TryGetValue(key, out var source) ? (JoinClause)source : null,
			target => new TableIdentifier(target, aliaser.Generate()), aggregate: true))
		{
			if(!statement.From.Contains(join))
				statement.From.Add(join);
		}

		if(summary != null)
			summary.Select.Members.Add(new AggregateExpression(DataAggregate.Count("*"), Expression.Literal("*")));

		statement.From.Add(joining);
		return joining;
	}

	/// <summary>创建导航属性的关联子句。</summary>
	/// <param name="source">指定要创建关联子句的源。</param>
	/// <param name="schema">指定要创建关联子句对应的数据模式成员。</param>
	/// <param name="targetFinder">待创建关联子句是否存在的判断函数。</param>
	/// <param name="targetCreator">创建关联子句时目标表标识的生成函数。</param>
	/// <returns>返回创建的导航关联子句，如果 <paramref name="schema"/> 参数指定的数据模式成员对应的不是导航属性则返回空(<c>null</c>)。</returns>
	internal static IEnumerable<JoinClause> Create(ISource source, SchemaMember schema, Func<string, JoinClause> targetFinder, Func<IDataEntity, TableIdentifier> targetCreator)
	{
		if(schema == null)
			throw new ArgumentNullException(nameof(schema));

		if(schema.Token.Property.IsSimplex)
			return null;

		return Create(source, (IDataEntityComplexProperty)schema.Token.Property, schema.FullPath, targetFinder, targetCreator);
	}
	#endregion

	#region 私有方法
	private IEnumerable<JoinClause> Bind(ISource source, IDataEntityComplexProperty complex, Func<string, JoinClause> targetFinder, Func<IDataEntity, TableIdentifier> targetCreator, HashSet<IDataEntityComplexProperty> path = null, bool aggregate = false)
	{
		var summary = this.Target as SelectStatement;
		ConditionExpression filters = null;

		if(complex.HasConstraints())
		{
			foreach(var constraint in complex.Constraints)
			{
				var principal = constraint.Actor == DataAssociationConstraintActor.Principal;
				var field = principal ? source.CreateField(complex.Entity.Properties[constraint.Name]) :
					(summary?.Table ?? this.Target).CreateField(complex.Foreign.Properties[constraint.Name]);
				var condition = Expression.Equal(field, complex.GetConstraintValue(constraint));

				//从表约束先于汇总，主表约束留在关联条件中以保留未匹配的主行。
				if(!principal && summary != null)
					(filters ??= ConditionExpression.And()).Add(condition);
				else
					this.Conditions.Add(condition);
			}
		}

		if(summary != null)
			summary.Where = filters;

		foreach(var link in complex.Links)
		{
			var anchorSource = source;
			foreach(var anchor in link.GetAnchors())
			{
				if(anchor is IDataEntityComplexProperty navigation)
				{
					//集合锚点会展开主记录，跳跃关联也不属于直接导航。
					if(aggregate && (navigation.Multiplicity == DataAssociationMultiplicity.Many || navigation.ForeignProperty != null))
						throw new DataException(string.Format(Properties.Resources.Aggregate_InvalidAssociation_Message, complex.Name));

					//只跟踪当前锚点链，其他锚点可以复用已经完成的关联。
					if(!(path ??= new(ReferenceEqualityComparer.Instance)).Add(complex))
						throw new DataException(string.Format(Properties.Resources.JoinClause_CircularAnchor_Message, complex.Name));

					try
					{
						foreach(var join in Create(anchorSource, navigation, null, targetFinder, targetCreator, path))
						{
							anchorSource = join;
							yield return join;
						}
					}
					finally
					{
						path.Remove(complex);
					}
				}
				else
				{
					FieldIdentifier foreign;
					if(summary == null)
						foreign = this.Target.CreateField(link.ForeignKey);
					else
					{
						var key = $"Key{summary.GroupBy.Keys.Count}";
						summary.GroupBy.Keys.Add(summary.Table.CreateField(link.ForeignKey));
						summary.Select.Members.Add(summary.Table.CreateField(link.ForeignKey, key));
						foreign = this.CreateField(key);
					}

					this.Conditions.Add(Expression.Equal(foreign, anchorSource.CreateField(anchor)));
				}
			}
		}
	}

	private static TableIdentifier GetTable(ISource source) => source switch
	{
		TableIdentifier identifier => identifier,
		JoinClause join => GetTable(join.Target),
		SelectStatement select => GetTable(select.From.FirstOrDefault()),
		_ => null,
	};
	#endregion
}
