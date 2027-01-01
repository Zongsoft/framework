using System;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Tests.Models;

namespace Zongsoft.Data.SQLite.Tests;

[Collection("Database")]
public class ImportTest(DatabaseFixture database) : IAsyncDisposable
{
	private const string PREFIX = "$Imported:";
	private readonly DatabaseFixture _database = database;

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task DerivedContextPreservesImportTransactionAsync(bool suppressed)
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		const uint USER_ID = 900004;
		var condition = Condition.Equal(nameof(UserModel.UserId), USER_ID);
		await _database.Accessor.DeleteAsync<UserModel>(condition);

		await using(var root = new Transaction())
		{
			var options = new DataImportOptions { TransactionSuppressed = suppressed };
			using var context = new CustomContext(_database.Accessor, new User(USER_ID, $"{PREFIX}{Guid.NewGuid():N}"), options);
			var previous = DataEnvironment.Validators;

			try
			{
				DataEnvironment.Validators = new ValidatorProvider(previous, context, !suppressed);
				await context.Provider.ImportAsync(context, TestContext.Current.CancellationToken);
			}
			finally { DataEnvironment.Validators = previous; }

			Assert.Equal(!suppressed, options.TransactionSuppressed);
			Assert.Equal(1, context.Count);
			await root.RollbackAsync();
		}

		Assert.Equal(suppressed, await _database.Accessor.ExistsAsync<UserModel>(condition));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task MissingImportFeatureFailsBeforeWritingAsync(bool omitOptions)
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		const uint USER_ID = 900005;
		var condition = Condition.Equal(nameof(UserModel.UserId), USER_ID);
		await _database.Accessor.DeleteAsync<UserModel>(condition);

		await using(var root = new Transaction())
		{
			using var context = new CustomContext(_database.Accessor, new User(USER_ID, $"{PREFIX}{Guid.NewGuid():N}"), new DataImportOptions(), omitOptions);
			await Assert.ThrowsAsync<InvalidOperationException>(() => context.Source.Driver.Importer.ImportAsync(context, TestContext.Current.CancellationToken).AsTask());
			Assert.Equal(0, context.Count);
			await root.CommitAsync();
		}

