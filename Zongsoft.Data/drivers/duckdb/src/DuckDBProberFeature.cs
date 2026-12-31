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
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Runtime.InteropServices;

using DuckDB.NET.Data;
using DuckDB.NET.Native;

using Zongsoft.Data.Common;
using Zongsoft.Data.Features;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Exploring;

namespace Zongsoft.Data.DuckDB;

internal sealed class DuckDBProberFeature : ProberFeature
{
	#region 公共方法
	public override ValueTask<IReadOnlyList<Field>> ProbeAsync(IDataSource source, IDataCommand command, CancellationToken cancellation = default) =>
		this.ProbeTextAsync(source, command, cancellation);

	public override async ValueTask<Procedure> ProbeAsync(IDataSource source, DataCommandMutability? mutability, string script, IReadOnlyList<Procedure.Parameter> parameters, CancellationToken cancellation = default)
	{
		if(script.Contains('\0'))
			throw UnsupportedScript();

		await using var connection = await DataConnectorManager.GetConnector(source).ConnectAsync(cancellation).ConfigureAwait(false);
		var database = ((DuckDBConnection)connection).NativeConnection;
		var count = NativeMethods.ExtractStatements.DuckDBExtractStatements(database, script, out var statements);

		using(statements)
		{
			if(count == 0)
				throw new DataException(NativeMethods.ExtractStatements.DuckDBExtractStatementsError(statements));
			if(count != 1)
				throw UnsupportedScript();

			cancellation.ThrowIfCancellationRequested();
			var state = NativeMethods.ExtractStatements.DuckDBPrepareExtractedStatement(database, statements, 0, out var statement);

			using(statement)
			{
				if(state != DuckDBState.Success)
					throw new DataException(NativeMethods.PreparedStatements.DuckDBPrepareError(statement));

				cancellation.ThrowIfCancellationRequested();
				var detected = new List<Procedure.Parameter>();
				var total = NativeMethods.PreparedStatements.DuckDBParams(statement);

				for(long i = 1; i <= total; i++)
				{
					var name = ReadName(ParameterName(statement, i));
					if(string.IsNullOrEmpty(name))
						throw InvalidParameter(name);

					var type = ParameterType(statement, i);
					var (precision, scale) = type == DuckDBType.Decimal ?
						GetDecimal(NativeMethods.PreparedStatements.DuckDBParamLogicalType(statement, i)) : default;

					detected.Add(new(name, GetType(type)) { Precision = precision, Scale = scale });
				}

				var resolved = ResolveParameters(parameters, detected, "$@", StringComparer.OrdinalIgnoreCase);
				var columnCount = ColumnCount(statement);

				// DuckDB 的预编译列也可能描述状态或影响行数，不能按列名推断是否返回数据。
				switch(NativeMethods.PreparedStatements.DuckDBPreparedStatementType(statement))
				{
					case DuckDBStatementType.Select:
					case DuckDBStatementType.Explain:
						break;
					case DuckDBStatementType.Insert:
					case DuckDBStatementType.Update:
					case DuckDBStatementType.Delete:
					case DuckDBStatementType.MergeInto:
						// 单列 BIGINT 也可能来自 RETURNING，留给实际查询确定。
						if(columnCount == 1 && ColumnType(statement, 0) == DuckDBType.BigInt)
							return new(resolved) { Mutability = mutability };
						break;
					case DuckDBStatementType.Create:
					case DuckDBStatementType.Alter:
					case DuckDBStatementType.Drop:
					case DuckDBStatementType.Transaction:
					case DuckDBStatementType.Set:
					case DuckDBStatementType.VariableSet:
						return new(resolved, []) { Mutability = mutability };
					default:
						return new(resolved) { Mutability = mutability };
				}

				var fields = new Field[columnCount];

				for(int i = 0; i < fields.Length; i++)
				{
					cancellation.ThrowIfCancellationRequested();
					var type = ColumnType(statement, i);

					// 参数尚未定型时，预编译可能只返回一列无效类型的占位结果。
					if(type == DuckDBType.Invalid)
						return new(resolved) { Mutability = mutability };

					var (precision, scale) = type == DuckDBType.Decimal ? GetDecimal(ColumnLogicalType(statement, i)) : default;
					fields[i] = new(ReadName(ColumnName(statement, i)), GetType(type)) { Precision = precision, Scale = scale };
				}

				return new(resolved, fields) { Mutability = mutability };
			}
		}
	}
	#endregion

