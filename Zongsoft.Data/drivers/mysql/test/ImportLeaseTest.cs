using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using MySqlConnector;

using Zongsoft.Data.Common;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Transactions;

namespace Zongsoft.Data.MySql.Tests;

[Collection("Database")]
public sealed class ImportLeaseTest : IDisposable
{
	private readonly DataEntity _entity = new(null, $"Account{Guid.NewGuid():N}");
	private int _loads;
	private bool _suppressed;
	private bool _ignored;
	private int _loadError;

	public ImportLeaseTest()
	{
		_entity.Properties.Simplex(nameof(Row.Balance), DataType.Int32, false);
		Mapping.Default.Entities.Add(_entity);
	}

	public void Dispose() => Mapping.Default.Entities.Remove(_entity.QualifiedName);

	[Theory]
	[InlineData(1213, false)]
	[InlineData(1206, false)]
	[InlineData(1205, false)]
	[InlineData(1213, true)]
	[InlineData(1205, true)]
	public async Task ImportChecksTransactionAfterPreparingInputAsync(int code, bool changeOptions)
	{
		var result = await MySqlReplay.RunAsync(code, async (settings, cancellation) =>
		{
			await using IDataAccessor accessor = DataAccessorProvider.Instance.Create(settings.Name, new DataAccessOptions([settings]));
			await using var root = new Transaction();
			var options = new DataImportOptions();
			var command = Mapping.Default.Commands.Script(MySqlDriver.NAME, DataCommandMutability.Update, $"UPDATE {_entity.Name} SET Balance=Balance+1");
			MySqlException error = null;
			var enumerations = 0;

			try
			{
				Assert.Equal(1, await accessor.ExecuteAsync(command.QualifiedName, cancellation));
				var import = accessor.ImportAsync(_entity.Name, Rows(), options, cancellation).AsTask();

				if(code == 1205)
				{
					Assert.Equal(1, await import);
					await root.CommitAsync(cancellation);
					Assert.Equal(TransactionStatus.Committed, root.Context.Status);
				}
				else
				{
					var failure = await Assert.ThrowsAsync<MySqlException>(() => import);
					Assert.Same(error, failure);

					// 已失效的会话不能消耗下一批输入。
					Assert.Same(error, await Assert.ThrowsAsync<MySqlException>(() => accessor.ImportAsync(_entity.Name, Rows(), cancellation).AsTask()));
					Assert.Equal(1, enumerations);
					Assert.Same(error, await Assert.ThrowsAsync<MySqlException>(() => root.CommitAsync(cancellation)));
					Assert.Equal(TransactionStatus.Aborted, root.Context.Status);
				}

				Assert.Equal(code, error.Number);
			}
			finally { Mapping.Default.Commands.Remove(command.QualifiedName); }

			async IAsyncEnumerable<Row> Rows()
			{
				enumerations++;
				accessor.Error += OnError;

				try { Assert.Equal(0, await accessor.ExecuteAsync(command.QualifiedName, cancellation)); }
				finally { accessor.Error -= OnError; }

				if(changeOptions)
				{
					options.TransactionSuppressed = true;
					options.ConstraintIgnored = true;
				}

				yield return new Row();
			}

			ValueTask OnError(object sender, DataAccessErrorEventArgs args, CancellationToken token)
			{
				error = Assert.IsType<MySqlException>(args.Exception);
				args.ExceptionHandled = true;
				return ValueTask.CompletedTask;
			}
		}, this.LoadAsync);

		Assert.Equal(2, result.Commands);
		Assert.Equal(code == 1205 ? 2 : 0, result.Savepoints);
		Assert.Equal(code == 1205 ? (1, 1, 0) : (0, 0, 1), (_loads, result.Commits, result.Rollbacks));
		Assert.Empty(TemporaryFiles());
	}

