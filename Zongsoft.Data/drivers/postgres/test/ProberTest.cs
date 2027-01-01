using System;
using System.Data.Common;
using System.Threading.Tasks;

using Npgsql;
using NpgsqlTypes;

using Zongsoft.Data.Common;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Features;
using Zongsoft.Data.Exploring;

namespace Zongsoft.Data.PostgreSql.Tests;

[CollectionDefinition(nameof(ProberRegistrationTest), DisableParallelization = true)]
[Collection(nameof(ProberRegistrationTest))]
public class ProberRegistrationTest
{
	[Fact]
	public void DriverRegistersProber() => Assert.NotNull(PostgreSqlDriver.Instance.Features.Get<IProberFeature>());

	[Fact]
	public void NativeTypeTakesPrecedence()
	{
		var convert = PostgreSqlDriver.Instance.Features.Get<Func<DbColumn, Field>>();

		Assert.Equal(DataType.Binary, convert(new Column("bytea", typeof(byte[]))).Type);
		Assert.Equal(DataType.Json, convert(new Column("json", typeof(string))).Type);
		Assert.Equal(DataType.Json, convert(new Column("jsonb", null)).Type);
		Assert.Equal(DataType.DateTimeOffset, convert(new Column("timestamptz", typeof(DateTime))).Type);
		Assert.Equal(DataType.Get("Json[]"), convert(new Column("_jsonb", typeof(string[]))).Type);
		Assert.Equal(DataType.Get("Int32[]"), convert(new Column("int4[]", null)).Type);
		Assert.Equal(DataType.Int32, convert(new Column("custom", typeof(int))).Type);
		Assert.Equal(DataType.Object, convert(new Column("custom", null)).Type);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ScriptParametersKeepNativeTypesAsync(bool strict)
	{
		var driver = PostgreSqlDriver.Instance;
		DataEnvironment.Drivers.Add(driver);

		try
		{
			var cancellation = TestContext.Current.CancellationToken;
			var mapping = new Mapping();
			var settings = Configuration.PostgreSqlConnectionSettingsDriver.Instance.GetSettings("Probe", "Database=Probe");
			await using var access = new DataAccessor("Probe", new DataAccessOptions([settings], mapping: mapping));
			var operation = new Procedure([
				new("Ids", DataType.Get("Int32[]")) { Alias = "ids" },
				new("Names", DataType.Get("String[]")),
				new("Label", DataType.String),
				new("Payload", DataType.Json),
				new("Periods", DataType.Get("Interval[]")),
				new("Bytes", DataType.Binary),
			])
			{
				Mutability = DataCommandMutability.None,
			};
			var command = mapping.Commands.Script(driver.Name, "SELECT @ids, @Names, @Label, @Payload, @Periods, @Bytes", operation);
			int[] ids = [1, 2];
			string[] names = ["A", "B"];
			TimeSpan[] periods = [TimeSpan.FromDays(2)];
			byte[] bytes = [1, 2, 3];
			using var context = new DataExecuteContext(access, command.QualifiedName, true, typeof(object), [
				new Parameter("Ids", ids), new Parameter("Names", names), new Parameter("Label", "West"),
				new Parameter("Payload", "{}"), new Parameter("Periods", periods), new Parameter("Bytes", bytes),
			], new DataExecuteOptions { Strict = strict });
			await using var session = context.Session;
			await using var statements = new PostgreSqlExecutionStatementBuilder().BuildAsync(context, cancellation).GetAsyncEnumerator(cancellation);

			Assert.True(await statements.MoveNextAsync());

			using var native = Assert.IsType<NpgsqlCommand>(driver.CreateCommand(context, statements.Current));
			var parameters = native.Parameters;

			Assert.Equal(NpgsqlDbType.Array | NpgsqlDbType.Integer, parameters["ids"].NpgsqlDbType);
			Assert.Equal(ids, Assert.IsType<int[]>(parameters["ids"].Value));

			Assert.Equal(NpgsqlDbType.Array | NpgsqlDbType.Text, parameters["Names"].NpgsqlDbType);
			Assert.Equal(names, Assert.IsType<string[]>(parameters["Names"].Value));

			Assert.Equal(NpgsqlDbType.Text, parameters["Label"].NpgsqlDbType);
			Assert.Equal(NpgsqlDbType.Json, parameters["Payload"].NpgsqlDbType);

			Assert.Equal(NpgsqlDbType.Array | NpgsqlDbType.Interval, parameters["Periods"].NpgsqlDbType);
			Assert.Equal(periods, Assert.IsType<TimeSpan[]>(parameters["Periods"].Value));

			Assert.Equal(NpgsqlDbType.Bytea, parameters["Bytes"].NpgsqlDbType);
			Assert.Equal(bytes, Assert.IsType<byte[]>(parameters["Bytes"].Value));

			foreach(var item in operation.Parameters)
			{
				var parameter = new NpgsqlParameter();
				driver.Setter.SetValue(parameter, DBNull.Value, item.Type);

				Assert.Equal(parameters[item.Alias ?? item.Name].NpgsqlDbType, parameter.NpgsqlDbType);
				Assert.Same(DBNull.Value, parameter.Value);
			}

			driver.Setter.SetValue(parameters["ids"], null);

			Assert.Equal(NpgsqlDbType.Array | NpgsqlDbType.Integer, parameters["ids"].NpgsqlDbType);
			Assert.Same(DBNull.Value, parameters["ids"].Value);
		}
		finally { DataEnvironment.Drivers.Remove(driver); }
	}

	private sealed class Column : DbColumn
	{
		public Column(string name, Type type)
		{
			this.ColumnName = "Value";
			this.DataTypeName = name;
			this.DataType = type;
		}
	}
}

[Collection("Database")]
public class ProberTest(DatabaseFixture database)
{
	[Fact]
	public async Task DescribeWithoutEvaluatingExpressionsAsync()
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		var cancellation = TestContext.Current.CancellationToken;
		var prober = database.Accessor.Explorer.Probers[PostgreSqlDriver.NAME];
		var parameter = new Procedure.Parameter("Store", DataType.Int32) { Alias = "id" };
		var script = "SELECT @id AS StoreId, CAST(1 AS decimal(16,2)) AS Total, 1 / 0 AS Broken";
		var operation = await prober.ProbeAsync(script, [parameter], cancellation);
		Assert.Equal("Store", Assert.Single(operation.Parameters).Name);
		Assert.Equal(3, operation.Result.Count);
		Assert.Equal(DataType.Int32, operation.Result["StoreId"].Type);
		Assert.Equal(DataType.Decimal, operation.Result["Total"].Type);
		Assert.Equal((byte)16, operation.Result["Total"].Precision);
		Assert.Equal((byte)2, operation.Result["Total"].Scale);

