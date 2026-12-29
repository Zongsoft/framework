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
using System.Data.Common;
using System.Threading.Tasks;
using System.Collections.Generic;

using InfluxDB3.Client;
using InfluxDB3.Client.Write;

using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Influx.Common;

public class InfluxCommand : DbCommand
{
	#region 构造函数
	public InfluxCommand() : this(null, string.Empty) { }
	public InfluxCommand(string commandText, CommandType commandType = CommandType.Text) : this(null, commandText, commandType) { }
	public InfluxCommand(InfluxConnection connection, string commandText, CommandType commandType = CommandType.Text)
	{
		this.CommandText = commandText;
		this.CommandType = commandType;
		this.DbConnection = connection;
		this.DbParameterCollection = new InfluxParameterCollection();
	}
	#endregion

	#region 重写属性
	public override string CommandText { get; set; }
	public override int CommandTimeout { get; set; }
	public override CommandType CommandType { get; set; }
	public override bool DesignTimeVisible { get; set; }
	public override UpdateRowSource UpdatedRowSource { get; set; }
	protected override DbConnection DbConnection { get; set; }
	protected override DbParameterCollection DbParameterCollection { get; }
	protected override DbTransaction DbTransaction
	{
		get => null;
		set
		{
			if(value != null)
				throw new NotSupportedException();
		}
	}
	#endregion

	#region 内部属性
	internal InsertStatement Insertion { get; set; }
	internal InfluxDBClient Client => ((InfluxConnection)this.Connection).Client;
	#endregion

	#region 重写方法
	public override void Cancel() { }
	public override void Prepare() => throw new NotSupportedException();
	public override Task PrepareAsync(CancellationToken cancellation = default)
	{
		cancellation.ThrowIfCancellationRequested();
		return Task.CompletedTask;
	}
	protected override DbParameter CreateDbParameter() => new InfluxParameter();

	public override object ExecuteScalar() => throw new NotSupportedException();
	public override int ExecuteNonQuery() => throw new NotSupportedException();

	public override async Task<object> ExecuteScalarAsync(CancellationToken cancellation)
	{
		await using var reader = await this.ExecuteDbDataReaderAsync(CommandBehavior.SingleResult | CommandBehavior.SingleRow, cancellation).ConfigureAwait(false);
		return await reader.ReadAsync(cancellation).ConfigureAwait(false) ? reader.GetValue(0) : null;
	}

	/// <summary>异步写入插入语句中的数据点。</summary>
	/// <param name="cancellation">用于取消写入操作的令牌。</param>
	/// <returns>返回写入的数据点数量。</returns>
	public override async Task<int> ExecuteNonQueryAsync(CancellationToken cancellation)
	{
		cancellation.ThrowIfCancellationRequested();

		var statement = this.Insertion ?? throw new NotSupportedException();
		var width = statement.Fields.Count;

		if(width == 0 || statement.Values.Count == 0 || statement.Values.Count % width != 0)
			throw new DataException(Properties.Resources.InsertStatement_MissingFields_Message);

		var measurement = statement.Entity.GetTableName();
		var points = new List<PointData>(statement.Values.Count / width);

		for(int offset = 0; offset < statement.Values.Count; offset += width)
		{
			cancellation.ThrowIfCancellationRequested();

			var record = PointDataValues.Measurement(measurement);

			for(int i = 0; i < width; i++)
			{
				var value = statement.Values[offset + i] switch
				{
					ParameterExpression parameter => this.Parameters[parameter.Name].Value,
					ConstantExpression constant => constant.Value,
					_ => throw new NotSupportedException(),
				};

				InfluxUtility.SetValue(record, statement.Fields[i].Token.Property, value);
			}

			points.Add(InfluxUtility.GetPoint(record));
		}

		await this.Client.WritePointsAsync(points, null, null, null, cancellation).ConfigureAwait(false);
		return points.Count;
	}

	protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) => throw new NotSupportedException();

	/// <summary>执行 InfluxDB 查询并异步创建数据读取器。</summary>
	/// <param name="behavior">请求的命令执行行为。</param>
	/// <param name="cancellation">用于取消查询的令牌。</param>
	/// <returns>返回查询结果的读取器。</returns>
	/// <remarks>预读查询结果以取得列定义，并保留首行供调用方读取。</remarks>
	protected override async Task<DbDataReader> ExecuteDbDataReaderAsync(CommandBehavior behavior, CancellationToken cancellation)
	{
		cancellation.ThrowIfCancellationRequested();

		var batches = this.Client.QueryBatches(this.CommandText, InfluxDB3.Client.Query.QueryType.SQL, namedParameters: this.GetParameters());
		var reader = new InfluxDataReader(batches, cancellation);

		try
		{
			await reader.InitializeAsync(cancellation).ConfigureAwait(false);
			return reader;
		}
		catch
		{
			await reader.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}
	#endregion

	#region 私有方法
	private Dictionary<string, object> GetParameters()
	{
		if(this.Parameters.Count == 0)
			return null;

		var parameters = new Dictionary<string, object>(this.Parameters.Count, StringComparer.Ordinal);

		foreach(DbParameter parameter in this.Parameters)
			parameters.Add(InfluxUtility.GetParameterName(parameter.ParameterName), InfluxUtility.GetValue(parameter.Value));

		return parameters;
	}
	#endregion
}
