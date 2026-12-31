using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Zongsoft.Data.MySql.Tests;

// 单连接 MySQL 4.1 协议回放。测试可单独应答特定语句，其他命令共用事务、保存点和错误处理。
internal sealed class MySqlReplay
{
	private NetworkStream _stream;
	private string _savepoint;

	private MySqlReplay(CancellationToken cancellation) => this.Cancellation = cancellation;

	public CancellationToken Cancellation { get; }
	public bool IsActive { get; private set; }
	public bool IsReadOnly { get; private set; }
	public int Commands { get; private set; }
	public int Commits { get; private set; }
	public int Rollbacks { get; private set; }
	public int Savepoints { get; private set; }
	public Func<CancellationToken, Task> Preparing { get; set; }

	public static async Task<MySqlReplay> RunAsync(int code, Func<Configuration.MySqlConnectionSettings, CancellationToken, Task> check,
		Func<MySqlReplay, string, Task<bool>> handle = null, Func<CancellationToken, Task> beforeError = null, Action<int> onSavepoint = null)
	{
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		timeout.CancelAfter(TimeSpan.FromSeconds(10));
		var settings = Configuration.MySqlConnectionSettingsDriver.Instance.GetSettings($"{nameof(MySqlReplay)}{Guid.NewGuid():N}",
			$"Server=127.0.0.1;Port={((IPEndPoint)listener.LocalEndpoint).Port};UserName=offline;Database=test;Pooling=false");
		var replay = new MySqlReplay(timeout.Token);
		var server = replay.ReplyAsync(listener, code, handle, beforeError, onSavepoint);
		await Task.WhenAll(check(settings, timeout.Token), server);
		return replay;
	}

