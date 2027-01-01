using System;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using DuckDB.NET.Data;
using DuckDB.NET.Native;

using Zongsoft.Data.Metadata;
using Zongsoft.Data.Tests.Models;

namespace Zongsoft.Data.DuckDB.Tests;

[Collection("Database")]
public class ImportTest(DatabaseFixture database) : IAsyncDisposable
{
	private const string PREFIX = "$Imported:";
	private readonly DatabaseFixture _database = database;

	[Theory]
	[InlineData(true, true, true)]
	[InlineData(true, true, false)]
	[InlineData(true, false, true)]
	[InlineData(true, false, false)]
	[InlineData(false, true, true)]
	[InlineData(false, true, false)]
	[InlineData(false, false, true)]
	[InlineData(false, false, false)]
	public async Task ImportPreservesOperationAndDisposalFailuresAsync(bool append, bool failRead, bool direct)
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		await Zongsoft.Data.Tests.ImportFailure.VerifyAsync(_database.Accessor, append ? DataType.Int32 : DataType.Object, failRead, direct);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AppenderPreservesInputFailuresWhenFlushingAbortedTransactionAsync(bool failCleanup)
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		var cancellation = TestContext.Current.CancellationToken;
		var command = _database.Accessor.Mapping.Commands.Add($"Duplicate{Guid.NewGuid():N}", DataCommandMutability.Insert)
			.Script(DuckDBDriver.NAME, """INSERT INTO "Security_User" ("UserId", "Name") VALUES (900005, 'First'), (900005, 'Second')""");

