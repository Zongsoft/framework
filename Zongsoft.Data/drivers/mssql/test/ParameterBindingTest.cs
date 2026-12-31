using System.Data;

using Zongsoft.Data.Common.Expressions;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.MsSql.Tests;

public class ParameterBindingTest
{
	[Fact]
	public void FieldAndSchemaUseTheTargetDeclaration()
	{
		var mapping = new Mapping();
		var entity = new DataEntity(null, "Sale");
		entity.Properties.Simplex("Amount", DataType.Decimal, 18, 0, true);
		mapping.Entities.Add(entity);
		var schema = Assert.IsType<Schema>(new SchemaParser(mapping).Parse(entity.Name, "Amount", typeof(object)));
		var member = schema.Find("Amount");
		var property = new DataEntitySimplexProperty("Total", DataType.UInt32, false);
		var field = new FieldIdentifier("Total") { Token = new(property) };
		var metadata = new DataCommand(null, "Read").Script(MsSqlDriver.NAME, "SELECT @p1, @p2, @label, @value");
		var statement = new ExecutionStatement(metadata);
		statement.Parameters.Add(Expression.Parameter(field, member, 12u));
		statement.Parameters.Add(Expression.Parameter(new FieldIdentifier("Amount"), member));
		statement.Parameters.Add(Expression.Parameter(new DataCommandParameter("label", DataType.AnsiString, 40, ParameterDirection.Output) { Nullable = true }));
		statement.Parameters.Add(Expression.Parameter(new DataCommandParameter("value", DataType.String, -1)));

		using var command = MsSqlDriver.Instance.CreateCommand(null, statement);

		Assert.False(command.Parameters["p1"].IsNullable);
		Assert.Equal(DbType.Int32, command.Parameters["p1"].DbType);

		Assert.True(command.Parameters["p2"].IsNullable);
		Assert.Equal((byte)18, command.Parameters["p2"].Precision);
		Assert.Equal((byte)0, command.Parameters["p2"].Scale);

		Assert.True(command.Parameters["label"].IsNullable);
		Assert.Equal(40, command.Parameters["label"].Size);
		Assert.Equal(DbType.AnsiString, command.Parameters["label"].DbType);

		Assert.NotEqual(-1, command.Parameters["value"].Size);
	}
}