	[Theory]
	[InlineData(false, false, false)]
	[InlineData(true, true, false)]
	[InlineData(false, true, true)]
	[InlineData(true, false, true)]
	public async Task OptionsAreCapturedBeforeValidatorDiscoveryAsync(bool suppressed, bool ignored, bool direct)
	{
		_suppressed = suppressed;
		_ignored = ignored;
		var result = await MySqlReplay.RunAsync(0, async (settings, cancellation) =>
		{
			await using var accessor = DataAccessorProvider.Instance.Create(settings.Name, new DataAccessOptions([settings]));
			await using var root = new Transaction();
			var options = new DataImportOptions { TransactionSuppressed = suppressed, ConstraintIgnored = ignored };
			var previous = DataEnvironment.Validators;

			try
			{
				DataEnvironment.Validators = new ValidatorProvider(previous, options);

				if(direct)
				{
					using var context = new CustomContext(accessor, _entity.Name, options);
					await context.Source.Driver.Importer.ImportAsync(context, cancellation);
					Assert.Equal(1, context.Count);
				}
				else
					Assert.Equal(1, await accessor.ImportAsync(_entity.Name, new[] { new Row() }, null, options, cancellation));
			}
			finally { DataEnvironment.Validators = previous; }

			Assert.Equal((!suppressed, !ignored), (options.TransactionSuppressed, options.ConstraintIgnored));
			await root.RollbackAsync();
			Assert.Equal(TransactionStatus.Aborted, root.Context.Status);
		}, this.LoadAsync);

		Assert.Equal(suppressed ? (1, 0, 0, 0) : (1, 1, 0, 1), (_loads, result.Savepoints, result.Commits, result.Rollbacks));
		Assert.Empty(TemporaryFiles());
	}

	[Fact]
	public async Task DirectImportsCaptureOptionsOnEachCallAsync()
	{
		var result = await MySqlReplay.RunAsync(0, async (settings, cancellation) =>
		{
			await using var accessor = DataAccessorProvider.Instance.Create(settings.Name, new DataAccessOptions([settings]));
			await using var root = new Transaction();
			using var context = new DataImportContext(accessor, _entity.Name, new[] { new Row() }, null);
			var importer = context.Source.Driver.Importer;

			await importer.ImportAsync(context, cancellation);
			Assert.Equal(1, context.Count);
			Assert.Null(context.GetFeature<DataImportOptions>());

			_ignored = context.Options.ConstraintIgnored = true;
			await importer.ImportAsync(context, cancellation);
			Assert.Equal(1, context.Count);
			Assert.Null(context.GetFeature<DataImportOptions>());
			await root.CommitAsync(cancellation);
			Assert.Equal(TransactionStatus.Committed, root.Context.Status);
		}, this.LoadAsync);

		Assert.Equal((2, 3, 1, 0), (_loads, result.Savepoints, result.Commits, result.Rollbacks));
		Assert.Empty(TemporaryFiles());
	}

	[Theory]
	[InlineData(1213, false, false)]
	[InlineData(1206, false, false)]
	[InlineData(1205, false, false)]
	[InlineData(1213, true, false)]
	[InlineData(1213, false, true)]
	[InlineData(1206, false, true)]
	[InlineData(1205, false, true)]
	public async Task LoadFailureKeepsOriginalTransactionErrorAsync(int code, bool suppressed, bool direct)
	{
		_loadError = code;
		_suppressed = suppressed;
		var result = await MySqlReplay.RunAsync(0, async (settings, cancellation) =>
		{
			await using var accessor = DataAccessorProvider.Instance.Create(settings.Name, new DataAccessOptions([settings]));
			await using var root = new Transaction();
			var enumerations = 0;
			var options = new DataImportOptions { TransactionSuppressed = suppressed };

			var error = await Assert.ThrowsAsync<MySqlException>(ImportAsync);
			Assert.Equal(code, error.Number);

			if(suppressed)
			{
				await root.CommitAsync(cancellation);
				Assert.Equal(TransactionStatus.Committed, root.Context.Status);
			}
			else if(code == 1205)
			{
				Assert.Equal(1, await ImportAsync());
				Assert.Equal(2, enumerations);
				await root.CommitAsync(cancellation);
				Assert.Equal(TransactionStatus.Committed, root.Context.Status);
			}
			else
			{
				Assert.Same(error, await Assert.ThrowsAsync<MySqlException>(ImportAsync));
				Assert.Equal(1, enumerations);
				Assert.Same(error, await Assert.ThrowsAsync<MySqlException>(() => root.CommitAsync(cancellation)));
				Assert.Equal(TransactionStatus.Aborted, root.Context.Status);
			}

			async Task<int> ImportAsync()
			{
				if(!direct)
					return await accessor.ImportAsync(_entity.Name, Rows(), null, options, cancellation);

				using var context = new DataImportContext(accessor, _entity.Name, Rows(), null, options);
				await context.Source.Driver.Importer.ImportAsync(context, cancellation);
				return context.Count;
			}

			IEnumerable<Row> Rows()
			{
				enumerations++;
				yield return new Row();
			}
		}, this.LoadAsync);

		var expected = suppressed ? (1, 0, 0, 0) : code == 1205 ? (2, 3, 1, 0) : (1, 1, 0, 1);
		Assert.Equal(expected, (_loads, result.Savepoints, result.Commits, result.Rollbacks));
		Assert.Empty(TemporaryFiles());
	}

