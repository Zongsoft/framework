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

using MySqlConnector;

using Zongsoft.Data.Common;
using Zongsoft.Data.Features;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Exploring;

namespace Zongsoft.Data.MySql;

internal sealed class MySqlProberFeature : ProberFeature
{
	#region 公共方法
	public override ValueTask<IReadOnlyList<Field>> ProbeAsync(IDataSource source, IDataCommand command, CancellationToken cancellation = default) =>
		command.Mutability == DataCommandMutability.None ? this.ProbeTextAsync(source, command, "?", cancellation) : default;

	public override async ValueTask<Procedure> ProbeAsync(IDataSource source, DataCommandMutability? mutability, string script, IReadOnlyList<Procedure.Parameter> parameters, CancellationToken cancellation = default)
	{
		var detected = new List<Procedure.Parameter>();
		var query = Analyze(script, mutability == DataCommandMutability.None, detected, cancellation);
		var resolved = ResolveParameters(parameters, detected, "@?", StringComparer.OrdinalIgnoreCase, "?");
		var fields = query == null ? null : await GetFieldsAsync(source, query, resolved, cancellation).ConfigureAwait(false);
		return new(resolved, fields) { Mutability = mutability };
	}
	#endregion

	#region 内部方法
	// 普通命令允许批次与写操作，只校验 MySqlConnector 不能正确混用的两类占位符。
	internal static void ValidateParameters(string script)
	{
		if(script != null && script.Contains('?'))
			Analyze(script, false, null, CancellationToken.None);
	}
	#endregion

	#region 私有方法
	private static string Analyze(string script, bool canProbe, List<Procedure.Parameter> parameters, CancellationToken cancellation)
	{
		if(parameters != null && script.Contains('\0'))
			throw UnsupportedScript();

		bool? positional = null;
		var index = 0;
		var depth = 0;
		var queryDepth = -1;
		var select = false;
		var end = script.Length;
		var limit = Limit.None;
		ReadOnlySpan<char> previous = default;

		foreach(var token in new Scanner(script, parameters != null).ScanTokens(cancellation))
		{
			var text = script.AsSpan()[token.Range];
			if(token.IsParameter)
			{
				var anonymous = text.Length == 1;
				if(positional.HasValue && positional.Value != anonymous)
					throw InvalidParameter("?");

				positional = anonymous;
				if(anonymous)
					parameters?.Add(new($"p{++index}", DataType.Object) { Alias = "?" });
				else
					parameters?.Add(new(text[1..].ToString(), DataType.Object));
			}

			if(!canProbe)
				continue;

			if(text is ";")
			{
				end = Math.Min(end, token.Range.Start.Value);
				continue;
			}

			// 只接受完整的 LIMIT count、LIMIT offset,count 或 LIMIT count OFFSET offset。
			// 内层分页保留原文，其中的参数不能用 NULL 代替。
			if(limit != Limit.None)
			{
				if(text is ")" && depth > 0 && limit is Limit.Separator or Limit.Complete)
					limit = Limit.None;
				else
				{
					var number = token.IsParameter ? depth == 0 :
						ulong.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _);

					limit = limit switch
					{
						Limit.First when number => Limit.Separator,
						Limit.Separator when text is "," || Is(text, "OFFSET") => Limit.Second,
						Limit.Second when number => Limit.Complete,
						_ => Limit.Invalid,
					};

					canProbe = limit != Limit.Invalid;
					continue;
				}
			}

			var qualified = previous is ".";
			if(text is "(")
			{
				depth++;
				if(Is(previous, "GET_LOCK") || Is(previous, "RELEASE_LOCK") || Is(previous, "RELEASE_ALL_LOCKS") ||
					Is(previous, "SLEEP") || Is(previous, "BENCHMARK") || Is(previous, "LOAD_FILE"))
					canProbe = false;
			}
			else if(text is ")")
			{
				if(--depth < 0)
					canProbe = false;
			}
			else if(!qualified)
			{
				//前导括号决定查询主体所在的层级。WITH 中的子查询不能代替主体 SELECT
				if(queryDepth < 0)
				{
					queryDepth = depth;
					select = Is(text, "SELECT");
					canProbe = select || Is(text, "WITH");
				}
				else if(!select && depth == queryDepth)
				{
					if(Is(text, "SELECT"))
						select = true;
					else if(Is(text, "UPDATE") || Is(text, "DELETE") || Is(text, "INSERT") || Is(text, "REPLACE") || Is(text, "CALL"))
						canProbe = false;
				}

				if(Is(text, "LIMIT"))
				{
					if(depth == 0)
						end = token.Range.Start.Value;

					limit = Limit.First;
				}
				else if(Is(text, "INTO") || Is(text, "PROCEDURE") || Is(text, "SQL_CALC_FOUND_ROWS") ||
					Is(previous, "OFFSET") && (token.IsParameter || char.IsAsciiDigit(text[0])) ||
					text is "@@" || previous is ":" && text is "=" ||
					Is(previous, "FOR") && (Is(text, "UPDATE") || Is(text, "SHARE")) ||
					Is(previous, "LOCK") && Is(text, "IN"))
					canProbe = false;
			}

			previous = qualified ? default : text;
		}