	private async Task ReplyAsync(TcpListener listener, int code, Func<MySqlReplay, string, Task<bool>> handle,
		Func<CancellationToken, Task> beforeError, Action<int> onSavepoint)
	{
		using var client = await listener.AcceptTcpClientAsync(this.Cancellation);
		client.NoDelay = true;
		using var stream = _stream = client.GetStream();
		await this.WriteAsync(0, [
			10, .. "8.4.11"u8, 0, 1, 0, 0, 0, .. "12345678"u8, 0,
			9, 0xA2, 45, 2, 0, 11, 0, 21, .. new byte[10],
			.. "123456789012"u8, 0, .. "mysql_native_password"u8, 0,
		]);
		await this.ReadAsync();
		await this.WriteAsync(2, [0, 0, 0, 2, 0, 0, 0]);

		while(true)
		{
			var command = await this.ReadAsync();
			if(command[0] == 1) // COM_QUIT
				return;

			if(command[0] == 25) // COM_STMT_CLOSE
				continue;

			if(command[0] == 22) // COM_STMT_PREPARE
			{
				if(this.Preparing != null)
					await this.Preparing(this.Cancellation);

				await this.WriteAsync(1, [0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
				continue;
			}

			var sql = Encoding.UTF8.GetString(command, 1, command.Length - 1).TrimStart();
			var select = sql.StartsWith("SELECT ", StringComparison.OrdinalIgnoreCase);
			var business = select || sql.StartsWith("UPDATE", StringComparison.OrdinalIgnoreCase);

			if(sql.StartsWith("START TRANSACTION", StringComparison.OrdinalIgnoreCase))
			{
				this.IsActive = true;
				this.IsReadOnly = sql.Contains("READ ONLY", StringComparison.OrdinalIgnoreCase);
			}
			else if(sql.StartsWith("COMMIT", StringComparison.OrdinalIgnoreCase))
			{
				this.Commits++;
				this.IsActive = false;
			}
			else if(sql.StartsWith("ROLLBACK", StringComparison.OrdinalIgnoreCase))
			{
				this.Rollbacks++;
				this.IsActive = false;
			}
			else if(sql.StartsWith("SAVEPOINT ", StringComparison.OrdinalIgnoreCase))
			{
				this.Savepoints++;
				onSavepoint?.Invoke(this.Savepoints);
				_savepoint = this.IsActive ? ParseName(sql["SAVEPOINT ".Length..]) : null;
			}
			else if(sql.StartsWith("RELEASE SAVEPOINT ", StringComparison.OrdinalIgnoreCase))
			{
				this.Savepoints++;
				onSavepoint?.Invoke(this.Savepoints);
				var batch = sql.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

				if(ParseName(batch[0]["RELEASE SAVEPOINT ".Length..]) != _savepoint)
				{
					await this.WriteAsync(1, [0xFF, 0x19, 0x05, .. "#42000missing savepoint"u8]);
					continue;
				}

				_savepoint = null;
				if(batch.Length == 2)
				{
					Assert.StartsWith("SAVEPOINT ", batch[1], StringComparison.OrdinalIgnoreCase);
					_savepoint = ParseName(batch[1]["SAVEPOINT ".Length..]);
					await this.WriteAsync(1, [0, 0, 0, 11, 0, 0, 0]);
					await this.WriteAsync(2, [0, 0, 0, 3, 0, 0, 0]);
					continue;
				}
			}
			else if(handle != null && await handle(this, sql))
				continue;

			// 第二条普通业务命令返回测试指定的错误。
			var error = business && ++this.Commands == 2 && code != 0;
			if(error && beforeError != null)
				await beforeError(this.Cancellation);

			byte sequence = 1;
			if(select)
			{
				// 先发列定义。单语句在读取首行时报错，批次在切换结果时才报错。
				var overflow = sql.Contains("DECIMAL", StringComparison.OrdinalIgnoreCase);
				await this.WriteColumnAsync("1", overflow ? (byte)246 : (byte)3);
				sequence = 4;

				if(!error || sql.Contains(';'))
				{
					await this.WriteAsync(sequence++, overflow ? [40, .. "9999999999999999999999999999999999999999"u8] : [1, (byte)'1']);
					await this.WriteAsync(sequence++, [0xFE, 0, 0, (byte)(error ? 11 : 3), 0]);
					if(!error)
						continue;
				}
			}

			if(error)
				await this.WriteErrorAsync(sequence, code);
			else
				await this.WriteAsync(1, [0, (byte)(business ? 1 : 0), 0, (byte)(this.IsActive ? 3 : 2), 0, 0, 0]);
		}

		static string ParseName(string name) => name.Trim().TrimEnd(';').Trim('`');
	}

	public ValueTask WriteErrorAsync(byte sequence, int code)
	{
		if(code is 1213 or 1206)
		{
			this.IsActive = false;
			_savepoint = null;
		}

		return this.WriteAsync(sequence, [0xFF, (byte)code, (byte)(code >> 8), .. (code == 1213 ? "#40001deadlock"u8 : "#HY000error"u8)]);
	}

	public async Task WriteColumnAsync(string name, byte type)
	{
		var field = Encoding.UTF8.GetBytes(name);
		await this.WriteAsync(1, [1]);
		await this.WriteAsync(2, [3, .. "def"u8, 0, 0, 0, (byte)field.Length, .. field, 0, 12, 45, 0, 41, 0, 0, 0, type, 0, 0, 0, 0, 0]);
		await this.WriteAsync(3, [0xFE, 0, 0, 3, 0]);
	}

	public async Task WriteScalarAsync(string name, string value, byte type = 3)
	{
		var data = Encoding.UTF8.GetBytes(value);
		await this.WriteColumnAsync(name, type);
		await this.WriteAsync(4, [(byte)data.Length, .. data]);
		await this.WriteAsync(5, [0xFE, 0, 0, 3, 0]);
	}

	public async Task<byte[]> ReadAsync()
	{
		var header = new byte[4];
		await _stream.ReadExactlyAsync(header, this.Cancellation);
		var data = new byte[header[0] | (header[1] << 8) | (header[2] << 16)];
		await _stream.ReadExactlyAsync(data, this.Cancellation);
		return data;
	}

	public ValueTask WriteAsync(byte sequence, byte[] payload) =>
		_stream.WriteAsync((byte[])[(byte)payload.Length, 0, 0, sequence, .. payload], this.Cancellation);
}
