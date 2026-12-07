namespace Zongsoft.Data.MySql.Tests;

[Collection("Database")]
public class DeleteRestrictionTest(DatabaseFixture database) : Zongsoft.Data.Tests.DeleteRestrictionTestBase(database.Accessor, Global.IsTestingEnabled, MySqlDriver.NAME, new MySqlExpressionVisitor().Dialect, typeof(DataConflictException))
{
}
