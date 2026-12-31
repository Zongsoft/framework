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
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Collections.ObjectModel;

using Zongsoft.Data.Common;
using Zongsoft.Data.Exploring;

namespace Zongsoft.Data;

/// <summary>提供当前结果集的字段描述。</summary>
public static class DataReaderExtension
{
	#region 公共方法
	/// <summary>按列顺序获取当前结果集的字段，不移动读取器。</summary>
	/// <param name="reader">当前读取器。</param>
	/// <param name="cancellation">取消令牌。</param>
	/// <returns>当前结果集的字段。</returns>
	public static ValueTask<IReadOnlyList<Field>> GetFieldsAsync(this DbDataReader reader, CancellationToken cancellation = default) =>
		GetFieldsAsync(reader, null, cancellation);

	/// <summary>使用指定的转换方法获取当前结果集的字段，不移动读取器。</summary>
	/// <param name="reader">当前读取器。</param>
	/// <param name="converter">列转换方法。未指定时使用会话驱动的转换方法。返回空值的列按通用规则转换。</param>
	/// <param name="cancellation">取消令牌。</param>
	/// <returns>按列顺序排列的字段，允许重名。</returns>
	public static async ValueTask<IReadOnlyList<Field>> GetFieldsAsync(this DbDataReader reader, Func<DbColumn, Field> converter, CancellationToken cancellation = default)
	{
		ArgumentNullException.ThrowIfNull(reader);

		var columns = await DataSession.GetColumnSchemaAsync(reader, cancellation).ConfigureAwait(false);
		if(columns.Count == 0)
			return [];

		converter ??= DataSession.GetFieldConverter(reader);
		var fields = new Field[columns.Count];

		for(int i = 0; i < fields.Length; i++)
		{
			cancellation.ThrowIfCancellationRequested();
			fields[i] = converter?.Invoke(columns[i]) ?? columns[i].ToField();
		}

		return fields;
	}

	/// <summary>将列元数据转换为字段描述。</summary>
	/// <param name="column">列元数据。</param>
	/// <param name="type">驱动确定的数据类型，未指定时按列的 CLR 类型推断。</param>
	/// <returns>字段描述。</returns>
	public static Field ToField(this DbColumn column, DataType type = null)
	{
		ArgumentNullException.ThrowIfNull(column);

		type ??= DataType.Get(column.DataType) ?? DataType.Object;
		return new Field(column.ColumnName, type)
		{
			Length = column.ColumnSize is >= 0 && type.DbType is DbType.String or DbType.AnsiString or
				DbType.StringFixedLength or DbType.AnsiStringFixedLength or DbType.Binary ? column.ColumnSize : null,
			Precision = ToByte(column.NumericPrecision),
			Scale = ToByte(column.NumericScale),
			Nullable = column.AllowDBNull,
		};

		static byte? ToByte(int? value) => value is >= 0 and <= byte.MaxValue ? (byte)value.Value : null;
	}
	#endregion

	#region 内部方法
	internal static async Task<ReadOnlyCollection<DbColumn>> GetSchemaAsync(DbDataReader reader, CancellationToken cancellation)
	{
		cancellation.ThrowIfCancellationRequested();
		if(reader.FieldCount == 0)
			return ReadOnlyCollection<DbColumn>.Empty;

		try
		{
			var columns = await reader.GetColumnSchemaAsync(cancellation).ConfigureAwait(false);
			if(columns?.Count == reader.FieldCount)
				return columns;
		}
		catch(NotSupportedException) { }

		return GetBasicSchema(reader);
	}

	internal static ReadOnlyCollection<DbColumn> GetBasicSchema(DbDataReader reader)
	{
		var columns = new DbColumn[reader.FieldCount];
		for(int i = 0; i < columns.Length; i++)
			columns[i] = new BasicColumn(reader, i);

		return Array.AsReadOnly(columns);
	}
	#endregion

	#region 嵌套子类
	private sealed class BasicColumn : DbColumn
	{
		public BasicColumn(DbDataReader reader, int ordinal)
		{
			this.ColumnOrdinal = ordinal;
			this.ColumnName = reader.GetName(ordinal);
			this.DataType = reader.GetFieldType(ordinal);

			try { this.DataTypeName = reader.GetDataTypeName(ordinal); }
			catch(NotSupportedException) { }
		}
	}
	#endregion
}