		if(!canProbe || !select || depth != 0 || limit is Limit.First or Limit.Second)
			return null;

		// 换行终止可能存在的行注释，避免修改连接的 sql_select_limit。
		return string.Concat(script.AsSpan(0, end), "\nLIMIT 0");

		static bool Is(ReadOnlySpan<char> text, string keyword) => text.Equals(keyword, StringComparison.OrdinalIgnoreCase);
	}

	private enum Limit
	{
		None,
		First,
		Separator,
		Second,
		Complete,
		Invalid,
	}

	private static async ValueTask<Field[]> GetFieldsAsync(IDataSource source, string query, IReadOnlyList<Procedure.Parameter> parameters, CancellationToken cancellation)
	{
		await using var connection = (MySqlConnection)await DataConnectorManager.GetConnector(source).ConnectAsync(cancellation).ConfigureAwait(false);
		await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.Unspecified, true, cancellation).ConfigureAwait(false);
		await using var command = new MySqlCommand(query, connection, transaction);

		foreach(var item in parameters)
		{
			var name = string.IsNullOrEmpty(item.Alias) ? item.Name : item.Alias;
			var parameter = new MySqlParameter { ParameterName = name == "?" ? string.Empty : name, Value = DBNull.Value };
			if(item.Type != DataType.Object)
				parameter.DbType = item.Type.DbType;

			command.Parameters.Add(parameter);
		}

		Field[] fields;

		await using(var reader = await command.ExecuteReaderAsync(cancellation).ConfigureAwait(false))
		{
			var columns = reader.GetColumnSchema();
			fields = new Field[columns.Count];

			for(int i = 0; i < fields.Length; i++)
			{
				var column = columns[i];
				fields[i] = new(column.ColumnName, GetType(column))
				{
					Nullable = column.AllowDBNull,
					Length = column.ColumnSize,
					Precision = ToByte(column.NumericPrecision),
					Scale = ToByte(column.NumericScale),
				};
			}
		}

		await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
		return fields;

		static byte? ToByte(int? value) => value is >= 0 and <= byte.MaxValue ? (byte)value.Value : null;
	}

	private static DataType GetType(DbColumn column) => column.DataTypeName?.ToUpperInvariant() switch
	{
		"DATE" => DataType.Date,
		"TIME" => DataType.Time,
		"DATETIME" or "TIMESTAMP" => DataType.DateTime,
		"JSON" => DataType.Json,
		_ when column.DataType == typeof(byte[]) => DataType.Binary,
		_ => DataType.Get(column.DataType) ?? DataType.Object,
	};
	#endregion

	#region 嵌套子类
	private sealed class Scanner(string script, bool strict) : ScriptScanner(script, strict)
	{
		protected override bool IsLineComment(int index)
		{
			if(this.Script[index] == '#')
				return true;

			if(base.IsLineComment(index))
			{
				if(index + 2 >= this.Script.Length || char.IsWhiteSpace(this.Script[index + 2]))
					return true;
				if(this.Strict)
					throw UnsupportedScript();
			}

			if(this.Strict && this.Script[index] == '/' && this.Peek(index + 1) == '*' &&
			   (this.Peek(index + 2) == '!' || this.Script.AsSpan(index + 2).StartsWith("M!", StringComparison.OrdinalIgnoreCase)))
				throw UnsupportedScript();

			return false;
		}

		protected override bool IsName(char ch) => ch == '$' || base.IsName(ch);
		protected override bool ReadToken(ref int index)
		{
			var start = index;
			var ch = this.Script[index];
			var next = this.Peek(index + 1);

			if(ch == '@' && next is '@' or '>')
			{
				index += 2;
				return false;
			}

			var quoted = !this.Strict && ch == '@' && next is '\'' or '"' or '\x60';
			if(quoted)
				ch = this.Script[++index];

			if(ch is '\'' or '"' or '\x60')
			{
				index++;
				this.SkipQuoted(ref index, ch, !this.Strict && ch != '\x60');
				return quoted;
			}

			if(ch is '@' or '?')
			{
				index++;
				while(index < this.Script.Length && (this.IsName(this.Script[index]) || this.Script[index] is '.' or >= '\u0080'))
					index++;

				if(ch == '?' || index > start + 1)
					return true;
				if(this.Strict)
					throw UnsupportedScript();

				return false;
			}

			base.ReadToken(ref index);

			//数字尾点属于数值，不能把后续词项误判为限定名称
			if(this.Peek(index) == '.' && !this.Script.AsSpan(start, index - start).ContainsAnyExceptInRange('0', '9'))
				index++;

			return false;
		}
	}
	#endregion
}
