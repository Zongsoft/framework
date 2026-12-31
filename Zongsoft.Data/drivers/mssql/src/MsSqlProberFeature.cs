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
using System.Text;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Microsoft.Data.SqlClient;

using Zongsoft.Data.Common;
using Zongsoft.Data.Features;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Exploring;

namespace Zongsoft.Data.MsSql;

internal sealed class MsSqlProberFeature : ProberFeature
{
	#region 公共方法
	public override async ValueTask<Procedure> ProbeAsync(IDataSource source, DataCommandMutability? mutability, string script, IReadOnlyList<Procedure.Parameter> parameters, CancellationToken cancellation = default)
	{
		await using var connection = await DataConnectorManager.GetConnector(source).ConnectAsync(cancellation).ConfigureAwait(false);
		var declarations = new StringBuilder();
		var result = new List<Procedure.Parameter>(parameters);
		var dialect = MsSqlDriver.Instance.Visitor.Dialect;

		foreach(var parameter in parameters)
		{
			var name = (string.IsNullOrEmpty(parameter.Alias) ? parameter.Name : parameter.Alias).TrimStart('@');
			if(string.IsNullOrWhiteSpace(name))
				throw InvalidParameter(parameter.Name);

			var type = dialect.GetDataType(parameter.Type, parameter.Length ?? 0, parameter.Precision ?? 0, parameter.Scale ?? 0);
			Append(declarations, name, type);
		}

		// 参数推断失败时不能返回部分声明。原生诊断保留在内部异常中。
		try
		{
			await using var command = Describe(connection, "sys.sp_describe_undeclared_parameters", script, declarations);
			await using var reader = await command.ExecuteReaderAsync(cancellation).ConfigureAwait(false);

			while(await reader.ReadAsync(cancellation).ConfigureAwait(false))
			{
				var name = ((string)reader["name"]).TrimStart('@');
				var id = GetTypeId(reader["suggested_system_type_id"]);
				var type = GetType(id);
				var direction = reader["suggested_is_output"] is true ?
					reader["suggested_is_input"] is true ? ParameterDirection.InputOutput : ParameterDirection.Output :
					ParameterDirection.Input;

				result.Add(new(name, type, direction)
				{
					Length = GetLength(id, reader["suggested_max_length"]),
					Precision = reader["suggested_precision"] as byte?,
					Scale = reader["suggested_scale"] as byte?,
				});

				if(reader["suggested_system_type_name"] is not string declaration)
					throw new ArgumentException(Properties.Resources.Prober_ParameterDeclarationRequired_Message, nameof(parameters));

				Append(declarations, name, declaration);
			}
		}
		catch(SqlException exception) when(exception.Number is 11502 or 11503 or 11506 or 11507 or 11508 or 11521 or 11522)
		{
			throw new ArgumentException(Properties.Resources.Prober_ParameterDeclarationRequired_Message, nameof(parameters), exception);
		}

		await using var describe = Describe(connection, "sys.sp_describe_first_result_set", script, declarations);
		return new(result, await ReadFieldsAsync(describe, false, cancellation).ConfigureAwait(false)) { Mutability = mutability };
	}

	public override async ValueTask<IReadOnlyList<Field>> ProbeAsync(IDataSource source, IDataCommand command, CancellationToken cancellation = default)
	{
		if(command.Type == DataCommandType.Text)
			return await this.ProbeTextAsync(source, command, null, cancellation).ConfigureAwait(false);

		await using var connection = await DataConnectorManager.GetConnector(source).ConnectAsync(cancellation).ConfigureAwait(false);
		await using var query = connection.CreateCommand();
		query.CommandText = """
			SELECT name, system_type_id, max_length, precision, scale, is_nullable, error_type, error_message
			FROM sys.dm_exec_describe_first_result_set_for_object(OBJECT_ID(@name), 0)
			ORDER BY column_ordinal
			""";
		query.Parameters.Add(new SqlParameter("@name", string.IsNullOrEmpty(command.Alias) ? command.Name : command.Alias));
		return await ReadFieldsAsync(query, true, cancellation).ConfigureAwait(false);
	}
	#endregion