		try
		{
			await using var root = new Transaction();
			var input = new FaultingInput(_database.Accessor, command.QualifiedName, failCleanup);
			using var context = new DataImportContext(_database.Accessor, "Security.User", input, [nameof(User.UserId), nameof(User.Name)]);
			var error = await Assert.ThrowsAsync<AggregateException>(() => context.Provider.ImportAsync(context, cancellation).AsTask());

			Assert.Equal(1, input.Disposals);
			Assert.Equal(DuckDBErrorType.Constraint, input.Failure.ErrorType);
			Assert.Equal(2, error.InnerExceptions.Count);

			if(failCleanup)
				Assert.Equal(new Exception[] { input.Failure, input.Cleanup }, Assert.IsType<AggregateException>(error.InnerExceptions[0]).InnerExceptions);
			else
				Assert.Same(input.Failure, error.InnerExceptions[0]);

			Assert.Equal(DuckDBErrorType.Transaction, Assert.IsType<DuckDBException>(error.InnerExceptions[1]).ErrorType);
			Assert.Equal(0, context.Count);
			await Assert.ThrowsAsync<DuckDBException>(() => root.CommitAsync(cancellation));
			Assert.Equal(Transactions.TransactionStatus.Aborted, root.Context.Status);
			Assert.Equal(Transactions.TransactionStatus.Aborted, context.Session.Completion.Status);
		}
		finally { _database.Accessor.Mapping.Commands.Remove(command.QualifiedName); }
	}

	[Fact]
	public async Task AppenderReleasesTemporaryTableAfterEachBatchAsync()
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		var cancellation = TestContext.Current.CancellationToken;
		await using var root = new Transaction();

		for(uint i = 0; i < 3; i++)
		{
			var rows = new[] { new User(900020 + i, $"{PREFIX}Batch{i}") };
			using var context = new DataImportContext(_database.Accessor, "Security.User", rows, [nameof(User.UserId), nameof(User.Name)]);
			await context.Provider.ImportAsync(context, cancellation);
			Assert.Equal(1, context.Count);

			await using var lease = await context.Session.AcquireLeaseAsync(cancellation: cancellation);
			await using var command = lease.Connection.CreateCommand();
			command.CommandText = "SELECT COUNT(*) FROM duckdb_tables() WHERE temporary AND starts_with(table_name, '__zongsoft_import_')";
			Assert.Equal(0L, await command.ExecuteScalarAsync(cancellation));
		}

		await root.RollbackAsync();
	}

	[Fact]
	public async Task DirectParameterizedImportClearsCountAfterFirstRowAsync()
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		var entity = new DataEntity(null, $"Import{Guid.NewGuid():N}") { Alias = "Security_User" };
		entity.Properties.Simplex(nameof(User.UserId), DataType.Object, false);
		entity.Properties.Simplex(nameof(User.Name), DataType.String, false);
		_database.Accessor.Mapping.Entities.Add(entity);
		var failure = new ApplicationException();

		try
		{
			await using var root = new Transaction();
			using var context = new DataImportContext(_database.Accessor, entity.Name, Rows(), [nameof(User.UserId), nameof(User.Name)]);
			var error = await Assert.ThrowsAsync<ApplicationException>(() =>
				context.Source.Driver.Importer.ImportAsync(context, TestContext.Current.CancellationToken).AsTask());

			Assert.Same(failure, error);
			Assert.Equal(0, context.Count);
			await root.RollbackAsync();
		}
		finally { _database.Accessor.Mapping.Entities.Remove(entity.QualifiedName); }

		async IAsyncEnumerable<User> Rows()
		{
			yield return new User(900006, $"{PREFIX}Parameterized");
			await Task.Yield();
			throw failure;
		}
	}

	[Fact]
	public async Task ImportModelAsync()
	{
		const int COUNT = 100;

		if(!Global.IsTestingEnabled)
			return;

		IDataAccessor accessor = _database.Accessor;
		await accessor.DeleteAsync<UserModel>(Condition.GreaterThanEqual(nameof(UserModel.UserId), 1000));

		var users = Model.Build<UserModel>(COUNT, (model, index) =>
		{
			model.UserId = (uint)(1000 + index);
			model.Name = $"{PREFIX}{Zongsoft.Common.Randomizer.GenerateString()}_{index}";
		});

		var count = await accessor.ImportAsync(users);
		Assert.Equal(COUNT, count);

		var models = accessor.SelectAsync<UserModel>(
			Condition.GreaterThan(nameof(UserModel.UserId), 0) &
			Condition.Like(nameof(UserModel.Name), $"{PREFIX}%"));

		count = 0;
		await foreach(var model in models)
		{
			Assert.NotNull(model);
			Assert.True(model.UserId > 0);
			Assert.StartsWith(PREFIX, model.Name);
			++count;
		}

		Assert.Equal(COUNT, count);
	}

	[Fact]
	public async Task ConstraintPolicyIsFixedBeforeReadingInputAsync()
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		const uint USER_ID = 900004;
		var options = DataImportOptions.IgnoreConstraint().Build();
		var condition = Condition.Equal(nameof(UserModel.UserId), USER_ID);
		await _database.Accessor.DeleteAsync<UserModel>(condition);

		var count = await _database.Accessor.ImportAsync("Security.User", Rows(), [nameof(User.UserId), nameof(User.Name)], options, TestContext.Current.CancellationToken);
		Assert.Equal(1, count);
		Assert.False(options.ConstraintIgnored);
		Assert.True(await _database.Accessor.ExistsAsync<UserModel>(condition));

		async IAsyncEnumerable<User> Rows()
		{
			await Task.Yield();
			options.ConstraintIgnored = false;
			yield return new User(USER_ID, $"{PREFIX}{Guid.NewGuid():N}");
			yield return new User(USER_ID, $"{PREFIX}{Guid.NewGuid():N}");
		}
	}

	[Fact]
	public async Task ImportConstraintIgnoredAsync()
	{
		const uint USER_ID = 900002;

		if(!Global.IsTestingEnabled)
			return;

		IDataAccessor accessor = _database.Accessor;
		var condition = Condition.Equal(nameof(UserModel.UserId), USER_ID);
		var originalName = $"{PREFIX}Constraint:Original";
		var duplicateName = $"{PREFIX}Constraint:Duplicate";
		await accessor.DeleteAsync<UserModel>(condition);

		try
		{
			var original = Model.Build<UserModel>(model =>
			{
				model.UserId = USER_ID;
				model.Name = originalName;
			});

			Assert.Equal(1, await accessor.ImportAsync([original]));

			var duplicate = Model.Build<UserModel>(model =>
			{
				model.UserId = USER_ID;
				model.Name = duplicateName;
			});

			Assert.Equal(0, await accessor.ImportAsync([duplicate], DataImportOptions.IgnoreConstraint()));

			await using var enumerator = accessor.SelectAsync<UserModel>(condition).GetAsyncEnumerator();
			Assert.True(await enumerator.MoveNextAsync());
			Assert.Equal(USER_ID, enumerator.Current.UserId);
			Assert.Equal(originalName, enumerator.Current.Name);
			Assert.False(await enumerator.MoveNextAsync());
		}
		finally
		{
			await accessor.DeleteAsync<UserModel>(condition);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ImportDefaultOptions_EnlistsInAmbientTransaction(bool asynchronous)
	{
		const uint USER_ID = 900001;

		if(!Global.IsTestingEnabled)
			return;

		IDataAccessor accessor = _database.Accessor;
		var name = $"{PREFIX}Transaction:{Guid.NewGuid():N}";
		await accessor.DeleteAsync<UserModel>(Condition.Equal(nameof(UserModel.UserId), USER_ID));

		try
		{
			await using(var transaction = new Transaction())
			{
				var user = Model.Build<UserModel>(model =>
				{
					model.UserId = USER_ID;
					model.Name = name;
				});

				Assert.Same(transaction, Transaction.Current);
				var count = asynchronous ?
					await accessor.ImportAsync(Zongsoft.Collections.Enumerable.EnumerateAsync<UserModel>(new[] { user })) :
					await accessor.ImportAsync([user]);

				Assert.Equal(1, count);
				Assert.Same(transaction, Transaction.Current);
				Assert.True(await accessor.ExistsAsync<UserModel>(Condition.Equal(nameof(UserModel.UserId), USER_ID)));
				await transaction.RollbackAsync();
			}

			Assert.Null(Transaction.Current);
			Assert.False(await accessor.ExistsAsync<UserModel>(Condition.Equal(nameof(UserModel.UserId), USER_ID)));
		}
		finally
		{
			await accessor.DeleteAsync<UserModel>(Condition.Equal(nameof(UserModel.UserId), USER_ID));
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ImportTransactionSuppressed_DoesNotEnlistInAmbientTransaction(bool asynchronous)
	{
		const uint USER_ID = 900003;

		if(!Global.IsTestingEnabled)
			return;

		IDataAccessor accessor = _database.Accessor;
		var name = $"{PREFIX}TransactionSuppressed:{Guid.NewGuid():N}";
		var condition = Condition.Equal(nameof(UserModel.UserId), USER_ID);
		await accessor.DeleteAsync<UserModel>(condition);

		try
		{
			await using(var transaction = new Transaction())
			{
				var user = Model.Build<UserModel>(model =>
				{
					model.UserId = USER_ID;
					model.Name = name;
				});

				Assert.Same(transaction, Transaction.Current);
				var options = DataImportOptions.SuppressTransaction().Build();
				var count = asynchronous ?
					await accessor.ImportAsync(Zongsoft.Collections.Enumerable.EnumerateAsync<UserModel>(new[] { user }), options) :
					await accessor.ImportAsync([user], options);

				Assert.Equal(1, count);
				Assert.Same(transaction, Transaction.Current);
				await transaction.RollbackAsync();
			}

			Assert.Null(Transaction.Current);
			Assert.True(await accessor.ExistsAsync<UserModel>(condition));
		}
		finally
		{
			await accessor.DeleteAsync<UserModel>(condition);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ImportWithoutAmbientTransaction_Commits(bool asynchronous)
	{
		const uint FIRST_USER_ID = 900010;
		const uint SECOND_USER_ID = 900011;

		if(!Global.IsTestingEnabled)
			return;

		IDataAccessor accessor = _database.Accessor;
		var condition = Condition.In(nameof(UserModel.UserId), [FIRST_USER_ID, SECOND_USER_ID]);
		await accessor.DeleteAsync<UserModel>(condition);

		try
		{
			var users = Model.Build<UserModel>(2, (model, index) =>
			{
				model.UserId = index == 0 ? FIRST_USER_ID : SECOND_USER_ID;
				model.Name = $"{PREFIX}LocalCommit:{(asynchronous ? "Async" : "Memory")}:{index}";
			});

			Assert.Null(Transaction.Current);

			var count = asynchronous ?
				await accessor.ImportAsync(Zongsoft.Collections.Enumerable.EnumerateAsync<UserModel>(users)) :
				await accessor.ImportAsync(users);

			Assert.Equal(2, count);
			Assert.Null(Transaction.Current);
			Assert.Equal(2, await accessor.CountAsync<UserModel>(condition));
		}
		finally
		{
			await accessor.DeleteAsync<UserModel>(condition);
		}
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task ImportFailureWithoutAmbientTransaction_RollsBackEntireBatch(bool asynchronous, bool transactionSuppressed)
	{
		const uint FIRST_USER_ID = 900012;
		const uint SECOND_USER_ID = 900013;

		if(!Global.IsTestingEnabled)
			return;

		IDataAccessor accessor = _database.Accessor;
		var condition = Condition.In(nameof(UserModel.UserId), [FIRST_USER_ID, SECOND_USER_ID]);
		await accessor.DeleteAsync<UserModel>(condition);

		try
		{
			var users = Model.Build<UserModel>(3, (model, index) =>
			{
				model.UserId = index == 0 ? FIRST_USER_ID : SECOND_USER_ID;
				model.Name = $"{PREFIX}LocalRollback:{index}";
			});
			var options = transactionSuppressed ? DataImportOptions.SuppressTransaction().Build() : null;

			Assert.Null(Transaction.Current);

			var exception = asynchronous ?
				await Record.ExceptionAsync(async () => await accessor.ImportAsync(Zongsoft.Collections.Enumerable.EnumerateAsync<UserModel>(users), options)) :
				await Record.ExceptionAsync(async () => await accessor.ImportAsync(users, options));

			Assert.NotNull(exception);
			Assert.Null(Transaction.Current);
			Assert.Equal(0, await accessor.CountAsync<UserModel>(condition));
		}
		finally
		{
			await accessor.DeleteAsync<UserModel>(condition);
		}
	}

	[Fact]
	public async Task ImportModelSequenceAsync()
	{
		const int COUNT = 100;

		if(!Global.IsTestingEnabled)
			return;

		IDataAccessor accessor = _database.Accessor;

		var users = Model.Build<UserModel>(COUNT, (model, index) =>
		{
			model.Name = $"{PREFIX}{Zongsoft.Common.Randomizer.GenerateString()}_{index}";
		});

		var count = await accessor.ImportAsync(users);
		Assert.Equal(COUNT, count);

		var models = accessor.SelectAsync<UserModel>(
			Condition.GreaterThan(nameof(UserModel.UserId), 0) &
			Condition.Like(nameof(UserModel.Name), $"{PREFIX}%"));

		count = 0;
		await foreach(var model in models)
		{
			Assert.NotNull(model);
			Assert.True(model.UserId > 0);
			Assert.StartsWith(PREFIX, model.Name);
			++count;
		}

		Assert.Equal(COUNT, count);
	}

	[Fact]
	public async Task ImportStructAsync()
	{
		const int COUNT = 100;

		if(!Global.IsTestingEnabled)
			return;

		IDataAccessor accessor = _database.Accessor;
		await accessor.DeleteAsync<User>(Condition.GreaterThanEqual(nameof(User.UserId), 1000));

		var users = new User[COUNT];
		for(int i = 0; i < COUNT; i++)
		{
			users[i] = new((uint)(1000 + i), $"{PREFIX}{Zongsoft.Common.Randomizer.GenerateString()}_{i}", $"{PREFIX}#{i}");
		}

		var count = await accessor.ImportAsync(users);
		Assert.Equal(COUNT, count);

		var models = accessor.SelectAsync<User>(
			Condition.GreaterThan(nameof(User.UserId), 0) &
			Condition.Like(nameof(User.Name), $"{PREFIX}%"));

		count = 0;
		await foreach(var model in models)
		{
			Assert.True(model.UserId > 0);
			Assert.StartsWith(PREFIX, model.Name);
			Assert.NotNull(model.Description);
			Assert.NotEmpty(model.Description);
			Assert.StartsWith(PREFIX, model.Description);

			++count;
		}

		Assert.Equal(COUNT, count);
	}

	[Fact]
	public async Task ImportStructSequenceAsync()
	{
		const int COUNT = 100;

		if(!Global.IsTestingEnabled)
			return;

		IDataAccessor accessor = _database.Accessor;
		var users = new User[COUNT];

		for(int i = 0; i < COUNT; i++)
		{
			users[i] = new(0, $"{PREFIX}{Zongsoft.Common.Randomizer.GenerateString()}_{i}", $"{PREFIX}#{i}");
		}

		var count = await accessor.ImportAsync(users);
		Assert.Equal(COUNT, count);

		var models = accessor.SelectAsync<User>(
			Condition.GreaterThan(nameof(User.UserId), 0) &
			Condition.Like(nameof(User.Name), $"{PREFIX}%"));

		count = 0;
		await foreach(var model in models)
		{
			Assert.True(model.UserId > 0);
			Assert.StartsWith(PREFIX, model.Name);
			Assert.NotNull(model.Description);
			Assert.NotEmpty(model.Description);
			Assert.StartsWith(PREFIX, model.Description);

			++count;
		}

		Assert.Equal(COUNT, count);
	}

	[Fact]
	public async Task ImportDictionaryAsync()
	{
		const int COUNT = 100;

		if(!Global.IsTestingEnabled)
			return;

		IDataAccessor accessor = _database.Accessor;
		await accessor.DeleteAsync("Security.User", Condition.GreaterThanEqual(nameof(UserModel.UserId), 1000));

		var data = new Dictionary<string, object>[COUNT];
		for(int i = 0; i < COUNT; i++)
		{
			data[i] = new()
			{
				{ nameof(UserModel.UserId), (uint)(1000 + i) },
				{ nameof(UserModel.Name), $"{PREFIX}{Zongsoft.Common.Randomizer.GenerateString()}_{i}" }
			};
		}

		var count = await accessor.ImportAsync("Security.User", data);
		Assert.Equal(COUNT, count);

		var models = accessor.SelectAsync<IDictionary<string, object>>(
			"Security.User",
			Condition.GreaterThan(nameof(UserModel.UserId), 0) &
			Condition.Like(nameof(UserModel.Name), $"{PREFIX}%"));

		count = 0;
		await foreach(var model in models)
		{
			Assert.NotNull(model);
			Assert.NotEmpty(model);

			Assert.True(model.TryGetValue(nameof(UserModel.UserId), out var value));
			Assert.NotNull(value);
			Assert.True((uint)value > 0);

			Assert.True(model.TryGetValue(nameof(UserModel.Name), out value));
			Assert.NotNull(value);
			Assert.StartsWith(PREFIX, (string)value);

			++count;
		}

		Assert.Equal(COUNT, count);
	}

	[Fact]
	public async Task ImportDictionarySequenceAsync()
	{
		const int COUNT = 100;

		if(!Global.IsTestingEnabled)
			return;

		IDataAccessor accessor = _database.Accessor;
		await accessor.DeleteAsync("Security.User", Condition.GreaterThanEqual(nameof(UserModel.UserId), 1000));

		var data = new Dictionary<string, object>[COUNT];
		for(int i = 0; i < COUNT; i++)
		{
			data[i] = new()
			{
				{ nameof(UserModel.Name), $"{PREFIX}{Zongsoft.Common.Randomizer.GenerateString()}_{i}" }
			};
		}

		var count = await accessor.ImportAsync("Security.User", data);
		Assert.Equal(COUNT, count);

		var models = accessor.SelectAsync<IDictionary<string, object>>(
			"Security.User",
			Condition.GreaterThan(nameof(UserModel.UserId), 0) &
			Condition.Like(nameof(UserModel.Name), $"{PREFIX}%"));

		count = 0;
		await foreach(var model in models)
		{
			Assert.NotNull(model);
			Assert.NotEmpty(model);

			Assert.True(model.TryGetValue(nameof(UserModel.UserId), out var value));
			Assert.NotNull(value);
			Assert.True((uint)value > 0);

			Assert.True(model.TryGetValue(nameof(UserModel.Name), out value));
			Assert.NotNull(value);
			Assert.StartsWith(PREFIX, (string)value);

			++count;
		}

		Assert.Equal(COUNT, count);
	}

	async ValueTask IAsyncDisposable.DisposeAsync()
	{
		if(!Global.IsTestingEnabled)
			return;

		var accessor = _database.Accessor;
		await accessor.DeleteAsync<UserModel>(Condition.Like(nameof(UserModel.Name), $"{PREFIX}%"));
	}

	private sealed class FaultingInput(IDataAccessor accessor, string command, bool failCleanup) : IAsyncEnumerable<User>, IAsyncEnumerator<User>
	{
		private CancellationToken _cancellation;
		private int _index;

		public DuckDBException Failure { get; private set; }
		public Exception Cleanup { get; } = new ApplicationException();
		public int Disposals { get; private set; }
		public User Current => new(900005, $"{PREFIX}Buffered");

		public IAsyncEnumerator<User> GetAsyncEnumerator(CancellationToken cancellationToken = default)
		{
			_cancellation = cancellationToken;
			return this;
		}

		public async ValueTask<bool> MoveNextAsync()
		{
			if(_index++ == 0)
				return true;

			// 首行已经缓冲，在同一事务内触发约束冲突，令追加器的最终刷新也失败。
			try
			{
				await accessor.ExecuteAsync(command, _cancellation);
				return false;
			}
			catch(DuckDBException error)
			{
				this.Failure = error;
				throw;
			}
		}

		public ValueTask DisposeAsync()
		{
			this.Disposals++;
			return failCleanup ? ValueTask.FromException(this.Cleanup) : ValueTask.CompletedTask;
		}
	}

	[Model("Security.User")]
	internal struct User(uint userId, string name, string description = null)
	{
		public uint UserId = userId;
		public string Name = name;
		public string Description { get; set; } = description;
	}
}
