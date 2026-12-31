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
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Npgsql;

using Zongsoft.Data.Common;
using Zongsoft.Data.Features;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Exploring;

namespace Zongsoft.Data.PostgreSql;

internal sealed class PostgreSqlProberFeature : ProberFeature
{
	public override async ValueTask<Procedure> ProbeAsync(IDataSource source, DataCommandMutability? mutability, string script, IReadOnlyList<Procedure.Parameter> parameters, CancellationToken cancellation = default)
	{
		await using var connection = await DataConnectorManager.GetConnector(source).ConnectAsync(cancellation).ConfigureAwait(false);
		await using var command = new NpgsqlCommand(script, (NpgsqlConnection)connection);

		foreach(var item in parameters)
		{
			var name = string.IsNullOrEmpty(item.Alias) ? item.Name : item.Alias;
			var parameter = new NpgsqlParameter { ParameterName = name };
			PostgreSqlDriver.Instance.Setter.SetValue(parameter, DBNull.Value, item.Type);
			command.Parameters.Add(parameter);
		}

		// Npgsql 的 SchemaOnly 发送 Parse 和 Describe，不发送 Bind 或 Execute。
		try
		{
			await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SchemaOnly, cancellation).ConfigureAwait(false);
			var fields = await reader.GetFieldsAsync(PostgreSqlUtility.GetField, cancellation).ConfigureAwait(false);
			return new(parameters, fields) { Mutability = mutability };
		}
		catch(PostgresException exception) when(exception.SqlState == PostgresErrorCodes.IndeterminateDatatype)
		{
			return new(parameters) { Mutability = mutability };
		}
	}

	public override async ValueTask<IReadOnlyList<Field>> ProbeAsync(IDataSource source, IDataCommand command, CancellationToken cancellation = default)
	{
		if(command.Type == DataCommandType.Text)
			return await this.ProbeTextAsync(source, command, cancellation).ConfigureAwait(false);

		await using var connection = await DataConnectorManager.GetConnector(source).ConnectAsync(cancellation).ConfigureAwait(false);
		await using var query = connection.CreateCommand();
		query.CommandText = """
			SELECT p.prokind, p.proargnames[a.ordinal::int] AS name, t.typname
			FROM pg_catalog.pg_proc p
			LEFT JOIN LATERAL unnest(p.proallargtypes) WITH ORDINALITY AS a(typeid, ordinal)
			  ON p.proargmodes[a.ordinal::int] IN ('o','b','t')
			LEFT JOIN pg_catalog.pg_type t ON t.oid = a.typeid
			WHERE p.oid = pg_catalog.to_regproc(@name)
			ORDER BY a.ordinal
			""";
		query.Parameters.Add(new NpgsqlParameter("name", string.IsNullOrEmpty(command.Alias) ? command.Name : command.Alias));
		await using var reader = await query.ExecuteReaderAsync(cancellation).ConfigureAwait(false);
		var fields = new List<Field>();

		while(await reader.ReadAsync(cancellation).ConfigureAwait(false))
		{
			if(reader.IsDBNull(2))
				return reader.GetChar(0) == 'p' ? [] : null;

			if(reader.IsDBNull(1))
				return null;

			fields.Add(new(reader.GetString(1), PostgreSqlUtility.GetFieldType(reader.GetString(2))));
		}

		return fields.Count == 0 ? null : fields;
	}
}