	#region 私有方法
	private static DbCommand Describe(DbConnection connection, string operation, string script, StringBuilder declarations)
	{
		var command = connection.CreateCommand();
		command.CommandType = CommandType.StoredProcedure;
		command.CommandText = operation;
		command.Parameters.Add(new SqlParameter("@tsql", SqlDbType.NVarChar, -1) { Value = script });

		if(declarations.Length > 0)
			command.Parameters.Add(new SqlParameter("@params", SqlDbType.NVarChar, -1) { Value = declarations.ToString() });

		return command;
	}

	private static void Append(StringBuilder declarations, string name, string type)
	{
		if(declarations.Length > 0)
			declarations.Append(',');

		declarations.Append('@').Append(name).Append(' ').Append(type);
	}

	private static async ValueTask<IReadOnlyList<Field>> ReadFieldsAsync(DbCommand command, bool procedure, CancellationToken cancellation)
	{
		var fields = new List<Field>();

		try
		{
			await using var reader = await command.ExecuteReaderAsync(cancellation).ConfigureAwait(false);

			while(await reader.ReadAsync(cancellation).ConfigureAwait(false))
			{
				if(procedure && reader["error_type"] is int error)
				{
					if(IsUnknownResult(error, true))
						return null;

					throw new DataException(reader["error_message"].ToString());
				}

				var id = GetTypeId(reader["system_type_id"]);
				fields.Add(new(reader["name"] as string, GetType(id))
				{
					Length = GetLength(id, reader["max_length"]),
					Precision = reader["precision"] as byte?,
					Scale = reader["scale"] as byte?,
					Nullable = reader["is_nullable"] as bool?,
				});
			}
		}
		catch(SqlException exception) when(IsUnknownResult(exception))
		{
			// 仅在参数已经确定且服务器明确无法静态描述结果时降级。
			return null;
		}

		return fields;
	}

	private static bool IsUnknownResult(SqlException exception)
	{
		foreach(SqlError error in exception.Errors)
		{
			if(!IsUnknownResult(error.Number, false))
				return false;
		}

		return exception.Errors.Count > 0;
	}

	// 对象描述返回 error_type，脚本描述抛出 SQL Server 错误号。
	private static bool IsUnknownResult(int code, bool objectError) => objectError ?
		code is >= 3 and <= 7 or >= 9 and <= 12 :
		code is >= 11509 and <= 11520 or >= 11523 and <= 11528;

	private static int GetTypeId(object id) => id is DBNull ? 0 : Convert.ToInt32(id);

	private static int? GetLength(int id, object value)
	{
		if(value is not short length || length < 0)
			return null;

		// text、ntext、image 的 max_length 可能是指针大小，不代表可绑定的数据长度。
		return id switch
		{
			231 or 239 => length / 2,
			165 or 167 or 173 or 175 or 189 => length,
			_ => null,
		};
	}

	private static DataType GetType(int id) => id switch
	{
		36 => DataType.Guid,
		40 => DataType.Date,
		41 => DataType.Time,
		42 => DataType.DateTime2,
		43 => DataType.DateTimeOffset,
		48 => DataType.Byte,
		52 => DataType.Int16,
		56 => DataType.Int32,
		58 or 61 => DataType.DateTime,
		59 => DataType.Single,
		60 or 122 => DataType.Currency,
		62 => DataType.Double,
		104 => DataType.Boolean,
		106 or 108 => DataType.Decimal,
		127 => DataType.Int64,
		34 or 165 or 173 or 189 => DataType.Binary,
		35 or 167 => DataType.AnsiString,
		175 => DataType.AnsiStringFixedLength,
		99 or 231 => DataType.String,
		239 => DataType.StringFixedLength,
		241 => DataType.Xml,
		_ => DataType.Object,
	};
	#endregion
}
