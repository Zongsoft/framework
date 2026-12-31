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
		var resolved = GetParameters(script, parameters, cancellation);
		await using var connection = await DataConnectorManager.GetConnector(source).ConnectAsync(cancellation).ConfigureAwait(false);
		await using var command = new NpgsqlCommand(script, (NpgsqlConnection)connection);

		foreach(var item in resolved)
		{
			var name = string.IsNullOrEmpty(item.Alias) ? item.Name : item.Alias;
			var parameter = new NpgsqlParameter { ParameterName = name, Value = DBNull.Value };
			if(item.Type != DataType.Object)
				parameter.NpgsqlDbType = item.Type.GetDataType();

			command.Parameters.Add(parameter);
		}

		// Npgsql 的 SchemaOnly 发送 Parse 和 Describe，不发送 Bind 或 Execute。
		try
		{
			await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SchemaOnly, cancellation).ConfigureAwait(false);
			var columns = await reader.GetColumnSchemaAsync(cancellation).ConfigureAwait(false);
			var fields = new List<Field>(columns.Count);

			foreach(var column in columns)
			{
				fields.Add(new(column.ColumnName, GetType((column as Npgsql.Schema.NpgsqlDbColumn)?.PostgresType?.InternalName, column.DataType))
				{
					Nullable = column.AllowDBNull,
					Length = column.ColumnSize,
					Precision = ToByte(column.NumericPrecision),
					Scale = ToByte(column.NumericScale),
				});
			}

			return new(resolved, fields) { Mutability = mutability };
		}
		catch(PostgresException exception) when(exception.SqlState == PostgresErrorCodes.IndeterminateDatatype)
		{
			return new(resolved) { Mutability = mutability };
		}
	}

	public override async ValueTask<IReadOnlyList<Field>> ProbeAsync(IDataSource source, IDataCommand command, CancellationToken cancellation = default)
	{
		if(command.Type == DataCommandType.Text)
			return await this.ProbeTextAsync(source, command, null, cancellation).ConfigureAwait(false);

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

			fields.Add(new(reader.GetString(1), GetType(reader.GetString(2))));
		}

		return fields.Count == 0 ? null : fields;
	}

	private static IReadOnlyList<Procedure.Parameter> GetParameters(string script, IReadOnlyList<Procedure.Parameter> parameters, CancellationToken cancellation)
	{
		var detected = new List<Procedure.Parameter>();
		var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		foreach(var token in new Scanner(script).ScanParameters(cancellation))
		{
			var name = token[1..];
			if(names.Add(name))
				detected.Add(new(name, DataType.Object));
		}

		return ResolveParameters(parameters, detected, "@:", StringComparer.OrdinalIgnoreCase);
	}

	private static byte? ToByte(int? value) => value is >= 0 and <= byte.MaxValue ? (byte)value.Value : null;

	private static DataType GetType(string name, Type fallback = null)
	{
		if(name != null && name.StartsWith('_'))
		{
			var element = GetType(name[1..], fallback?.GetElementType());
			return DataType.Get($"{element.Name}[]");
		}

		return GetScalarType(name) ?? DataType.Get(fallback) ?? DataType.Object;
	}

	private static DataType GetScalarType(string type) => type switch
	{
		"bool" => DataType.Boolean,
		"int2" => DataType.Int16,
		"int4" => DataType.Int32,
		"int8" => DataType.Int64,
		"float4" => DataType.Single,
		"float8" => DataType.Double,
		"numeric" => DataType.Decimal,
		"text" or "varchar" or "bpchar" => DataType.String,
		"date" => DataType.Date,
		"time" => DataType.Time,
		"timestamp" => DataType.DateTime,
		"timestamptz" => DataType.DateTimeOffset,
		"bytea" => DataType.Binary,
		"uuid" => DataType.Guid,
		"json" or "jsonb" => DataType.Json,
		"xml" => DataType.Xml,
		"money" => DataType.Currency,
		_ => null,
	};

	#region 嵌套子类
	private sealed class Scanner(string script) : ScriptScanner(script, nested: true)
	{
		private int _brackets;

		protected override bool IsName(char ch) => ch == '$' || base.IsName(ch);

		protected override bool ReadToken(ref int index)
		{
			var ch = this.Script[index];
			var next = this.Peek(index + 1);

			if(ch == '$')
			{
				if(char.IsAsciiDigit(next) || !this.SkipDelimited(ref index))
					throw UnsupportedScript();

				return false;
			}

			if(ch == '[')
				_brackets++;
			else if(ch == ']' && _brackets > 0)
				_brackets--;
			else if(ch == ':' && next is ':' or '=' || ch == '@' && next is '@' or '>' or '?')
			{
				index += 2;
				return false;
			}
			else if(ch is '@' or ':' && !(ch == ':' && _brackets > 0 && char.IsAsciiDigit(next)))
			{
				//数组切片 items[1:3] 的上界不属于参数
				var start = ++index;
				while(index < this.Script.Length && (base.IsName(this.Script[index]) || this.Script[index] == '.'))
					index++;

				return index > start;
			}

			return base.ReadToken(ref index);
		}
	}
	#endregion
}
