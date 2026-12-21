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
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.DuckDB;

public class DuckDBUpsertStatementVisitor : UpsertStatementVisitor
{
	#region 单例字段
	public static readonly DuckDBUpsertStatementVisitor Instance = new();
	#endregion

	#region 构造函数
	private DuckDBUpsertStatementVisitor() { }
	#endregion

	#region 重写方法
	protected override void OnVisit(ExpressionVisitorContext context, UpsertStatement statement)
	{
		if(statement.Fields == null || statement.Fields.Count == 0)
			throw new DataException(Properties.Resources.UpsertStatement_MissingFields_Message);

		var index = 0;

		context.Write("INSERT INTO ");
		context.Write(context.Dialect.GetIdentifier(statement.Table));
		context.Write(" (");

		foreach(var field in statement.Fields)
		{
			if(index++ > 0)
				context.Write(",");

			context.Write(context.Dialect.GetIdentifier(field.Name));
		}

		index = 0;
		context.WriteLine(") VALUES ");

		foreach(var value in statement.Values)
		{
			if(index++ > 0)
				context.Write(",");

			if((index - 1) % statement.Fields.Count == 0)
				context.Write("(");

			var parenthesisRequired = value is IStatementBase;

			if(parenthesisRequired)
				context.Write("(");

			context.Visit(value);

			if(parenthesisRequired)
				context.Write(")");

			if(index % statement.Fields.Count == 0)
				context.Write(")");
		}

		context.Write(" ON CONFLICT ");

		if(statement.Options.ConstraintIgnored || !statement.Table.Entity.HasKey)
		{
			context.WriteLine("DO NOTHING");
			return;
		}

		context.Write("(");

		for(int i = 0; i < statement.Table.Entity.Key.Length; i++)
		{
			if(i > 0)
				context.Write(',');

			context.Write(context.Dialect.GetIdentifier(statement.Table.Entity.Key[i].GetFieldName()));
		}

		index = 0;
		if(statement.Updation.Count > 0)
		{
			context.WriteLine(") DO UPDATE SET");

			foreach(var item in statement.Updation)
			{
				if(index++ > 0)
					context.Write(",");

				context.Write(context.Dialect.GetIdentifier(item.Field));
				context.Write("=");

				var parenthesisRequired = item.Value is IStatementBase;

				if(parenthesisRequired)
					context.Write("(");

				if(item.Value != null)
					context.Visit(item.Value);
				else
				{
					context.Write("EXCLUDED.");
					context.Write(context.Dialect.GetIdentifier(item.Field.Name));
				}

				if(parenthesisRequired)
					context.Write(")");
			}
		}
		else
		{
			foreach(var field in statement.Fields)
			{
				//忽略不可变字段和序列字段
				if(field.Token.Property is Metadata.IDataEntitySimplexProperty simplex && (simplex.Immutable || simplex.Sequence != null))
					continue;

				if(index++ == 0)
					context.WriteLine(") DO UPDATE SET");
				else
					context.Write(",");

				var fieldName = context.Dialect.GetIdentifier(field.Name);
				context.Write($"{fieldName}=EXCLUDED.{fieldName}");
			}

			if(index == 0)
				context.Write(") DO NOTHING");
		}
	}

	protected override void VisitReturning(ExpressionVisitorContext context, ReturningClause clause)
	{
		var members = clause.Members.Where(member => member.Kind == ReturningKind.Newer).ToArray();
		base.VisitReturning(context, clause.Table == null ? new ReturningClause(members) : new ReturningClause(clause.Table, members));
	}
	#endregion
}
