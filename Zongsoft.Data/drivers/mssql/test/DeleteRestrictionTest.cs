namespace Zongsoft.Data.MsSql.Tests;

[Collection("Database")]
public class DeleteRestrictionTest(DatabaseFixture database) : Zongsoft.Data.Tests.DeleteRestrictionTestBase(database.Accessor, Global.IsTestingEnabled, MsSqlDriver.NAME, new MsSqlExpressionVisitor().Dialect, typeof(Microsoft.Data.SqlClient.SqlException))
{
}