	#region 私有方法
	private static (byte? Precision, byte? Scale) GetDecimal(DuckDBLogicalType type)
	{
		using(type)
			return type.IsInvalid ? default : (NativeMethods.LogicalType.DuckDBDecimalWidth(type), NativeMethods.LogicalType.DuckDBDecimalScale(type));
	}

	private static string ReadName(IntPtr pointer)
	{
		try
		{
			return Marshal.PtrToStringUTF8(pointer);
		}
		finally
		{
			NativeMethods.Helpers.DuckDBFree(pointer);
		}
	}

	private static DataType GetType(DuckDBType type) => type switch
	{
		DuckDBType.Boolean => DataType.Boolean,
		DuckDBType.TinyInt => DataType.SByte,
		DuckDBType.SmallInt => DataType.Int16,
		DuckDBType.Integer => DataType.Int32,
		DuckDBType.BigInt => DataType.Int64,
		DuckDBType.UnsignedTinyInt => DataType.Byte,
		DuckDBType.UnsignedSmallInt => DataType.UInt16,
		DuckDBType.UnsignedInteger => DataType.UInt32,
		DuckDBType.UnsignedBigInt => DataType.UInt64,
		DuckDBType.Float => DataType.Single,
		DuckDBType.Double => DataType.Double,
		DuckDBType.Decimal => DataType.Decimal,
		DuckDBType.Timestamp or DuckDBType.TimestampS or DuckDBType.TimestampMs or DuckDBType.TimestampNs => DataType.DateTime,
		DuckDBType.TimestampTz => DataType.DateTimeOffset,
		DuckDBType.Time => DataType.Time,
		DuckDBType.Date => DataType.Date,
		DuckDBType.Varchar or DuckDBType.Enum => DataType.String,
		DuckDBType.Uuid => DataType.Guid,
		DuckDBType.Blob => DataType.Binary,
		_ => DataType.Object,
	};
	#endregion

	#region 原生方法
	// 绑定库未公开这些预编译元数据函数。名称由 DuckDB 分配，读取后通过 duckdb_free 释放。
	[DllImport("duckdb", EntryPoint = "duckdb_parameter_name", CallingConvention = CallingConvention.Cdecl)]
	private static extern IntPtr ParameterName(DuckDBPreparedStatement statement, long index);
	[DllImport("duckdb", EntryPoint = "duckdb_param_type", CallingConvention = CallingConvention.Cdecl)]
	private static extern DuckDBType ParameterType(DuckDBPreparedStatement statement, long index);
	[DllImport("duckdb", EntryPoint = "duckdb_prepared_statement_column_count", CallingConvention = CallingConvention.Cdecl)]
	private static extern long ColumnCount(DuckDBPreparedStatement statement);
	[DllImport("duckdb", EntryPoint = "duckdb_prepared_statement_column_name", CallingConvention = CallingConvention.Cdecl)]
	private static extern IntPtr ColumnName(DuckDBPreparedStatement statement, long index);
	[DllImport("duckdb", EntryPoint = "duckdb_prepared_statement_column_type", CallingConvention = CallingConvention.Cdecl)]
	private static extern DuckDBType ColumnType(DuckDBPreparedStatement statement, long index);
	[DllImport("duckdb", EntryPoint = "duckdb_prepared_statement_column_logical_type", CallingConvention = CallingConvention.Cdecl)]
	private static extern DuckDBLogicalType ColumnLogicalType(DuckDBPreparedStatement statement, long index);
	#endregion
}
