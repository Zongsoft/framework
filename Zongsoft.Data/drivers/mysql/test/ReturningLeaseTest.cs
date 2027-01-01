using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

using MySqlConnector;

using Zongsoft.Data.Common;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Transactions;

namespace Zongsoft.Data.MySql.Tests;

[Collection("Database")]
public sealed class ReturningLeaseTest : IDisposable
{
	private const string WRITE = "UPDATE Accounts SET Value=84 WHERE Id=1";
	private readonly DataEntity _entity = new(null, $"Returning{Guid.NewGuid():N}") { Alias = "Accounts" };
	private readonly IDataCommand _write = Mapping.Default.Commands.Script(MySqlDriver.NAME, DataCommandMutability.Update, WRITE);
	private readonly DataUpdateOptions _options = DataUpdateOptions.Return(ReturningKind.Newer, "Value").Build();
	private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private TaskCompletionSource _resumeEngine;
	private string _value;
	private int _drops;

	public ReturningLeaseTest()
	{
		_entity.Properties.Simplex("Id", DataType.Int32, false);
		_entity.Properties.Simplex("Value", DataType.Int32, false);
		_entity.SetKey("Id");
		Mapping.Default.Entities.Add(_entity);
	}

	public void Dispose()
	{
		Mapping.Default.Entities.Remove(_entity.Name);
		Mapping.Default.Commands.Remove(_write.QualifiedName);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task ReturningReservesConnectionThroughReadbackAsync(bool afterCount, bool borrow)
	{
		if(!afterCount)
			_resumeEngine = new(TaskCreationOptions.RunContinuationsAsynchronously);

		using var resume = new ManualResetEventSlim();
		var counting = false;

		var result = await MySqlReplay.RunAsync(0, async (settings, cancellation) =>
		{
			await using IDataAccessor accessor = DataAccessorProvider.Instance.Create(settings.Name, new DataAccessOptions([settings]));
			await using var root = new Transaction();
			using var listener = new ActivityListener
			{
				ShouldListenTo = source => source.Name == "MySqlConnector",
				Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
				ActivityStopped = _ =>
				{
					// COUNT 已经结束，连接器空闲，但新值仍未读取。
					if(Volatile.Read(ref counting) && _stopped.TrySetResult())
						resume.Wait(cancellation);
				},
			};
			ActivitySource.AddActivityListener(listener);

			var update = Task.Run(() => this.UpdateAsync(accessor, cancellation), cancellation);
			Exception rejected;

			try
			{
				await _stopped.Task.WaitAsync(cancellation);
				rejected = await Record.ExceptionAsync(async () =>
				{
					if(borrow)
					{
						var session = root.GetSession();
						await using var lease = await session.AcquireLeaseAsync(cancellation: cancellation);
					}
					else
						await accessor.ExecuteAsync(_write.QualifiedName, cancellation);
				});
			}
			finally
			{
				_resumeEngine?.TrySetResult();
				resume.Set();
			}

			Assert.Equal(1, await update);
			Assert.True(Assert.Single(_options.Returning.Rows).TryGetValue("Value", ReturningKind.Newer, out var value));
			Assert.Equal(42, value);
			Assert.IsType<InvalidOperationException>(rejected);
			Assert.Equal(1, await accessor.ExecuteAsync(_write.QualifiedName, cancellation));
			await root.CommitAsync(cancellation);
			Assert.Equal(TransactionStatus.Committed, root.Context.Status);
		}, async (replay, sql) =>
		{
			if(afterCount && sql.Contains("SELECT COUNT(", StringComparison.OrdinalIgnoreCase))
				Volatile.Write(ref counting, true);

			return await this.ReplyAsync(replay, sql);
		});

		Assert.Equal((2, 1, 0), (result.Commands, result.Commits, result.Rollbacks));
		Assert.Equal(1, _drops);
	}

	[Fact]
	public async Task CommitRejectsActiveReturningUpdateAsync()
	{
		_resumeEngine = new(TaskCreationOptions.RunContinuationsAsynchronously);
		var result = await MySqlReplay.RunAsync(0, async (settings, cancellation) =>
		{
			await using IDataAccessor accessor = DataAccessorProvider.Instance.Create(settings.Name, new DataAccessOptions([settings]));
			await using var root = new Transaction();
			var update = this.UpdateAsync(accessor, cancellation);
			await _stopped.Task.WaitAsync(cancellation);
			var commit = root.CommitAsync(cancellation);
			var rejected = commit.IsFaulted;
			_resumeEngine.SetResult();

			Assert.True(rejected);
			await Assert.ThrowsAsync<InvalidOperationException>(() => commit);
			Assert.Equal(1, await update.WaitAsync(cancellation));
			Assert.True(Assert.Single(_options.Returning.Rows).TryGetValue("Value", ReturningKind.Newer, out var value));
			Assert.Equal(42, value);
			await root.CommitAsync(cancellation);
			Assert.Equal(TransactionStatus.Committed, root.Context.Status);
		}, this.ReplyAsync);

		Assert.Equal((1, 3, 1, 0), (result.Commands, result.Savepoints, result.Commits, result.Rollbacks));
		Assert.Equal(1, _drops);
	}

	[Theory]
	[InlineData(1213)]
	[InlineData(1206)]
	public async Task NestedWriteFailurePreservesCauseAndDropsTemporaryTableAsync(int code)
	{
		var result = await MySqlReplay.RunAsync(code, async (settings, cancellation) =>
		{
			await using IDataAccessor accessor = DataAccessorProvider.Instance.Create(settings.Name, new DataAccessOptions([settings]));
			await using var root = new Transaction();
			Assert.Equal(1, await accessor.ExecuteAsync(_write.QualifiedName, cancellation));
			var error = await Assert.ThrowsAsync<MySqlException>(() => this.UpdateAsync(accessor, cancellation));
			Assert.Equal(code, error.Number);
			Assert.Same(error, await Assert.ThrowsAsync<MySqlException>(() => root.CommitAsync(cancellation)));
			Assert.Equal(TransactionStatus.Aborted, root.Context.Status);
		}, this.ReplyAsync);

		Assert.Equal((2, 0, 1), (result.Commands, result.Commits, result.Rollbacks));
		Assert.Equal(1, _drops);
	}

	[Theory]
	[InlineData("INSERT INTO", 1213)]
	[InlineData("INSERT INTO", 1206)]
	[InlineData("INSERT INTO", 1205)]
	[InlineData("SELECT COUNT(", 1213)]
	[InlineData("Value@Newer", 1206)]
	public async Task NativeFailurePreservesCauseAndDropsTemporaryTableAsync(string stage, int code)
	{
		var result = await MySqlReplay.RunAsync(0, async (settings, cancellation) =>
		{
			await using IDataAccessor accessor = DataAccessorProvider.Instance.Create(settings.Name, new DataAccessOptions([settings]));
			await using var root = new Transaction();
			var error = await Assert.ThrowsAsync<MySqlException>(() => this.UpdateAsync(accessor, cancellation));
			Assert.Equal(code, error.Number);

			if(code == 1205)
			{
				await root.CommitAsync(cancellation);
				Assert.Equal(TransactionStatus.Committed, root.Context.Status);
			}
			else
			{
				Assert.Same(error, await Assert.ThrowsAsync<MySqlException>(() => accessor.ExecuteAsync(_write.QualifiedName, cancellation).AsTask()));
				Assert.Same(error, await Assert.ThrowsAsync<MySqlException>(() => root.CommitAsync(cancellation)));
				Assert.Equal(TransactionStatus.Aborted, root.Context.Status);
			}
		}, async (replay, sql) =>
		{
			if(!sql.Contains(stage, StringComparison.OrdinalIgnoreCase))
				return await this.ReplyAsync(replay, sql);

			if(stage == "Value@Newer")
			{
				// 先成功打开读取器，首行读取时才报告错误。
				await replay.WriteColumnAsync(stage, 3);
				await replay.WriteErrorAsync(4, code);
			}
			else
				await replay.WriteErrorAsync(1, code);

			return true;
		});

		Assert.Equal(code == 1205 ? (1, 0) : (0, 1), (result.Commits, result.Rollbacks));
		Assert.Equal(stage == "INSERT INTO" && code != 1205 ? 1 : 2, result.Savepoints);
		Assert.Equal(1, _drops);
	}

	private Task<int> UpdateAsync(IDataAccessor accessor, CancellationToken cancellation) =>
		accessor.UpdateAsync(_entity.Name, new { Value = 42 }, Condition.Equal("Id", 1), "Value", _options, cancellation).AsTask();

	private async Task<bool> ReplyAsync(MySqlReplay replay, string sql)
	{
		if(sql.StartsWith("SELECT ENGINE", StringComparison.OrdinalIgnoreCase))
		{
			// 暂停首次引擎检查。连接已被占用，内部写入尚未开始。
			if(_resumeEngine != null && _stopped.TrySetResult())
				await _resumeEngine.Task.WaitAsync(replay.Cancellation);

			await replay.WriteScalarAsync("ENGINE", "InnoDB", 253);
		}
		else if(sql.StartsWith("INSERT INTO", StringComparison.OrdinalIgnoreCase))
			await replay.WriteAsync(1, [0, 1, 0, 3, 0, 0, 0]);
		else if(sql.Contains("SELECT COUNT(", StringComparison.OrdinalIgnoreCase))
			await replay.WriteScalarAsync("COUNT", "1");
		else if(sql.Contains("Value@Newer", StringComparison.OrdinalIgnoreCase))
			await replay.WriteScalarAsync("Value@Newer", _value);
		else
		{
			if(sql.StartsWith("UPDATE", StringComparison.OrdinalIgnoreCase))
				_value = sql.StartsWith(WRITE, StringComparison.OrdinalIgnoreCase) ? "84" : "42";
			else if(sql.StartsWith("DROP TEMPORARY TABLE", StringComparison.OrdinalIgnoreCase))
				_drops++;

			return false;
		}

		return true;
	}
}