		var unknown = await prober.ProbeAsync("SELECT CAST(@amount AS int) AS Amount", [new("amount", DataType.Int32)], cancellation);
		Assert.Equal("amount", Assert.Single(unknown.Parameters).Name);
		Assert.Equal(DataType.Int32, Assert.Single(unknown.Result).Type);

		var typed = await prober.ProbeAsync("SELECT NULL::bytea AS Content, NULL::jsonb AS Payload, NULL::timestamptz AS Stamp, NULL::int[] AS Ids", cancellation);

		Assert.Equal(DataType.Binary, typed.Result["Content"].Type);
		Assert.Equal(DataType.Json, typed.Result["Payload"].Type);
		Assert.Equal(DataType.DateTimeOffset, typed.Result["Stamp"].Type);
		Assert.Equal(DataType.Get("Int32[]"), typed.Result["Ids"].Type);

		var operationWithArrays = await prober.ProbeAsync(DataCommandMutability.None,
			"SELECT @ids AS Ids, @payload AS Payload", [new("ids", DataType.Get("Int32[]")), new("payload", DataType.Json)], cancellation);

		Assert.Equal(DataType.Get("Int32[]"), operationWithArrays.Result["Ids"].Type);
		Assert.Equal(DataType.Json, operationWithArrays.Result["Payload"].Type);
	}
}
