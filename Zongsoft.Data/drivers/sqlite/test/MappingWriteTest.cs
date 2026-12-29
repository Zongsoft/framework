using System;
using System.IO;
using System.Threading.Tasks;

using Zongsoft.Data.Metadata;
using Zongsoft.Data.Metadata.Profiles;

namespace Zongsoft.Data.SQLite.Tests;

[Collection("Database")]
public class MappingWriteTest(DatabaseFixture database)
{
	[Fact]
	public async Task ImmutableColumnsAreWrittenOnlyOnInsertAsync()
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		var name = $"Scalar{Guid.NewGuid():N}";
		using var reader = new StringReader($"""
			<schema xmlns="http://schemas.zongsoft.com/data">
				<container name="">
					<entity name="{name}">
						<key><member name="Id" /></key>
						<property name="Id" type="int" immutable="true" nullable="false" />
						<property name="Owner" type="int" immutable="true" nullable="true" />
						<property name="Value" type="int" nullable="false" />
					</entity>
				</container>
			</schema>
			""");
		var accessor = database.Accessor;
		database.Accessor.Mapping.Entities.Add(MetadataFile.Load(reader).Entities[name]);
		var command = database.Accessor.Mapping.Commands.Add($"Setup{name}");
		var check = database.Accessor.Mapping.Commands.Add($"Check{name}");

		try
		{
			await accessor.ExecuteAsync(command.Script(SQLiteDriver.NAME, $"CREATE TABLE {name} (Id INTEGER PRIMARY KEY, Owner INTEGER, Value INTEGER DEFAULT 0)").QualifiedName);

			Assert.Equal(1, await accessor.InsertAsync(name, new { Id = 1, Owner = 2, Value = 3 }));
			Assert.Equal(1, await accessor.UpdateAsync(name, new { Owner = 4, Value = 5 }, Condition.Equal("Id", 1)));
			await CheckAsync(1, 2, 5);
			await Assert.ThrowsAsync<DataException>(() => accessor.UpdateAsync(name, new { Owner = 4 }, Condition.Equal("Id", 1)).AsTask());

			Assert.Equal(1, await accessor.UpsertAsync(name, new { Id = 1, Owner = 6, Value = 7 }));
			await CheckAsync(1, 2, 7);
			Assert.Equal(1, await accessor.UpsertAsync(name, new { Id = 2, Owner = 8, Value = 9 }));
			await CheckAsync(2, 8, 9);

			Assert.Equal(0, await accessor.UpsertAsync(name, new { Id = 1, Owner = 10 }, "Id,Owner"));
			Assert.Equal(0, await accessor.UpsertAsync(name, new { Id = 1 }, "Id"));
			await CheckAsync(1, 2, 7);
		}
		finally
		{
			await accessor.ExecuteAsync(command.Script(SQLiteDriver.NAME, $"DROP TABLE IF EXISTS {name}").QualifiedName);
			database.Accessor.Mapping.Entities.Remove(name);
			database.Accessor.Mapping.Commands.Remove(command.QualifiedName);
			database.Accessor.Mapping.Commands.Remove(check.QualifiedName);
		}

		async Task CheckAsync(int id, int owner, int value)
		{
			check.Script(SQLiteDriver.NAME, $"SELECT COUNT(*) FROM {name} WHERE Id={id} AND Owner={owner} AND Value={value}");
			Assert.Equal(1L, await accessor.ExecuteScalarAsync(check.QualifiedName));
		}
	}
}
