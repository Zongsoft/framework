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
using System.Runtime.CompilerServices;

using Zongsoft.Data.Features;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.Common.Expressions;

public class DeleteStatementBuilder : IStatementBuilder<DataDeleteContext>
{
	#region 构建方法
	public async IAsyncEnumerable<IStatementBase> BuildAsync(DataDeleteContext context, [EnumeratorCancellation] CancellationToken cancellation = default)
	{
		Validate(context.Entity, context.Schema.Members);

		var statements = context.Source.Features.Get<IMultitableFeature>()?.CanDelete == true ?
			this.BuildSimplicityAsync(context, cancellation) :
			this.BuildComplexityAsync(context, cancellation);
		var members = new List<IStatementBase>();

		await foreach(var statement in statements.ConfigureAwait(false))
		{
			cancellation.ThrowIfCancellationRequested();
			members.Add(statement);
		}

		yield return new StatementGroup(members);
	}
	#endregion

	#region 虚拟方法
	/// <summary>构建支持多表删除的语句。</summary>
	/// <param name="context">构建操作需要的数据访问上下文对象。</param>
	/// <param name="cancellation">验证与准备语句的取消令牌。</param>
	/// <returns>返回多表删除的语句。</returns>
	protected virtual async IAsyncEnumerable<IStatementBase> BuildSimplicityAsync(DataDeleteContext context, [EnumeratorCancellation] CancellationToken cancellation = default)
	{
		var statement = this.CreateStatement(context);

		//构建当前实体的继承链的关联集
		Join(context.Aliaser, statement, statement.Table).ToArray();

		//获取要删除的数据模式（模式不为空）
		if(!context.Schema.IsEmpty)
		{
			//依次生成各个数据成员的关联（包括它的继承链、子元素集）
			foreach(var schema in context.Schema.Members)
			{
				if(schema.Ignored)
					continue;

				Join(context.Aliaser, statement, statement.Table, schema);
			}
		}

		//生成条件子句
		statement.Where = statement.Where(await context.ValidateAsync(cancellation).ConfigureAwait(false), context.Aliaser);
		this.BuildReturning(context, statement);

		yield return statement;
	}

	/// <summary>构建单表删除的语句，因为不支持多表删除所以单表删除操作由多条语句以主从树形结构来表达需要进行的多批次的删除操作。</summary>
	/// <param name="context">构建操作需要的数据访问上下文对象。</param>
	/// <param name="cancellation">验证与准备语句的取消令牌。</param>
	/// <returns>返回的单表删除的多条语句的主句。</returns>
	protected virtual async IAsyncEnumerable<IStatementBase> BuildComplexityAsync(DataDeleteContext context, [EnumeratorCancellation] CancellationToken cancellation = default)
	{
		var statement = this.CreateStatement(context);

		//生成条件子句
		statement.Where = statement.Where(await context.ValidateAsync(cancellation).ConfigureAwait(false), context.Aliaser);

		List<Statement> masters = null;

		if(!context.Schema.IsEmpty)
		{
			foreach(var member in context.Schema.Members)
			{
				if(member.Ignored)
					continue;

				if(member.Token.Property.IsSimplex)
					continue;

				var complex = (IDataEntityComplexProperty)member.Token.Property;

				if((complex.Behaviors & DataEntityComplexPropertyBehaviors.Principal) != 0)
				{
					masters ??= [];
					masters.AddRange(BuildSlave(context.Aliaser, statement, member));
				}
				else
				{
					foreach(var slave in BuildSlave(context.Aliaser, statement, member))
						yield return slave;
				}
			}
		}

		this.BuildReturning(context, statement);

		if(masters != null)
		{
			for(int i = 0; i < masters.Count; i++)
				yield return masters[i];
		}

		yield return statement;
	}

	protected virtual DeleteStatement CreateStatement(DataDeleteContext context) => new(context.Entity);
	protected virtual DeleteStatement CreateStatement(IDataEntity entity) => new(entity);
	#endregion

	#region 私有方法
	private static void Validate(IDataEntity entity, IEnumerable<SchemaMember> members)
	{
		if(entity.Immutable)
			throw new DataException(string.Format(Properties.Resources.DataEntity_Immutable_Message, entity.Name, DataAccessMethod.Delete));

		if(members == null)
			return;

		foreach(var member in members)
		{
			if(member.Ignored || member.Token.Property.IsSimplex)
				continue;

			if(member.Token.Property.Immutable)
				throw new DataException(string.Format(Properties.Resources.DeleteStatement_ImmutableProperty_Message, member.FullPath));

			var complex = (IDataEntityComplexProperty)member.Token.Property;
			var foreign = complex.Foreign;

			while(complex.ForeignProperty is IDataEntityComplexProperty next)
			{
				if(next.Immutable)
					throw new DataException(string.Format(Properties.Resources.DeleteStatement_ImmutableProperty_Message, member.FullPath));

				complex = next;
				foreign = complex.Foreign;
			}

			Validate(foreign, member.Children);
		}
	}

