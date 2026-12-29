using System;
using System.Threading.Tasks;

using Microsoft.Data.Sqlite;

using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.SQLite.Tests;

[Collection("Database")]
public class ErrorMappingTest(DatabaseFixture database)
{
	[Theory]
	[InlineData("1,2,NULL", 1555, DataConstraintKind.PrimaryKey)]
	[InlineData("2,1,NULL", 2067, DataConstraintKind.Unique)]
	[InlineData("2,2,99", 787, null)]
	[InlineData("2,2,99", 787, null, true)]
	[InlineData("1,2,NULL", 1555, DataConstraintKind.PrimaryKey, false, true)]
	[InlineData("2,1,NULL", 2067, DataConstraintKind.Unique, false, true)]
	[InlineData("2,2,99", 787, null, false, true)]
	public async Task EnginePreservesConstraintAndProviderCodesAsync(string values, int code, DataConstraintKind? kind, bool deferred = false, bool returning = false)
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		var name = $"Constraint{Guid.NewGuid():N}";
		var command = database.Accessor.Mapping.Commands.Add(name).Script(SQLiteDriver.NAME, $"""
			CREATE TABLE {name} (Id INTEGER PRIMARY KEY, Value INTEGER UNIQUE, Parent INTEGER REFERENCES {name}(Id) {(deferred ? "DEFERRABLE INITIALLY DEFERRED" : "")});
			INSERT INTO {name} VALUES (1,1,NULL);
			INSERT INTO {name} VALUES ({values}){(returning ? " RETURNING Id" : "")};
			""");

		try
		{
			DataAccessException error;
			if(returning)
			{
				await using var iterator = database.Accessor.ExecuteAsync<int>(command.QualifiedName).GetAsyncEnumerator();
				error = await Assert.ThrowsAnyAsync<DataAccessException>(() => iterator.MoveNextAsync().AsTask());
			}
			else
				error = await Assert.ThrowsAnyAsync<DataAccessException>(() => database.Accessor.ExecuteAsync(command.QualifiedName).AsTask());

			if(kind.HasValue)
				Assert.Equal(kind.Value, Assert.IsType<DataConstraintException>(error).Kind);
			else
				Assert.IsType<DataConflictException>(error);

			Assert.Equal(SQLiteDriver.NAME, error.DriverName);
			Assert.Equal(code, error.Code);
			var original = Assert.IsType<SqliteException>(error.InnerException);
			Assert.Equal(19, original.SqliteErrorCode);
			Assert.Equal(code, original.SqliteExtendedErrorCode);
		}
		finally
		{
			database.Accessor.Mapping.Commands.Remove(command.QualifiedName);
		}
	}

	[Fact]
	public async Task RowIdConflictPreservesPrimaryKeyCodeAsync()
	{
		var original = new SqliteException("rowid", 19, 2579);
		var result = Assert.IsType<DataConstraintException>(await SQLiteDriver.Instance.OnErrorAsync(null, original));
		Assert.Same(original, result.InnerException);
		Assert.Equal(2579, result.Code);
		Assert.Equal(DataConstraintKind.PrimaryKey, result.Kind);
	}

	[Theory]
	[InlineData(5, 5)]
	[InlineData(5, 517)]
	[InlineData(6, 6)]
	[InlineData(19, 19)]
	[InlineData(19, 275)]
	[InlineData(19, 1299)]
	[InlineData(19, 1811)]
	public async Task UnmappedErrorsRemainProviderExceptionsAsync(int code, int extended)
	{
		var original = new SqliteException("unmapped", code, extended);
		Assert.Same(original, await SQLiteDriver.Instance.OnErrorAsync(null, original));
	}
}