	[Fact]
	public async Task LoadReservesConnectionUntilServerRespondsAsync()
	{
		var loading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var result = await MySqlReplay.RunAsync(0, async (settings, cancellation) =>
		{
			await using IDataAccessor accessor = DataAccessorProvider.Instance.Create(settings.Name, new DataAccessOptions([settings]));
			await using var root = new Transaction();
			var import = accessor.ImportAsync(_entity.Name, new[] { new Row() }, cancellation).AsTask();

			try
			{
				await loading.Task.WaitAsync(cancellation);
				var session = root.GetSession();
				await Assert.ThrowsAsync<InvalidOperationException>(async () =>
				{
					await using var lease = await session.AcquireLeaseAsync(cancellation: cancellation);
				});
			}
			finally { resume.SetResult(); }

			Assert.Equal(1, await import.WaitAsync(cancellation));
			await root.CommitAsync(cancellation);
			Assert.Equal(TransactionStatus.Committed, root.Context.Status);
		}, async (server, sql) =>
		{
			if(!sql.StartsWith("LOAD DATA", StringComparison.OrdinalIgnoreCase))
				return false;

			loading.SetResult();
			await resume.Task.WaitAsync(server.Cancellation);
			return await this.LoadAsync(server, sql);
		});

		Assert.Equal((1, 2, 1, 0), (_loads, result.Savepoints, result.Commits, result.Rollbacks));
		Assert.Empty(TemporaryFiles());
	}

