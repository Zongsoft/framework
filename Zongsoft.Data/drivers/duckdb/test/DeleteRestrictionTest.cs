namespace Zongsoft.Data.DuckDB.Tests;

[Collection("Database")]
public class DeleteRestrictionTest(DatabaseFixture database) : Zongsoft.Data.Tests.DeleteRestrictionTestBase(database.Accessor, Global.IsTestingEnabled, DuckDBDriver.NAME, new DuckDBExpressionVisitor().Dialect, typeof(global::DuckDB.NET.Data.DuckDBException))
{
}
