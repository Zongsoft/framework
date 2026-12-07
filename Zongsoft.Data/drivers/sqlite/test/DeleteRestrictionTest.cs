namespace Zongsoft.Data.SQLite.Tests;

[Collection("Database")]
public class DeleteRestrictionTest(DatabaseFixture database) : Zongsoft.Data.Tests.DeleteRestrictionTestBase(database.Accessor, Global.IsTestingEnabled, SQLiteDriver.NAME, new SQLiteExpressionVisitor().Dialect, typeof(Microsoft.Data.Sqlite.SqliteException))
{
	protected override System.Threading.Tasks.ValueTask CreateDatabaseFailureAsync() => this.ExecuteAsync("""
		CREATE TRIGGER "DeleteRestriction_Abort" BEFORE DELETE ON "DeleteRestriction_Root"
		BEGIN SELECT RAISE(ABORT, 'Delete rejected by database'); END;
		""");
}