	[Theory]
	[InlineData(0, false)]
	[InlineData(0, true)]
	[InlineData(1213, false)]
	[InlineData(1213, true)]
	public async Task CommitRejectsActiveInputAndLoadAsync(int code, bool direct)
	{
		_loadError = code;
		var result = await MySqlReplay.RunAsync(0, async (settings, cancellation) =>
		{
			await using var accessor = DataAccessorProvider.Instance.Create(settings.Name, new DataAccessOptions([settings]));
			await using var root = new Transaction();
			var preparing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var import = direct ? ImportAsync() : accessor.ImportAsync(_entity.Name, Rows(), null, null, cancellation).AsTask();
			await preparing.Task.WaitAsync(cancellation);
			var commit = root.CommitAsync(cancellation);
			var rejected = commit.IsFaulted;
			resume.SetResult();

			Assert.True(rejected);
			await Assert.ThrowsAsync<InvalidOperationException>(() => commit);

			if(code == 0)
			{
				Assert.Equal(1, await import.WaitAsync(cancellation));
				await root.CommitAsync(cancellation);
				Assert.Equal(TransactionStatus.Committed, root.Context.Status);
			}
			else
			{
				var failure = await Assert.ThrowsAsync<MySqlException>(() => import.WaitAsync(cancellation));
				Assert.Equal(code, failure.Number);
				Assert.Same(failure, await Assert.ThrowsAsync<MySqlException>(() => root.CommitAsync(cancellation)));
				Assert.Equal(TransactionStatus.Aborted, root.Context.Status);
			}

			async Task<int> ImportAsync()
			{
				using var context = new DataImportContext(accessor, _entity.Name, Rows(), null);
				await context.Source.Driver.Importer.ImportAsync(context, cancellation);
				return context.Count;
			}

			async IAsyncEnumerable<Row> Rows()
			{
				preparing.SetResult();
				await resume.Task.WaitAsync(cancellation);
				yield return new Row();
			}
		}, this.LoadAsync);

		Assert.Equal(code == 0 ? (1, 2, 1, 0) : (1, 1, 0, 1), (_loads, result.Savepoints, result.Commits, result.Rollbacks));
		Assert.Empty(TemporaryFiles());
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SuppressedImportSurvivesAmbientCompletionDuringInputAsync(bool commit)
	{
		_suppressed = true;
		var result = await MySqlReplay.RunAsync(0, async (settings, cancellation) =>
		{
			await using IDataAccessor accessor = DataAccessorProvider.Instance.Create(settings.Name, new DataAccessOptions([settings]));
			await using var root = new Transaction();
			var options = new DataImportOptions { TransactionSuppressed = true };
			Assert.Equal(1, await accessor.ImportAsync(_entity.Name, Rows(), options, cancellation));
			Assert.Equal(commit ? TransactionStatus.Committed : TransactionStatus.Aborted, root.Context.Status);

			async IAsyncEnumerable<Row> Rows()
			{
				if(commit)
					await root.CommitAsync(cancellation);
				else
					await root.RollbackAsync();

				options.TransactionSuppressed = false;
				yield return new Row();
			}
		}, this.LoadAsync);

		Assert.Equal((1, 0, 0, 0), (_loads, result.Savepoints, result.Commits, result.Rollbacks));
		Assert.Empty(TemporaryFiles());
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task LoadFailureBeforeFileRequestClosesTemporaryFileAsync(bool enabled)
	{
		var result = await MySqlReplay.RunAsync(0, async (settings, cancellation) =>
		{
			settings.AllowLoadLocalInfile = enabled;
			await using IDataAccessor accessor = DataAccessorProvider.Instance.Create(settings.Name, new DataAccessOptions([settings]));
			await using var root = new Transaction();
			var import = accessor.ImportAsync(_entity.Name, Rows(), cancellation).AsTask();

			if(enabled)
				Assert.Equal(1148, (await Assert.ThrowsAsync<MySqlException>(() => import)).Number);
			else
				await Assert.ThrowsAsync<NotSupportedException>(() => import);

			Assert.Empty(TemporaryFiles());
			await root.RollbackAsync();

			IEnumerable<Row> Rows()
			{
				if(OperatingSystem.IsWindows())
					Assert.Single(TemporaryFiles());

				yield return new Row();
			}
		}, async (server, sql) =>
		{
			if(!sql.StartsWith("LOAD DATA", StringComparison.OrdinalIgnoreCase))
				return false;

			_loads++;
			await server.WriteAsync(1, [0xFF, 0x7C, 0x04, .. "#42000load not allowed"u8]);
			return true;
		});

		Assert.Equal((enabled ? 1 : 0, 0, 1), (_loads, result.Commits, result.Rollbacks));
	}

	private async Task<bool> LoadAsync(MySqlReplay server, string sql)
	{
		if(!sql.StartsWith("LOAD DATA", StringComparison.OrdinalIgnoreCase))
			return false;

		_loads++;
		Assert.Equal(!_suppressed, server.IsActive);
		Assert.Equal(_ignored, sql.Contains(" IGNORE INTO TABLE ", StringComparison.OrdinalIgnoreCase));
		var source = sql.Split('\'')[1];
		Assert.StartsWith(":SOURCE:", source, StringComparison.Ordinal);
		await server.WriteAsync(1, [0xFB, .. Encoding.UTF8.GetBytes(source)]);
		var data = await server.ReadAsync();
		Assert.EndsWith("Balance\n7\n", Encoding.UTF8.GetString(data), StringComparison.Ordinal);
		Assert.Empty(await server.ReadAsync());

		if(_loads == 1 && _loadError != 0)
			await server.WriteErrorAsync(4, _loadError);
		else
			await server.WriteAsync(4, [0, 1, 0, (byte)(server.IsActive ? 3 : 2), 0, 0, 0]);
		return true;
	}

	private static IEnumerable<string> TemporaryFiles() =>
		Directory.EnumerateFiles(Path.GetTempPath(), $"Zongsoft.MySql.{Environment.ProcessId}.*");

	// 第三方上下文将未知特性转交给基类。
	private sealed class CustomContext(DataAccessor access, string name, DataImportOptions options) :
		DataImportContext(access, name, new[] { new Row() }, null, options)
	{
		public override TFeature GetFeature<TFeature>() => base.GetFeature<TFeature>();
	}

	private sealed class ValidatorProvider(IDataValidatorProvider previous, DataImportOptions options) : IDataValidatorProvider
	{
		public IDataValidator GetValidator(IDataAccessContextBase context)
		{
			if(context is DataImportContext import && ReferenceEquals(import.Options, options))
			{
				options.TransactionSuppressed = !options.TransactionSuppressed;
				options.ConstraintIgnored = !options.ConstraintIgnored;

				// 取得的副本同样不能修改驱动随后读取的选项。
				if(import.GetFeature<DataImportOptions>() is { } copy)
				{
					copy.TransactionSuppressed = options.TransactionSuppressed;
					copy.ConstraintIgnored = options.ConstraintIgnored;
				}
			}

			return previous.GetValidator(context);
		}
	}

	private sealed class Row
	{
		public int Balance { get; set; } = 7;
	}
}
