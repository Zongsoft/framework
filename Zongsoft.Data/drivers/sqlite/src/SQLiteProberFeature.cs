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
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using SQLitePCL;
using Microsoft.Data.Sqlite;

using Zongsoft.Data.Common;
using Zongsoft.Data.Features;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Exploring;

namespace Zongsoft.Data.SQLite;

internal sealed class SQLiteProberFeature : ProberFeature
{
	public override ValueTask<IReadOnlyList<Field>> ProbeAsync(IDataSource source, IDataCommand command, CancellationToken cancellation = default) =>
		this.ProbeTextAsync(source, command, cancellation);

	public override async ValueTask<Procedure> ProbeAsync(IDataSource source, DataCommandMutability? mutability, string script, IReadOnlyList<Procedure.Parameter> parameters, CancellationToken cancellation = default)
	{
		if(script.Contains('\0'))
			throw UnsupportedScript();

		await using var connection = await DataConnectorManager.GetConnector(source).ConnectAsync(cancellation).ConfigureAwait(false);
		var database = ((SqliteConnection)connection).Handle;

		// 部分 PRAGMA 在编译时就会改变连接状态，由 SQLite 的授权回调限制预编译操作。
		var status = raw.sqlite3_set_authorizer(database, Authorize, null);
		if(status != raw.SQLITE_OK)
			throw new SqliteException(raw.sqlite3_errmsg(database).utf8_to_string(), status);

		sqlite3_stmt statement;
		string tail;

		try
		{
			status = raw.sqlite3_prepare_v2(database, script, out statement, out tail);
		}
		finally
		{
			raw.sqlite3_set_authorizer(database, (delegate_authorizer)null, null);
		}

		using(statement)
		{
			if(status == raw.SQLITE_AUTH)
				throw UnsupportedScript();
			if(status != raw.SQLITE_OK)
				throw new SqliteException(raw.sqlite3_errmsg(database).utf8_to_string(), status);

			// 没有第二个分号时，只有空白和注释能保持前一语句完整。换行结束行注释。
			if(statement == null || statement.IsInvalid ||
			   !string.IsNullOrWhiteSpace(tail) && (tail.Contains(';') || raw.sqlite3_complete(";" + tail + "\n") != 1))
				throw UnsupportedScript();

			var detected = new List<Procedure.Parameter>();
			var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			var count = raw.sqlite3_bind_parameter_count(statement);

			for(int i = 1; i <= count; i++)
			{
				cancellation.ThrowIfCancellationRequested();
				var name = raw.sqlite3_bind_parameter_name(statement, i).utf8_to_string();

				if(string.IsNullOrEmpty(name) || name[0] == '?' || name.Length == 1 || !names.Add(name[1..]))
					throw InvalidParameter(name);

				detected.Add(new(name[1..], DataType.Object) { Alias = name });
			}

			var fields = new Field[raw.sqlite3_column_count(statement)];
			for(int i = 0; i < fields.Length; i++)
			{
				cancellation.ThrowIfCancellationRequested();
				var name = raw.sqlite3_column_name(statement, i).utf8_to_string();
				var type = raw.sqlite3_column_decltype(statement, i).utf8_to_string();
				fields[i] = GetField(name, type);
			}

			return new(ResolveParameters(parameters, detected, "@:$"), fields) { Mutability = mutability };
		}
	}

	private static int Authorize(object state, int action, utf8z first, utf8z second, utf8z database, utf8z trigger) => action switch
	{
		raw.SQLITE_SELECT or raw.SQLITE_READ or raw.SQLITE_FUNCTION or raw.SQLITE_RECURSIVE or
		raw.SQLITE_INSERT or raw.SQLITE_UPDATE or raw.SQLITE_DELETE => raw.SQLITE_OK,
		_ => raw.SQLITE_DENY,
	};

	internal static Field GetField(DbColumn column) =>
		column.ToField(GetDataType(column.DataTypeName?.ToUpperInvariant(), null, column));

	private static Field GetField(string name, string declaration)
	{
		if(string.IsNullOrWhiteSpace(declaration))
			return new(name, DataType.Object);

		var type = declaration.Trim().ToUpperInvariant();
		int? size = null;
		byte? scale = null;
		var start = type.IndexOf('(');

		if(start > 0 && type.EndsWith(')'))
		{
			var arguments = type.AsSpan(start + 1, type.Length - start - 2);
			var comma = arguments.IndexOf(',');
			if(int.TryParse(comma < 0 ? arguments : arguments[..comma], out var value) && value > 0)
				size = value;
			if(comma > 0 && byte.TryParse(arguments[(comma + 1)..], out var digits))
				scale = digits;

			type = type[..start].TrimEnd();
		}

		var dataType = GetDataType(type, size) ?? DataType.Object;

		return dataType.DbType switch
		{
			System.Data.DbType.String or System.Data.DbType.AnsiString or System.Data.DbType.Binary or
			System.Data.DbType.StringFixedLength or System.Data.DbType.AnsiStringFixedLength => new(name, dataType) { Length = size },
			System.Data.DbType.Decimal or System.Data.DbType.Double or System.Data.DbType.Single =>
				new(name, dataType) { Precision = size <= byte.MaxValue ? (byte?)size : null, Scale = scale },
			_ => new(name, dataType),
		};
	}

	private static DataType GetDataType(string type, int? size, DbColumn column = null) => type switch
	{
		"INTEGER" or "BIGINT" or "INT8" => DataType.Int64,
		"INT" or "MEDIUMINT" => DataType.Int32,
		"SMALLINT" or "INT2" => DataType.Int16,
		// 读取器只提供基础类型名称时无法区分 TINYINT 和 TINYINT(1)。
		"TINYINT" when column != null => DataType.Object,
		"TINYINT" => size == 1 ? DataType.Boolean : DataType.SByte,
		"UNSIGNED TINYINT" => DataType.Byte,
		"UNSIGNED SMALLINT" => DataType.UInt16,
		"UNSIGNED INT" or "UNSIGNED INTEGER" => DataType.UInt32,
		"UNSIGNED BIGINT" => DataType.UInt64,
		"REAL" or "DOUBLE" or "DOUBLE PRECISION" => DataType.Double,
		"FLOAT" => DataType.Single,
		"TEXT" or "NVARCHAR" or "CLOB" => DataType.String,
		"VARCHAR" => DataType.AnsiString,
		"CHAR" => DataType.AnsiStringFixedLength,
		"NCHAR" => DataType.StringFixedLength,
		// 无声明的表达式在零行或 NULL 时也会被提供程序标成 BLOB。
		"BLOB" when column?.IsExpression == true => DataType.Object,
		"BLOB" or "BINARY" or "VARBINARY" => DataType.Binary,
		"NUMERIC" or "DECIMAL" => DataType.Decimal,
		"BOOL" or "BOOLEAN" => DataType.Boolean,
		"DATE" => DataType.Date,
		"TIME" => DataType.Time,
		"DATETIME" => DataType.DateTime,
		_ => null,
	};
}