		Assert.False(await _database.Accessor.ExistsAsync<UserModel>(condition));
	}

	private interface IExtension : IDataAccessContext { }
	private interface IGetter : Common.IDataRecordGetter { }
	private interface ISetter : Common.IDataParameterSetter { }

	private sealed class CustomContext(DataAccessor access, User row, DataImportOptions options, bool? omitOptions = null) :
		DataImportContext(access, "Security.User", new[] { row }, [nameof(User.UserId), nameof(User.Name)], options), IExtension
	{
		public override TFeature GetFeature<TFeature>()
		{
			if(omitOptions == true && typeof(TFeature) == typeof(DataImportOptions) ||
			   omitOptions == false && typeof(TFeature) == typeof(Func<bool, CancellationToken, ValueTask<Common.DataSession.ConnectionLease>>))
				return default;

			return base.GetFeature<TFeature>();
		}
	}

	private sealed class ValidatorProvider(IDataValidatorProvider previous, DataImportContext import, bool suppressed) : IDataValidatorProvider
	{
		public IDataValidator GetValidator(IDataAccessContextBase context)
		{
			if(ReferenceEquals(context, import))
			{
				Assert.Null(import.GetFeature<IGetter>());
				Assert.Null(import.GetFeature<ISetter>());
				import.Options.TransactionSuppressed = suppressed;
			}

			return previous.GetValidator(context);
		}
	}

	[Fact]
	public async Task DirectImportRejectsWaitingForItsRootAsync()
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		await using var root = new Transaction();
		using var context = new DataImportContext(_database.Accessor, "Security.User", Rows(), [nameof(User.UserId), nameof(User.Name)]);
		await context.Source.Driver.Importer.ImportAsync(context, TestContext.Current.CancellationToken);
		Assert.Equal(1, context.Count);
		Assert.False(root.Context.IsCompletionRequested);
		await root.RollbackAsync();

		async IAsyncEnumerable<User> Rows()
		{
			await Task.Yield();
			await Assert.ThrowsAsync<InvalidOperationException>(() => root.RollbackAsync().WaitAsync(TimeSpan.FromSeconds(5)));
			yield return new User(900003, $"{PREFIX}{Guid.NewGuid():N}");
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ImportPreservesOperationAndDisposalFailuresAsync(bool failRead)
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		const uint USER_ID = 900002;
		var condition = Condition.Equal(nameof(UserModel.UserId), USER_ID);
		var accessor = _database.Accessor;
		await accessor.DeleteAsync<UserModel>(condition);
		var input = new FailingInput(new User(USER_ID, $"{PREFIX}{Guid.NewGuid():N}"), failRead);
		var error = await Assert.ThrowsAsync<AggregateException>(() => accessor.ImportAsync("Security.User", input, [nameof(User.UserId), nameof(User.Name)], null, TestContext.Current.CancellationToken).AsTask());

		Assert.Equal(2, error.InnerExceptions.Count);
		if(failRead)
			Assert.Same(input.ReadError, error.InnerExceptions[0]);
		else
		{
			var constraint = Assert.IsType<DataConstraintException>(error.InnerExceptions[0]);
			Assert.Equal(1555, constraint.Code);
			Assert.IsType<Microsoft.Data.Sqlite.SqliteException>(constraint.InnerException);
		}

		Assert.Same(input.CleanupError, error.InnerExceptions[1]);
		Assert.Equal(1, input.Disposals);
		Assert.False(await accessor.ExistsAsync<UserModel>(condition));
	}

	[Fact]
	public async Task DirectImportClearsCountAfterIndependentRollbackAsync()
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		const uint USER_ID = 900006;
		var condition = Condition.Equal(nameof(UserModel.UserId), USER_ID);
		var accessor = _database.Accessor;
		await accessor.DeleteAsync<UserModel>(condition);
		var input = new FailingInput(new User(USER_ID, $"{PREFIX}{Guid.NewGuid():N}"), true);

		await using(var root = new Transaction())
		{
			using var context = new DataImportContext(accessor, "Security.User", input, [nameof(User.UserId), nameof(User.Name)], DataImportOptions.SuppressTransaction().Build());
			var error = await Assert.ThrowsAsync<AggregateException>(() => context.Source.Driver.Importer.ImportAsync(context, TestContext.Current.CancellationToken).AsTask());

			Assert.Equal(new[] { input.ReadError, input.CleanupError }, error.InnerExceptions);
			Assert.Equal(1, input.Disposals);
			Assert.Equal(0, context.Count);
			await root.CommitAsync();
		}

		Assert.False(await accessor.ExistsAsync<UserModel>(condition));
	}

	private sealed class FailingInput(User user, bool failRead) : IAsyncEnumerable<User>, IAsyncEnumerator<User>
	{
		private int _index;
		public User Current => user;
		public Exception ReadError { get; } = new FormatException();
		public Exception CleanupError { get; } = new ApplicationException();
		public int Disposals { get; private set; }

		public IAsyncEnumerator<User> GetAsyncEnumerator(CancellationToken cancellationToken = default) => this;
		public ValueTask<bool> MoveNextAsync() => ++_index == 2 && failRead ? ValueTask.FromException<bool>(this.ReadError) : ValueTask.FromResult(_index <= 2);
		public ValueTask DisposeAsync()
		{
			this.Disposals++;
			return ValueTask.FromException(this.CleanupError);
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

	[Model("Security.User")]
	internal struct User(uint userId, string name, string description = null)
	{
		public uint UserId = userId;
		public string Name = name;
		public string Description { get; set; } = description;
	}
}
