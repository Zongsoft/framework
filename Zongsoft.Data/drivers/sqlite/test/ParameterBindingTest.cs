using System.Threading.Tasks;

using Microsoft.Data.Sqlite;

using Zongsoft.Data.Common.Expressions;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.SQLite.Tests;

public class ParameterBindingTest
{
	[Fact]
	public async Task DefaultFieldLengthsDoNotTruncateValuesAsync()
	{
		var cancellation = TestContext.Current.CancellationToken;
		var text = new string('文', 257);
		var bytes = new byte[321];
		bytes[^1] = 0x7f;

		await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = ":memory:" }.ToString());
		await connection.OpenAsync(cancellation);

		await using(var create = connection.CreateCommand())
		{
			create.CommandText = "CREATE TABLE Samples(Label TEXT, Content BLOB)";
			await create.ExecuteNonQueryAsync(cancellation);
		}

		var metadata = new DataCommand(null, "Add", DataCommandMutability.Insert).Script(SQLiteDriver.NAME, "INSERT INTO Samples VALUES (@p1, @p2)");
		var statement = new ExecutionStatement(metadata);
		statement.Parameters.Add(Expression.Parameter(new FieldIdentifier("Label") { Token = new(new DataEntitySimplexProperty("Label", DataType.String, false)) }, text));
		statement.Parameters.Add(Expression.Parameter(new FieldIdentifier("Content") { Token = new(new DataEntitySimplexProperty("Content", DataType.Get(typeof(byte[])), false)) }, bytes));

		Assert.All(statement.Parameters, parameter => Assert.Equal(100, parameter.Length));

		await using(var insert = SQLiteDriver.Instance.CreateCommand(null, statement))
		{
			insert.Connection = connection;

			Assert.Equal(1, await insert.ExecuteNonQueryAsync(cancellation));
		}

		await using var read = connection.CreateCommand();
		read.CommandText = "SELECT Label, Content FROM Samples";
		await using var reader = await read.ExecuteReaderAsync(cancellation);

		var fields = await reader.GetFieldsAsync(cancellation);

		Assert.Equal(DataType.String, fields[0].Type);
		Assert.Equal(DataType.Binary, fields[1].Type);

		Assert.True(await reader.ReadAsync(cancellation));
		Assert.Equal(text, reader.GetString(0));
		Assert.Equal(bytes, reader.GetFieldValue<byte[]>(1));
	}
}