	private void BuildReturning(DataDeleteContext context, DeleteStatement statement)
	{
		if(!DataReturning.TryGet(context, out var columns))
			return;

		var feature = context.Source.Features.Get<IReturningFeature>();
		if(feature == null || !feature.Supports(DataAccessMethod.Delete, ReturningKind.Older))
			return;

		foreach(var column in columns)
		{
			if(!feature.Supports(DataAccessMethod.Delete, column.Kind))
				continue;

			statement.Returning ??= new();
			var field = statement.Table.CreateField((IDataEntitySimplexProperty)context.Entity.Properties[column.Name], column.Alias);
			statement.Returning.Append(field, column.Kind);
		}
	}

	private static IEnumerable<DeleteStatement> BuildSlave(Aliaser aliaser, DeleteStatement master, SchemaMember schema)
	{
		var complex = (IDataEntityComplexProperty)schema.Token.Property;
		var statement = new DeleteStatement(complex.Foreign, aliaser.Generate());
		var reference = master.Table;

		var select = new SelectStatement(reference);
		for(int i = 1; i < master.From.Count; i++)
			select.From.Add(master.From[i]);
		select.Select.Members.Add(Expression.Constant(1));
		var where = ConditionExpression.And(master.Where);

		foreach(var link in complex.Links)
		{
			ISource source = reference;
			string path = null;

			foreach(var anchor in link.GetAnchors())
			{
				if(anchor is IDataEntityComplexProperty navigation)
				{
					path = path == null ? navigation.Name : $"{path}.{navigation.Name}";
					source = select.Join(aliaser, source, navigation, path);
				}
				else
					where.Add(Expression.Equal(statement.Table.CreateField(link.ForeignKey), source.CreateField(anchor)));
			}
		}

		if(complex.HasConstraints())
		{
			foreach(var constraint in complex.Constraints)
			{
				var table = constraint.Actor == DataAssociationConstraintActor.Principal ? reference : statement.Table;
				where.Add(Expression.Equal(table.CreateField(table.Entity.Properties[constraint.Name]), complex.GetConstraintValue(constraint)));
			}
		}

		select.Where = where;
		statement.Where = Expression.Exists(select);

		foreach(var parameter in master.Parameters)
			statement.Parameters.Add(parameter);

		if(schema.HasChildren)
		{
			foreach(var child in schema.Children)
			{
				if(child.Ignored)
					continue;

				if(child.Token.Property.IsSimplex)
					continue;

				foreach(var slave in BuildSlave(aliaser, statement, child))
					yield return slave;
			}
		}

		yield return statement;
	}

	private static IEnumerable<JoinClause> Join(Aliaser aliaser, DeleteStatement statement, TableIdentifier table, string fullPath = null)
	{
		if(table == null || table.Entity == null)
			yield break;

		var super = table.Entity.GetBaseEntity();

		while(super != null)
		{
			var clause = JoinClause.Create(table,
										   fullPath,
										   name => statement.From.TryGetValue(name, out var join) ? (JoinClause)join : null,
										   entity => new TableIdentifier(entity, aliaser.Generate()));

			if(!statement.From.Contains(clause))
			{
				statement.From.Add(clause);
				statement.Tables.Add((TableIdentifier)clause.Target);
			}

			super = super.GetBaseEntity();

			yield return clause;
		}
	}

	private static void Join(Aliaser aliaser, DeleteStatement statement, TableIdentifier table, SchemaMember schema)
	{
		if(table == null || schema == null || schema.Token.Property.IsSimplex)
			return;

		//不可变复合属性不支持任何写操作，即在删除操作中不能包含不可变复合属性
		if(schema.Token.Property.Immutable)
			throw new DataException(string.Format(Properties.Resources.DeleteStatement_ImmutableProperty_Message, schema.FullPath));

		var join = statement.Join(aliaser, table, schema);
		var target = (TableIdentifier)join.Target;
		statement.Tables.Add(target);

		//生成当前导航属性表的继承链关联集
		var joins = Join(aliaser, statement, target, schema.FullPath);

		if(schema.HasChildren)
		{
			foreach(var child in schema.Children)
			{
				if(child.Ignored)
					continue;

				if(joins != null)
				{
					join = joins.FirstOrDefault(j => ((TableIdentifier)j.Target).Entity == child.Token.Property.Entity);

					if(join != null)
						target = (TableIdentifier)join.Target;
				}

				Join(aliaser, statement, target, child);
			}
		}
	}
	#endregion
}
