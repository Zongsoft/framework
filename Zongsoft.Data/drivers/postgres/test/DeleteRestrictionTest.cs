namespace Zongsoft.Data.PostgreSql.Tests;

[Collection("Database")]
public class DeleteRestrictionTest(DatabaseFixture database) : Zongsoft.Data.Tests.DeleteRestrictionTestBase(database.Accessor, Global.IsTestingEnabled, PostgreSqlDriver.NAME, new PostgreSqlExpressionVisitor().Dialect, typeof(DataConflictException))
{
}
