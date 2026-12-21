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

using Zongsoft.Data.Features;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.Common.Expressions;

public class DeleteStatement : MutateStatement
{
	#region 静态字段
	private static readonly IStatementExecutionFeature _execution = new StatementExecutionFeature(StatementExecutionFeature.Mutability.Delete, RestrictionFeature.Instance);
	#endregion

	#region 构造函数
	public DeleteStatement(IDataEntity entity, string alias = "T") : base(entity, null, alias)
	{
		this.Tables = [this.Table];
		this.Features.Set<IStatementExecutionFeature>(_execution);
	}
	#endregion

	#region 公共属性
	/// <summary>获取一个表标识的集合，表示要删除的表。</summary>
	public IList<TableIdentifier> Tables { get; }
	#endregion

	#region 嵌套子类
	private sealed class RestrictionFeature : IStatementExecutionFeature
	{
		public static readonly RestrictionFeature Instance = new();

		public ValueTask OnExecutedAsync(IDataAccessContext context, IReadOnlyList<IStatementBase> statements, CancellationToken cancellation = default) => ValueTask.CompletedTask;

		public async ValueTask OnExecutingAsync(IDataAccessContext context, IReadOnlyList<IStatementBase> statements, CancellationToken cancellation = default)
		{
			//每次操作读取当前映射，避免保留过期的导航行为配置。
			var restrictions = Mapping.Entities.SelectMany(entity => entity.Properties)
				.OfType<IDataEntityComplexProperty>()
				.Where(property => (property.Behaviors & DataEntityComplexPropertyBehaviors.Restricts) != 0)
				.ToLookup(property => property.Foreign.QualifiedName, StringComparer.OrdinalIgnoreCase);

			foreach(var deletion in statements.OfType<DeleteStatement>())
			{
				foreach(var target in deletion.Tables)
				{
					foreach(var property in restrictions[target.Entity.QualifiedName])
					{
						cancellation.ThrowIfCancellationRequested();
						await CheckAsync(context, deletion, target, property, cancellation).ConfigureAwait(false);
					}
				}
			}
		}

		private static async ValueTask CheckAsync(IDataAccessContext context, DeleteStatement deletion, TableIdentifier target, IDataEntityComplexProperty property, CancellationToken cancellation)
		{
			var check = CreateCheck(((IAliasable)context).Aliaser, deletion, target, property);
			var command = context.Session.Build(context, check);

			try
			{
				StatementSlotter.Evaluate(context, check, command);
				await check.BindAsync((IDataMutateContextBase)context, command, cancellation).ConfigureAwait(false);

				var result = await command.ExecuteScalarAsync(cancellation).ConfigureAwait(false);
				if(result != null && result != DBNull.Value)
					throw new DataConstraintException(context.Source.Driver.Name, 0, DataConstraintKind.ForeignKey,
						$"{property.Entity.QualifiedName}.{property.Name}", null,
						target.Name, property.Links.Select(link => link.ForeignKey.GetFieldName()).ToArray(),
						property.Entity.GetTableName(), property.Links.Select(link => link.GetAnchors() is [var anchor] ? anchor.GetFieldName() : link.Anchor).ToArray());
			}
			catch(Exception exception)
			{
				await DataSession.ReleaseAfterFailureAsync(command, exception).ConfigureAwait(false);
				throw;
			}

			await command.DisposeAsync().ConfigureAwait(false);
		}

		private static SelectStatement CreateCheck(Aliaser aliaser, DeleteStatement deletion, TableIdentifier target, IDataEntityComplexProperty property)
		{
			var reference = new TableIdentifier(property.Entity, aliaser.Generate());
			var references = new SelectStatement(reference);
			references.Select.Members.Add(Expression.Constant(1));
			var where = ConditionExpression.And();

			foreach(var link in property.Links)
			{
				string path = null;
				ISource source = reference;

				foreach(var anchor in link.GetAnchors())
				{
					if(anchor is IDataEntityComplexProperty navigation)
					{
						path = path == null ? navigation.Name : $"{path}.{navigation.Name}";
						source = references.Join(aliaser, source, navigation, path);
					}
					else
						where.Add(Expression.Equal(source.CreateField(anchor), target.CreateField(link.ForeignKey)));
				}
			}

			if(property.HasConstraints())
			{
				foreach(var constraint in property.Constraints)
				{
					var table = constraint.Actor == DataAssociationConstraintActor.Principal ? reference : target;
					where.Add(Expression.Equal(table.CreateField(table.Entity.Properties[constraint.Name]), property.GetConstraintValue(constraint)));
				}
			}

			references.Where = where;

			//复用实际删除语句的来源及条件，保留批量条件、导航过滤与级联范围。
			var candidates = new SelectStatement();
			foreach(var source in deletion.From)
				candidates.From.Add(source);

			candidates.Select.Members.Add(Expression.Constant(1));
			candidates.Where = ConditionExpression.And(deletion.Where, Expression.Exists(references));

			var check = new SelectStatement { Where = Expression.Exists(candidates) };
			check.Select.Members.Add(Expression.Constant(1));

			foreach(var parameter in deletion.Parameters)
				check.Parameters.Add(parameter);
			foreach(var slot in deletion.Slots)
				check.Slots.Add(slot);

			return check;
		}
	}
	#endregion
}
