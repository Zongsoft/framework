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

using InfluxDB3.Client;
using InfluxDB3.Client.Config;

namespace Zongsoft.Data.Influx.Common;

public class InfluxConnection : DbConnection
{
	private ConnectionState _state;
	private InfluxDBClient _client;
	private ClientConfig _configuration;
	private readonly InfluxConnectionStringBuilder _builder;

	public InfluxConnection(string connectionString = null) => _builder = new(connectionString);

	#region 重写属性
	public override string ConnectionString
	{
		get => _builder.ConnectionString;
		set => _builder.ConnectionString = value;
	}
	public override string Database => _builder.Database;
	public override string DataSource => _builder.Server;
	public override string ServerVersion => string.Empty;
	public override ConnectionState State => _state;
	#endregion
	#region 内部属性
	internal InfluxDBClient Client => _client;
	internal ClientConfig Configuration => _configuration;
	#endregion

	#region 重写方法
	public override void Open() => throw new NotSupportedException();
	public override Task OpenAsync(CancellationToken cancellation)
	{
		cancellation.ThrowIfCancellationRequested();
		if(_client != null)
			return Task.CompletedTask;

		_state = ConnectionState.Connecting;
		_configuration = _builder.GetConfiguration();
		_client ??= new InfluxDBClient(_configuration);
		_state = ConnectionState.Open;
		return Task.CompletedTask;
	}

	public override void Close()
	{
		_client?.Dispose();
		_client = null;
		_state = ConnectionState.Closed;
	}

	public override Task CloseAsync()
	{
		this.Close();
		return Task.CompletedTask;
	}

	public override ValueTask DisposeAsync()
	{
		this.Dispose();
		return ValueTask.CompletedTask;
	}

	protected override void Dispose(bool disposing)
	{
		if(disposing)
			this.Close();
		base.Dispose(disposing);
	}

	protected override DbCommand CreateDbCommand() => new InfluxCommand(this, string.Empty);
	public override void ChangeDatabase(string database) => _builder.Database = database;
	protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => throw new NotSupportedException();
	#endregion
}
