using System;
using System.IO;
using System.Linq;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Collections.Generic;

using Zongsoft.Data.Common;
using Zongsoft.Data.Features;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Tests;

public abstract class DriverFeatureTestBase(IDataDriver driver, bool updateOlder, bool multitable, bool insertReturning = true, bool connectionSharing = false)
{
	internal static void AssertPackageAssemblies<TDriver>() where TDriver : IDataDriver
	{
		var assemblies = new[] { typeof(Transaction).Assembly, typeof(DataSession).Assembly, typeof(TDriver).Assembly };
		var hashes = Environment.GetEnvironmentVariable("ZONGSOFT_DATA_TEST_PACKAGE_HASHES")?.Split(',');

		if(hashes != null)
			Assert.Equal(assemblies.Length, hashes.Length);

		for(int i = 0; i < assemblies.Length; i++)
		{
			var assembly = assemblies[i];
			Assert.Equal(assembly.GetName().Name + ".dll", Path.GetRelativePath(AppContext.BaseDirectory, assembly.Location));

			if(hashes != null)
			{
				using var stream = File.OpenRead(assembly.Location);
				Assert.Equal(hashes[i], Convert.ToHexString(SHA256.HashData(stream)));
			}
		}
	}

	[Fact]
	public void UpsertWithOnlyImmutableColumnsDoesNotReplaceStoredValues()
	{
		var entity = new Metadata.DataEntity(null, "Sample");
		var id = entity.Properties.Simplex("Id", DataType.Int32, false, true);
		var owner = entity.Properties.Simplex("Owner", DataType.Int32, false, true);
		entity.SetKey("Id");
		var statement = new UpsertStatement(entity, null);
		statement.Fields.Add(statement.Table.CreateField(id));
		statement.Fields.Add(statement.Table.CreateField(owner));
		statement.Values.Add(Expression.Constant(1));
		statement.Values.Add(Expression.Constant(2));

		using var command = driver.CreateCommand(null, statement);
		Assert.Contains("Owner", command.CommandText);
		Assert.DoesNotContain("excluded.", command.CommandText, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("=VALUES(", command.CommandText, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("WHEN MATCHED", command.CommandText, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public void BindDateOnlyAndTimeOnly()
	{
		var day = new DateOnly(2024, 2, 29);
		var time = new TimeOnly(23, 59, 59, 123, 456);

		var statement = new SelectStatement();
		var dateParameter = statement.Parameters.Add("day", DataType.Date);
		var timeParameter = statement.Parameters.Add("time", DataType.Time);
		dateParameter.Value = day;
		timeParameter.Value = time;

		statement.Select.Members.Add(dateParameter);
		statement.Select.Members.Add(timeParameter);

		using var command = driver.CreateCommand(null, statement);

		Assert.Equal(DbType.Date, command.Parameters[0].DbType);
		Assert.Equal(DbType.Time, command.Parameters[1].DbType);
		Assert.Equal(day, command.Parameters[0].Value);
		Assert.Equal(time, command.Parameters[1].Value);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void BindNullValues(bool databaseNull)
	{
		var statement = new SelectStatement();
		var types = new[]
		{
			DataType.Date, DataType.Time, DataType.DateTime, DataType.DateTimeOffset,
			DataType.Int16, DataType.Int64, DataType.UInt32, DataType.Decimal, DataType.Boolean, DataType.Guid, DataType.String,
		};

		foreach(var type in types)
		{
			var parameter = statement.Parameters.Add($"p{statement.Parameters.Count}", type);
			parameter.Value = databaseNull ? DBNull.Value : null;
			Assert.Equal(type, parameter.Type);
			statement.Select.Members.Add(parameter);
		}

		using var command = driver.CreateCommand(null, statement);

		for(int i = 0; i < types.Length; i++)
		{
			var parameter = command.Parameters[i];
			Assert.Same(DBNull.Value, parameter.Value);

			if(driver.Setter != null)
			{
				driver.Setter.SetValue(parameter, databaseNull ? null : DBNull.Value);
				Assert.Same(DBNull.Value, parameter.Value);
			}
		}
	}

	[Theory]
	[InlineData(DbType.Int16, (short)0)]
	[InlineData(DbType.Int64, 0L)]
	public void BindIntegerZeroAndNull(DbType type, object zero)
	{
		var statement = new SelectStatement();
		var number = statement.Parameters.Add("number", type);
		number.Value = zero;
		statement.Select.Members.Add(number);

		using var command = driver.CreateCommand(null, statement);
		var parameter = command.Parameters[0];
		Assert.Equal(zero, parameter.Value);

		if(driver.Setter != null)
		{
			driver.Setter.SetValue(parameter, null);
			Assert.Same(DBNull.Value, parameter.Value);
			Assert.Equal(type, parameter.DbType);
		}
	}

	protected async Task ReadDateAndTimeAsync()
	{
		var cancellation = TestContext.Current.CancellationToken;
		var day = new DateOnly(2024, 2, 29);
		var time = new TimeOnly(23, 59, 59, 123, 456);

		var statement = new SelectStatement();
		var dateParameter = statement.Parameters.Add("day", DataType.Date);
		var timeParameter = statement.Parameters.Add("clock", DataType.Time);
		statement.Select.Members.Add(dateParameter);
		statement.Select.Members.Add(timeParameter);

		await using var connection = driver.CreateConnection();
		connection.ConnectionString = "Data Source=:memory:";
		await connection.OpenAsync(cancellation);

		foreach(var empty in new[] { false, true })
		{
			dateParameter.Value = empty ? null : day;
			timeParameter.Value = empty ? DBNull.Value : time;

			await using var command = driver.CreateCommand(null, statement);
			command.Connection = connection;

			await using var reader = await command.ExecuteReaderAsync(cancellation);

			Assert.True(await reader.ReadAsync(cancellation));
			Assert.Equal(empty, reader.IsDBNull(0));
			Assert.Equal(empty, reader.IsDBNull(1));
			Assert.Equal(empty ? null : day, reader.GetValue<DateOnly?>(0));
			Assert.Equal(empty ? null : time, reader.GetValue<TimeOnly?>(1));
		}
	}

	[Fact]
	public void ReturningDeclaresOperationAndValueKinds()
	{
		var feature = Assert.IsAssignableFrom<IReturningFeature>(driver.Features.Get<IReturningFeature>());

		Assert.True(feature.Supports(DataAccessMethod.Update, ReturningKind.Newer));
		Assert.Equal(updateOlder, feature.Supports(DataAccessMethod.Update, ReturningKind.Older));
		Assert.True(feature.Supports(DataAccessMethod.Delete, ReturningKind.Older));
		Assert.False(feature.Supports(DataAccessMethod.Delete, ReturningKind.Newer));
		Assert.Equal(insertReturning, feature.Supports(DataAccessMethod.Insert, ReturningKind.Newer));
		Assert.False(feature.Supports(DataAccessMethod.Insert, ReturningKind.Older));
		Assert.Equal(insertReturning, feature.Supports(DataAccessMethod.Upsert, ReturningKind.Newer));
		Assert.Equal(insertReturning && updateOlder, feature.Supports(DataAccessMethod.Upsert, ReturningKind.Older));
		Assert.False(feature.Supports(DataAccessMethod.Update, (ReturningKind)999));
		Assert.Same(DataExecutor.Instance, driver.Executor);
	}

	[Fact]
	public void RegisteredFeaturesDescribeDriverCapabilities()
	{
		var feature = driver.Features.Get<IMultitableFeature>();

		Assert.Equal(multitable, feature?.CanUpdate ?? false);
		Assert.Equal(multitable, feature?.CanDelete ?? false);
		Assert.False(driver.Features.Get<ITransactionFeature>()?.Suppressed ?? false);
		Assert.Equal(connectionSharing, driver.Features.Get<IConnectionSharingFeature>() != null);
		Assert.Same(driver.Features.Get<IReturningFeature>(),
			Assert.Single(driver.Features, registration => registration.Key == typeof(IReturningFeature)).Value);
		Assert.Equal(driver.Features.Count, driver.Features.ToList().Count);
	}

	[Theory]
	[InlineData("Server=localhost", true)]
	[InlineData("Server=localhost;MultipleActiveResultSets=True", true)]
	[InlineData("Server=localhost;MultipleActiveResultSets=False", false)]
	public void ConnectionSharingDependsOnDriverAndSettings(string settings, bool enabled)
	{
		var source = new DataSource("ConnectionSharing", settings);
		Assert.Empty(source.Features);

		source.Features.Set<IConnectionSharingFeature>(driver.Features.Get<IConnectionSharingFeature>());

		Assert.Equal(connectionSharing && enabled,
			source.Features.Get<IConnectionSharingFeature>()?.CanShare(source) == true);

		source.Features.Set<IConnectionSharingFeature>(ConnectionSharingFeature.Instance);

		Assert.False(source.Features.Get<IConnectionSharingFeature>().CanShare(source));
		Assert.Equal(connectionSharing && enabled, driver.Features.Get<IConnectionSharingFeature>()?.CanShare(source) == true);
	}

	[Fact]
	public void DataSourceOverrideDoesNotChangeDriver()
	{
		var features = new FeatureCollection(driver.Features);
		var original = driver.Features.Get<IReturningFeature>();
		var replacement = new ReturningFeature(false);
		features.Set<IReturningFeature>(replacement);

		Assert.Same(replacement, features.Get<IReturningFeature>());
		Assert.Same(original, driver.Features.Get<IReturningFeature>());

		features.Set<IReturningFeature>(null);

		Assert.Same(original, features.Get<IReturningFeature>());
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task DriverExecutorPreparesWholeGroupBeforeOpeningConnection(bool canceled)
	{
		using var cancellation = new CancellationTokenSource();
		var context = new ExecutionContext();
		var first = new SelectStatement();
		var second = new SelectStatement();
		var failure = canceled ? (Exception)new OperationCanceledException(cancellation.Token) : new InvalidOperationException();
		var preparations = 0;
		var completions = 0;
		var feature = new ExecutionFeature
		{
			Before = (current, statements, token) =>
			{
				Assert.Same(context, current);
				Assert.Equal(cancellation.Token, token);
				Assert.Equal(new IStatementBase[] { first, second }, statements);
				preparations++;

				if(canceled)
					cancellation.Cancel();

				return ValueTask.FromException(failure);
			},
			After = (_, _, _) => { completions++; return ValueTask.CompletedTask; },
		};
		first.Features.Set<IStatementExecutionFeature>(feature);
		second.Features.Set<IStatementExecutionFeature>(feature);

		var exception = await Record.ExceptionAsync(() => driver.Executor.ExecuteAsync(context,
			new StatementGroup([first, new StatementGroup([second])]), cancellation.Token).AsTask());

		Assert.Same(failure, exception);
		Assert.Equal(1, preparations);
		Assert.Equal(0, completions);
		Assert.Equal(0, context.ConnectionRequests);
	}

	[Fact]
	public async Task DriverExecutorCompletesSharedGroupFeatureOnce()
	{
		var context = new ExecutionContext();
		var inner = new StatementGroup([]);
		var outer = new StatementGroup([inner]);
		var events = new List<string>();
		IReadOnlyList<IStatementBase> declarations = null;
		var feature = new ExecutionFeature
		{
			Before = (_, statements, _) =>
			{
				Assert.Equal(new IStatementBase[] { outer, inner }, statements);
				declarations = statements;
				events.Add("before");
				return ValueTask.CompletedTask;
			},
			After = (_, statements, _) =>
			{
				Assert.Same(declarations, statements);
				events.Add("after");
				return ValueTask.CompletedTask;
			},
		};
		outer.Features.Set<IStatementExecutionFeature>(feature);
		inner.Features.Set<IStatementExecutionFeature>(feature);

		await driver.Executor.ExecuteAsync(context, outer);

		Assert.Equal(new[] { "before", "after" }, events);
		Assert.Equal(0, context.ConnectionRequests);
	}

	private sealed class ExecutionFeature : IStatementExecutionFeature
	{
		public Func<IDataAccessContext, IReadOnlyList<IStatementBase>, CancellationToken, ValueTask> Before { get; init; }
		public Func<IDataAccessContext, IReadOnlyList<IStatementBase>, CancellationToken, ValueTask> After { get; init; }
		public ValueTask OnExecutingAsync(IDataAccessContext context, IReadOnlyList<IStatementBase> statements, CancellationToken cancellation = default) => this.Before(context, statements, cancellation);
		public ValueTask OnExecutedAsync(IDataAccessContext context, IReadOnlyList<IStatementBase> statements, CancellationToken cancellation = default) => this.After(context, statements, cancellation);
	}

	private sealed class ExecutionContext : IDataAccessContext
	{
		public int ConnectionRequests { get; private set; }
		public string Name => "DriverFeatures";
		public DataAccessMethod Method => DataAccessMethod.Select;
		public IDataAccess DataAccess => throw new NotSupportedException();
		public ClaimsPrincipal Principal => null;
		public IDataSource Source
		{
			get
			{
				this.ConnectionRequests++;
				throw new NotSupportedException();
			}
		}
		public IDataProvider Provider => throw new NotSupportedException();
		public DataSession Session
		{
			get
			{
				this.ConnectionRequests++;
				throw new NotSupportedException();
			}
		}
		public TFeature GetFeature<TFeature>() => default;
	}

}
