using System;
using System.IO;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Metadata;
using Zongsoft.Data.Metadata.Profiles;

namespace Zongsoft.Data.SQLite.Tests;

[Collection("Database")]
public class NullableUpdateTest(DatabaseFixture database)
{
	[Fact]
	public async Task UpdateDistinguishesMissingNullAndZeroAsync()
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");

		var name = $"NullableUpdate{Guid.NewGuid():N}";
		using var reader = new StringReader($"""
			<schema xmlns="http://schemas.zongsoft.com/data">
				<container name="">
					<entity name="{name}">
						<key><member name="Id" /></key>
						<property name="Id" type="int" nullable="false" />
						<property name="State" type="short" nullable="false" />
						<property name="Stage" type="short" nullable="true" />
						<property name="NextTime" type="long" nullable="true" />
					</entity>
				</container>
			</schema>
			""");

		IDataAccessor accessor = database.Accessor;
		var cancellation = TestContext.Current.CancellationToken;
		await using var connection = SQLiteDriver.Instance.CreateConnection(database.ConnectionSettings.Value);
		await connection.OpenAsync(cancellation);
		await using var command = connection.CreateCommand();
		command.CommandText = $"""
			CREATE TABLE {name} (Id INTEGER PRIMARY KEY, State INTEGER NOT NULL, Stage INTEGER, NextTime INTEGER,
				CHECK (State <> 1 OR Stage IS NULL));
			INSERT INTO {name} VALUES (1, 1, NULL, 42);
			""";
		await command.ExecuteNonQueryAsync(cancellation);

		try
		{
			database.Accessor.Mapping.Entities.Add(MetadataFile.Load(reader).Entities[name]);
			await UpdateAsync(new { Stage = Operand.Constant<short?>(null) }, "Stage IS NULL AND NextTime = 42");
			await UpdateAsync(new { Stage = (short?)null }, "Stage IS NULL AND NextTime = 42");
			await UpdateAsync(new ConvertedRow(), "Stage IS NULL AND NextTime IS NULL");
			await UpdateAsync(new { State = 2, Stage = (short?)0, NextTime = (long?)0 }, "Stage = 0 AND NextTime = 0");
			await UpdateAsync(new { Stage = (short?)null, NextTime = (long?)null }, "Stage IS NULL AND NextTime IS NULL");

			await UpdateAsync(new { Stage = (short)3, NextTime = 42L }, "Stage = 3 AND NextTime = 42");
			await UpdateAsync(DataDictionary.GetDictionary(new Dictionary<string, object> { ["NextTime"] = null }), "Stage = 3 AND NextTime IS NULL");
			await UpdateAsync(Model.Build<IRow>(row => row.NextTime = 42), "Stage = 3 AND NextTime = 42");
			await UpdateAsync(Model.Build<IRow>(row => row.Stage = null), "Stage IS NULL AND NextTime = 42");
			await UpdateAsync(new Dictionary<string, object> { ["NextTime"] = DBNull.Value }, "Stage IS NULL AND NextTime IS NULL");
		}
		finally
		{
			database.Accessor.Mapping.Entities.Remove(name);
			command.CommandText = $"DROP TABLE {name}";
			await command.ExecuteNonQueryAsync();
		}

		async Task UpdateAsync(object data, string predicate)
		{
			Assert.Equal(1, await accessor.UpdateAsync(name, data, Condition.Equal("Id", 1), cancellation));
			command.CommandText = $"SELECT COUNT(*) FROM {name} WHERE {predicate}";
			Assert.Equal(1L, await command.ExecuteScalarAsync(cancellation));
		}
	}

	private sealed class ConvertedRow
	{
		[TypeConverter(typeof(Int16Converter))]
		public short? Stage { get; init; }

		[TypeConverter(typeof(Int64Converter))]
		public long? NextTime { get; init; }
	}

	public interface IRow
	{
		short? Stage { get; set; }
		long? NextTime { get; set; }
	}
}
