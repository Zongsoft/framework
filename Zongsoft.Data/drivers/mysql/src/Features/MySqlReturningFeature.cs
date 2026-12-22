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
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;

using Zongsoft.Data.Common;
using Zongsoft.Data.Features;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.MySql.Features;

internal sealed class MySqlReturningFeature : ReturningFeature
{
	#region 重写方法
	public override bool Supports(DataAccessMethod method, ReturningKind kind) =>
		method is DataAccessMethod.Update or DataAccessMethod.Delete && base.Supports(method, kind);

	protected override async ValueTask<bool> OnExecuteAsync(IDataMutateContext context, IMutateStatement mutation,
		Func<CancellationToken, ValueTask<bool>> execute,
		Func<DbDataReader, CancellationToken, ValueTask<bool>> populate, CancellationToken cancellation)
	{
		if(mutation is not MutateStatement statement || statement is not (UpdateStatement or DeleteStatement))
			throw new NotSupportedException();

		Validate(statement);

		if(context.Source.Features.Get<ITransactionFeature>()?.Suppressed == true)
			throw new NotSupportedException();

		var acquire = context.GetFeature<Func<bool, CancellationToken, ValueTask<DataSession.ConnectionLease>>>() ?? throw new InvalidOperationException();
		await using var lease = await acquire(false, cancellation);
		if(lease.Transaction == null)
			throw new NotSupportedException();

		var returning = statement.Returning;
		var where = statement.Where;
		var keys = statement.Entity.Key;
		var selection = new SelectStatement(statement.Table) { Where = where };

		foreach(var source in statement.From)
		{
			if(source != statement.Table)
				selection.From.Add(source);

			if(statement is UpdateStatement && source is JoinClause join)
				selection.Where = ConditionExpression.And(selection.Where, join.Conditions);
		}

		for(int i = 0; i < keys.Length; i++)
			selection.Select.Members.Add(statement.Table.CreateField(keys[i], $"__key{i}"));

		var older = returning.Members.Where(member => member.Kind == ReturningKind.Older).ToArray();
		for(int i = 0; i < older.Length; i++)
			selection.Select.Members.Add(new FieldIdentifier(older[i].Field.Table, older[i].Field.Name, $"__value{i}"));

		selection.Select.IsDistinct = true;
		var visitor = new ParameterVisitor();
		visitor.Visit(selection);

		foreach(var parameter in visitor.Parameters)
			selection.Parameters.Add(parameter);

		var temporary = TableDefinition.Temporary();
		var name = Quote(temporary.Name);
		var fields = keys.Select((_, index) => Quote($"__key{index}")).ToArray();
		var created = false;
		DbCommand command = null;
		DbDataReader reader = null;
		Exception cause = null;
		List<Exception> failures = null;

		try
		{
			await VerifyTablesAsync();
			command = context.Source.Driver.CreateCommand(context, selection);
			command.Connection = lease.Connection;
			command.Transaction = lease.Transaction;
			StatementSlotter.Evaluate(context, selection, command);
			await selection.BindAsync(context, command, cancellation);

			foreach(var parameter in selection.Parameters)
				parameter.Value = command.Parameters[parameter.Name].Value;

			var text = command.CommandText.TrimEnd().TrimEnd(';');
			created = true;
			command.CommandText = $"CREATE TEMPORARY TABLE {name} (PRIMARY KEY ({string.Join(',', fields)})) ENGINE=InnoDB AS {text} LIMIT 0;";
			await MySqlDriver.ExecuteAsync(context, lease, command.ExecuteNonQueryAsync, cancellation);
			command.CommandText = $"INSERT INTO {name} {text} FOR UPDATE;";
			var count = await MySqlDriver.ExecuteAsync(context, lease, command.ExecuteNonQueryAsync, cancellation);
			await CloseCommandAsync();

			if(count == 0)
				return false;

			//锁定读取持有元数据锁后再次核实引擎，防止检查与读取之间发生表转换
			await VerifyTablesAsync();

			var stable = new SelectStatement(temporary.Identifier("K"));
			var condition = ConditionExpression.And();

			for(int i = 0; i < keys.Length; i++)
			{
				var field = stable.Table.CreateField($"__key{i}");
				stable.Select.Members.Add(field);
				condition.Add(Expression.Equal(field, statement.Table.CreateField(keys[i])));
			}

			stable.Where = condition;
			statement.Where = Expression.Exists(stable);
			statement.Returning = null;
			await execute(cancellation);

			var query = new SelectStatement(stable.Table);
			if(statement is UpdateStatement)
			{
				var join = new JoinClause(string.Empty, statement.Table, JoinType.Inner);
				join.Conditions.Add(condition);
				query.From.Add(join);
				query.Select.Members.Add(new AggregateExpression(DataAggregateFunction.Count, false, Expression.Constant(1)));

				command = context.Source.Driver.CreateCommand(context, query);
				command.Connection = lease.Connection;
				command.Transaction = lease.Transaction;

				if(Convert.ToInt64(await MySqlDriver.ExecuteAsync(context, lease, command.ExecuteScalarAsync, cancellation)) != count)
					throw new NotSupportedException();

				await CloseCommandAsync();
				query.Select.Members.Clear();

				foreach(var member in returning.Members)
				{
					if(member.Kind == ReturningKind.Newer)
						query.Select.Members.Add(member.Field);
				}
			}

			for(int i = 0; i < older.Length; i++)
				query.Select.Members.Add(stable.Table.CreateField($"__value{i}", older[i].Field.Alias ?? older[i].Field.Name));

			statement.Returning = returning;
			command = context.Source.Driver.CreateCommand(context, query);
			command.Connection = lease.Connection;
			command.Transaction = lease.Transaction;
			reader = await MySqlDriver.ExecuteAsync(context, lease, command.ExecuteReaderAsync, cancellation);

			// 读取器观察自己的读取错误。临时表清理完毕后才归还外层租约。
			if(context.GetFeature<Func<DataSession.ConnectionLease, DbDataReader, DbDataReader>>() is { } borrow)
				reader = borrow(lease, reader);

			await populate(reader, cancellation);
			return true;
		}
		catch(Exception exception)
		{
			cause = exception;
			throw;
		}
		finally
		{
			statement.Where = where;
			statement.Returning = returning;

			// 先关闭读取器和当前命令，再在同一连接上删除临时表。每一步都保留原有故障。
			await ReleaseAsync(reader);
			await ReleaseAsync(command);

			if(created)
			{
				DbCommand drop = null;

				try
				{
					drop = context.Source.Driver.CreateCommand($"DROP TEMPORARY TABLE IF EXISTS {name};");
					drop.Connection = lease.Connection;
					drop.Transaction = lease.Transaction;
					await MySqlDriver.ExecuteAsync(context, lease, drop.ExecuteNonQueryAsync, CancellationToken.None);
				}
				catch(Exception exception)
				{
					AddFailure(exception);
				}

				await ReleaseAsync(drop);
			}

			if(failures != null)
			{
				if(cause != null)
					failures.Insert(0, cause);

				if(failures.Count == 1)
					ExceptionDispatchInfo.Throw(failures[0]);

				throw new AggregateException(failures);
			}
		}

		async ValueTask VerifyTablesAsync()
		{
			var tables = statement.From
				.Select(source => source is JoinClause join ? join.Target : source)
				.OfType<TableIdentifier>()
				.Select(table => table.Name)
				.Distinct(StringComparer.OrdinalIgnoreCase);

			foreach(var table in tables)
			{
				command = context.Source.Driver.CreateCommand("SELECT ENGINE FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME=@name;");
				command.Connection = lease.Connection;
				command.Transaction = lease.Transaction;

				var parameter = command.CreateParameter();
				parameter.ParameterName = "name";
				parameter.Value = table;
				command.Parameters.Add(parameter);

				var engine = await MySqlDriver.ExecuteAsync(context, lease, command.ExecuteScalarAsync, cancellation);

				if(engine is not string engineName || !string.Equals(engineName, "InnoDB", StringComparison.OrdinalIgnoreCase))
					throw new NotSupportedException();

				await CloseCommandAsync();
			}
		}

		ValueTask CloseCommandAsync()
		{
			var current = command;
			command = null;
			return current.DisposeAsync();
		}

		void AddFailure(Exception exception)
		{
			if(!ReferenceEquals(exception, cause) && failures?.Contains(exception, ReferenceEqualityComparer.Instance) != true)
				(failures ??= []).Add(exception);
		}

		async ValueTask ReleaseAsync(IAsyncDisposable resource)
		{
			if(resource == null)
				return;

			try
			{
				await resource.DisposeAsync();
			}
			catch(Exception exception)
			{
				AddFailure(exception);
			}
		}
	}
	#endregion

	#region 验证方法
	private static void Validate(IStatementBase statement)
	{
		if(statement is IMutateStatement mutation)
		{
			if(mutation.Table.Entity.Key == null || mutation.Table.Entity.Key.Length == 0)
				throw new NotSupportedException();

			if(statement is UpdateStatement update && update.Fields.Any(field => field.Field.Token.Property.IsPrimaryKey()))
				throw new NotSupportedException();
		}

		if(statement.HasSlaves)
		{
			foreach(var slave in statement.Slaves)
				Validate(slave);
		}
	}
	#endregion

	#region 辅助方法
	private static string Quote(string name) => "`" + name.Replace("`", "``") + "`";
	#endregion

	#region 嵌套子类
	private sealed class ParameterVisitor : MySqlExpressionVisitor
	{
		public HashSet<ParameterExpression> Parameters { get; } = [];

		protected override void VisitParameter(ExpressionVisitorContext context, ParameterExpression parameter)
		{
			this.Parameters.Add(parameter);
			base.VisitParameter(context, parameter);
		}
	}
	#endregion
}
