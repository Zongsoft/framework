using System;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Common;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.Tests;

public abstract class TemporalTestBase(IDataAccessor accessor, DataDriverBase driver, string settings, string timeType, bool enabled)
{
	protected virtual TimeOnly Clock => new(23, 59, 59, 123, 456);
	protected virtual TimeOnly ImportClock => this.Clock;

	protected virtual string GetTableDefinition(string id, string day, string time) =>
		$"({id} INT PRIMARY KEY, {day} DATE NULL, {time} {timeType} NULL)";

	[Fact]
	public Task InsertImportAndReadTemporalValuesAsync() => this.VerifyTemporalValuesAsync();

	protected async Task VerifyTemporalValuesAsync()
	{
		Assert.SkipUnless(enabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");

		var entity = new DataEntity(null, $"Temporal_{Guid.NewGuid():N}");
		entity.Properties.Simplex(nameof(Row.Id), DataType.Int32, false);
		entity.Properties.Simplex(nameof(Row.BusinessDay), DataType.Date, true);
		entity.Properties.Simplex(nameof(Row.StartTime), DataType.Time, true);
		entity.SetKey(nameof(Row.Id));

		var dialect = driver.Visitor.Dialect;
		var definition = this.GetTableDefinition(
			dialect.GetIdentifier(nameof(Row.Id)),
			dialect.GetIdentifier(nameof(Row.BusinessDay)),
			dialect.GetIdentifier(nameof(Row.StartTime)));

		await this.WithTableAsync(entity, definition, async (access, cancellation) =>
		{
			var date = new DateOnly(2024, 2, 29);
			var time = this.Clock;

			Assert.Equal(1, await access.InsertAsync(entity.Name, new Row { Id = 1, BusinessDay = date, StartTime = time }, cancellation));
			Assert.Equal(1, await access.InsertAsync(entity.Name, new Row { Id = 2 }, cancellation));

			var rows = new[]
			{
				new Row { Id = 3, BusinessDay = date, StartTime = this.ImportClock },
				new Row { Id = 4 },
				new Row { Id = 5, BusinessDay = date },
				new Row { Id = 6, StartTime = TimeOnly.MinValue },
			};

			Assert.Equal(rows.Length, await access.ImportAsync(entity.Name, rows, cancellation));

			var missing = new { Id = 7, BusinessDay = DBNull.Value, StartTime = DBNull.Value };
			Assert.Equal(1, await access.InsertAsync(entity.Name, missing, cancellation));
			Assert.Equal(1, await access.ImportAsync(entity.Name, new[] { missing with { Id = 8 } }, cancellation));

			var results = new Dictionary<int, Row>();

			await foreach(var row in access.SelectAsync<Row>(entity.Name, (ICondition)null, cancellation))
				results.Add(row.Id, row);

			Assert.Equal(8, results.Count);

			Assert.Equal(date, results[5].BusinessDay);
			Assert.Null(results[5].StartTime);

			Assert.Null(results[6].BusinessDay);
			Assert.Equal(TimeOnly.MinValue, results[6].StartTime);

			foreach(var id in new[] { 1, 3 })
			{
				Assert.Equal(date, results[id].BusinessDay);
				Assert.Equal(time, results[id].StartTime);
			}

			foreach(var id in new[] { 2, 4, 7, 8 })
			{
				Assert.Null(results[id].BusinessDay);
				Assert.Null(results[id].StartTime);
			}

			var criteria = Condition.Equal(nameof(Row.BusinessDay), date) & Condition.Equal(nameof(Row.StartTime), time);
			var matches = new List<int>();

			await foreach(var row in access.SelectAsync<Row>(entity.Name, criteria, cancellation))
				matches.Add(row.Id);

			matches.Sort();

			Assert.Equal([1, 3], matches);
		});
	}

	protected async Task WithTableAsync(DataEntity entity, string definition, Func<IDataAccessor, CancellationToken, Task> test)
	{
		var cancellation = TestContext.Current.CancellationToken;
		var table = driver.Visitor.Dialect.GetIdentifier(entity.Name);

		await using var connection = driver.CreateConnection(settings);
		await connection.OpenAsync(cancellation);

		await using var command = connection.CreateCommand();
		command.CommandText = $"CREATE TABLE {table} {definition}";
		await command.ExecuteNonQueryAsync(cancellation);

		try
		{
			accessor.Mapping.Entities.Add(entity);
			await test(accessor, cancellation);
		}
		finally
		{
			accessor.Mapping.Entities.Remove(entity.QualifiedName);

			command.CommandText = $"DROP TABLE {table}";
			await command.ExecuteNonQueryAsync(CancellationToken.None);
		}
	}

	public sealed class Row
	{
		public int Id { get; set; }
		public DateOnly? BusinessDay { get; set; }
		public TimeOnly? StartTime { get; set; }
	}
}
