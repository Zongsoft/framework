using System;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Microsoft.Data.Sqlite;

using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.SQLite.Tests;

[Collection(nameof(ProberTest))]
public class InterceptionTest
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task BoundCommandAndSchemaAsync(bool empty)
	{
		var cancellation = TestContext.Current.CancellationToken;
		var observer = new Observer();
		DataEnvironment.Drivers.Add(SQLiteDriver.Instance);
		DataEnvironment.Interceptors.Add(observer);

		try
		{
			var settings = Configuration.SQLiteConnectionSettingsDriver.Instance.GetSettings("Observe", "DataSource=:memory:");
			var mapping = new Mapping();
			await using var access = new DataAccessor("Observe", new DataAccessOptions([settings], mapping: mapping));
			access.Interceptors.Add(new Rewrite());
			var script = empty ? "SELECT @id AS StoreId WHERE 0" : "SELECT @id AS StoreId";
			var command = mapping.Commands.Add("Sales.Daily").Script(SQLiteDriver.NAME, script, new DataCommandParameter("id", DataType.Int32));
			var rows = access.ExecuteAsync<int>(command.QualifiedName, [new Parameter("id", 41)], new DataExecuteOptions { Strict = true }, cancellation);

			Assert.Null(observer.Text);

			var count = 0;
			await foreach(var value in rows)
			{
				Assert.Equal(42, value);
				count++;
			}

			Assert.Equal(empty ? 0 : 1, count);
			Assert.Equal(script + " /* ready */", observer.Text);
			Assert.Equal(42, observer.Value);
			Assert.Equal("StoreId", observer.Column);
			Assert.True(observer.Statistics.IsExhausted);
			Assert.Equal(count, observer.Statistics.RecordsRead);
		}
		finally
		{
			DataEnvironment.Interceptors.Remove(observer);
			DataEnvironment.Drivers.Remove(SQLiteDriver.Instance);
		}
	}

	[Theory]
	[InlineData(false, false, false)]
	[InlineData(false, true, false)]
	[InlineData(false, false, true)]
	[InlineData(true, false, false)]
	public async Task NestedQueryKeepsSchemaAndStatisticsAsync(bool write, bool stop, bool before)
	{
		var cancellation = TestContext.Current.CancellationToken;
		DataEnvironment.Drivers.Add(SQLiteDriver.Instance);

		try
		{
			var settings = Configuration.SQLiteConnectionSettingsDriver.Instance.GetSettings("Observe", "DataSource=:memory:");
			var mapping = new Mapping();
			mapping.Commands.Add("Setup", DataCommandMutability.Insert).Script(SQLiteDriver.NAME,
				"CREATE TABLE Sales(Id INTEGER NOT NULL, Note TEXT); INSERT INTO Sales VALUES(1,NULL),(2,NULL)");
			mapping.Commands.Add("Nested", DataCommandMutability.None).Script(SQLiteDriver.NAME, "SELECT 99");
			mapping.Commands.Add("Daily", write ? DataCommandMutability.Insert : DataCommandMutability.None).Script(SQLiteDriver.NAME,
				write ? "INSERT INTO Sales VALUES(3,NULL),(4,NULL) RETURNING Id, Note; SELECT 5" : "SELECT Id, Note FROM Sales");

			await using var access = new DataAccessor("Observe", new DataAccessOptions([settings], mapping: mapping));
			await using var transaction = new Transaction();
			await access.ExecuteAsync("Setup", cancellation);
			var observer = new NestedObserver(before);
			access.Interceptors.Add(observer);

			var count = 0;
			await foreach(var value in access.ExecuteAsync<int>("Daily", cancellation))
			{
				Assert.Equal((write ? 3 : 1) + count, value);
				count++;

				if(stop)
					break;
			}

			Assert.Equal(stop ? 1 : 2, count);
			Assert.Equal(1, observer.Fetched);
			Assert.Equal(1, observer.Queries);
			Assert.Equal(count, observer.Statistics.RecordsRead);
			Assert.Equal(!stop, observer.Statistics.IsExhausted);

			await transaction.CommitAsync(cancellation);
		}
		finally { DataEnvironment.Drivers.Remove(SQLiteDriver.Instance); }
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RuntimeFieldsAsync(bool empty)
	{
		var cancellation = TestContext.Current.CancellationToken;
		DataEnvironment.Drivers.Add(SQLiteDriver.Instance);

		try
		{
			var settings = Configuration.SQLiteConnectionSettingsDriver.Instance.GetSettings("Observe", "DataSource=:memory:");
			var mapping = new Mapping();
			mapping.Commands.Add("Setup", DataCommandMutability.Insert).Script(SQLiteDriver.NAME,
				"CREATE TABLE Sales(Id INTEGER, Amount DECIMAL(18,4), Day DATE, Code VARCHAR(12), Content BLOB, Flag TINYINT(1)); " +
				"INSERT INTO Sales VALUES(1,123.45,'2025-01-02','A',X'FF',1)");
			mapping.Commands.Add("Daily", DataCommandMutability.None).Script(SQLiteDriver.NAME,
				"SELECT *, 42 AS X, NULL AS Y FROM Sales" + (empty ? " WHERE FALSE" : string.Empty));

			await using var access = new DataAccessor("Observe", new DataAccessOptions([settings], mapping: mapping));
			await using var transaction = new Transaction();
			await access.ExecuteAsync("Setup", cancellation);
			var observer = new FieldObserver();
			access.Interceptors.Add(observer);

			var count = 0;
			await foreach(var value in access.ExecuteAsync<int>("Daily", cancellation))
				count++;

			Assert.Equal(empty ? 0 : 1, count);

			var fields = observer.Fields;

			Assert.Equal(DataType.Decimal, fields[1].Type);
			Assert.Null(fields[1].Precision);
			Assert.Null(fields[1].Scale);

			Assert.Equal(DataType.Date, fields[2].Type);

			Assert.Equal(DataType.AnsiString, fields[3].Type);
			Assert.Null(fields[3].Length);

			Assert.Equal(DataType.Binary, fields[4].Type);
			Assert.Null(fields[4].Length);

			Assert.Equal(DataType.Object, fields[5].Type);
			Assert.Equal(empty ? DataType.Object : DataType.Int64, fields[6].Type);
			Assert.Equal(DataType.Object, fields[7].Type);

			await transaction.CommitAsync(cancellation);
		}
		finally { DataEnvironment.Drivers.Remove(SQLiteDriver.Instance); }
	}

	[Fact]
	public async Task MutationsAsync()
	{
		var cancellation = TestContext.Current.CancellationToken;
		var options = new SqliteConnectionStringBuilder
		{
			DataSource = Guid.NewGuid().ToString("N"),
			Mode = SqliteOpenMode.Memory,
			Cache = SqliteCacheMode.Shared,
			Pooling = false,
		};

		await using var connection = new SqliteConnection(options.ConnectionString);
		await connection.OpenAsync(cancellation);

		await using var command = connection.CreateCommand();
		command.CommandText = "CREATE TABLE Stores(Id INTEGER PRIMARY KEY, Name TEXT); INSERT INTO Stores VALUES(1, 'West')";
		await command.ExecuteNonQueryAsync(cancellation);

		DataEnvironment.Drivers.Add(SQLiteDriver.Instance);

		try
		{
			var settings = Configuration.SQLiteConnectionSettingsDriver.Instance.GetSettings("Observe", options.ConnectionString);
			var mapping = new Mapping();
			var entity = new DataEntity(null, "Stores");
			entity.Properties.Simplex("Id", DataType.Int32, false);
			entity.Properties.Simplex("Name", DataType.String, true);
			entity.SetKey("Id");
			mapping.Entities.Add(entity);

			await using var access = new DataAccessor("Observe", new DataAccessOptions([settings], mapping: mapping));
			var observer = new MutationObserver();
			access.Interceptors.Add(observer);

			var criteria = Condition.Equal("Id", 1);
			var updated = await access.UpdateAsync("Stores", new { Name = "East" }, criteria, cancellation);

			Assert.Equal(1, updated);
			Assert.Equal(updated, observer.Affected);

			var failure = observer.Failure = new InvalidOperationException();
			var error = await Assert.ThrowsAsync<InvalidOperationException>(() => access.DeleteAsync("Stores", criteria, cancellation).AsTask());

			Assert.Same(failure, error);

			command.CommandText = "SELECT Name FROM Stores WHERE Id=1";

			Assert.Equal("East", await command.ExecuteScalarAsync(cancellation));

			observer.Failure = null;
			var deleted = await access.DeleteAsync("Stores", criteria, cancellation);

			Assert.Equal(1, deleted);
			Assert.Equal(deleted, observer.Affected);
			Assert.Equal(3, observer.Completed);

			Assert.Null(await command.ExecuteScalarAsync(cancellation));
		}
		finally { DataEnvironment.Drivers.Remove(SQLiteDriver.Instance); }
	}

	private sealed class FieldObserver : IDataInterceptor
	{
		public IReadOnlyList<Exploring.Field> Fields { get; private set; }

		public async ValueTask OnFetchingAsync(DataInterceptionContext context, CancellationToken cancellation) =>
			this.Fields = await context.Reader.GetFieldsAsync(cancellation);
	}

	private sealed class NestedObserver(bool before) : IDataInterceptor
	{
		public int Fetched { get; private set; }
		public int Queries { get; private set; }
		public DataInterceptionStatistics Statistics { get; private set; }

		public ValueTask OnFetchingAsync(DataInterceptionContext context, CancellationToken cancellation) =>
			before ? this.QueryAsync(context, cancellation) : default;

		public ValueTask OnFetchedAsync(DataInterceptionContext context, CancellationToken cancellation)
		{
			this.Fetched++;
			this.Statistics = context.Statistics;
			return before ? default : this.QueryAsync(context, cancellation);
		}

		private async ValueTask QueryAsync(DataInterceptionContext context, CancellationToken cancellation)
		{
			var fields = await context.Reader.GetFieldsAsync(cancellation);
			var value = await context.Context.Accessor.ExecuteScalarAsync("Nested", cancellation);
			this.Queries++;

			Assert.Equal(99, Convert.ToInt32(value));

			var buffered = await context.Reader.GetFieldsAsync(cancellation);
			var columns = context.Reader.GetColumnSchema();

			Assert.False(fields[0].Nullable);
			Assert.True(fields[1].Nullable);

			Assert.Equal(fields[0].Nullable, buffered[0].Nullable);
			Assert.Equal(fields[1].Nullable, buffered[1].Nullable);

			Assert.Equal(fields[0].Nullable, columns[0].AllowDBNull);
			Assert.Equal(fields[1].Nullable, columns[1].AllowDBNull);
		}
	}

	private sealed class MutationObserver : IDataInterceptor
	{
		public Exception Failure { get; set; }
		public int? Affected { get; private set; }
		public int Completed { get; private set; }

		public ValueTask OnFetchingAsync(DataInterceptionContext context, CancellationToken cancellation) => throw new NotSupportedException();

		public ValueTask OnExecutedAsync(DataInterceptionContext context, CancellationToken cancellation)
		{
			this.Completed++;
			this.Affected = context.Statistics.RecordsAffected;

			if(this.Failure != null)
				throw this.Failure;

			return default;
		}
	}

	private sealed class Rewrite : IDataInterceptor
	{
		public ValueTask OnExecutingAsync(DataInterceptionContext context, CancellationToken cancellation)
		{
			var parameter = context.Command.Parameters[0];

			Assert.Equal(41, parameter.Value);

			parameter.Value = 42;
			context.Command.CommandText = context.Command.CommandText.TrimEnd() + " /* ready */";
			return default;
		}
	}

	private sealed class Observer : IDataInterceptor
	{
		public string Text { get; private set; }
		public object Value { get; private set; }
		public string Column { get; private set; }
		public DataInterceptionStatistics Statistics { get; private set; }

		public ValueTask OnExecutingAsync(DataInterceptionContext context, CancellationToken cancellation)
		{
			context.OnReady(ready =>
			{
				this.Text = ready.Command.CommandText;
				this.Value = ready.Command.Parameters[0].Value;
			});
			return default;
		}

		public async ValueTask OnFetchingAsync(DataInterceptionContext context, CancellationToken cancellation)
		{
			var columns = await context.Reader.GetColumnSchemaAsync(cancellation);
			var fields = await context.Reader.GetFieldsAsync(cancellation);
			this.Column = Assert.Single(fields).Name;

			Assert.Equal(this.Column, Assert.Single(columns).ColumnName);

			Assert.Equal(this.Column, Assert.Single(context.Reader.GetColumnSchema()).ColumnName);
		}

		public ValueTask OnExecutedAsync(DataInterceptionContext context, CancellationToken cancellation)
		{
			this.Statistics = context.Statistics;
			return default;
		}
	}
}
