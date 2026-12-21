using System.Runtime.CompilerServices;
using System.Threading.Tasks;

using MySqlConnector;

namespace Zongsoft.Data.MySql.Tests;

public class ErrorMappingTest
{
	[Theory]
	[InlineData(1062, "Duplicate entry 'a'b' for key 'Sample.IX_Foo'", DataConstraintKind.Unique, "Sample", "IX_Foo", "a'b")]
	[InlineData(1062, "Duplicate entry '1' for key 'PRIMARY'", DataConstraintKind.PrimaryKey, null, "PRIMARY", "1")]
	[InlineData(1586, "Duplicate entry '1' for key 'Sample.PRIMARY'", DataConstraintKind.PrimaryKey, "Sample", "PRIMARY", "1")]
	[InlineData(1062, "Duplicate entry '1' for key '", DataConstraintKind.Unique, null, null, null)]
	[InlineData(1062, "unrecognized", DataConstraintKind.Unique, null, null, null)]
	public async Task DuplicateKeyPreservesCauseWithoutRequiringMetadataAsync(int number, string message, DataConstraintKind kind, string table, string key, string value)
	{
		var error = Create((MySqlErrorCode)number, message);
		var result = Assert.IsType<DataConstraintException>(await MySqlDriver.Instance.OnErrorAsync(null, error));
		Assert.Same(error, result.InnerException);
		Assert.Equal(MySqlDriver.NAME, result.DriverName);
		Assert.Equal(number, result.Code);
		Assert.Equal(kind, result.Kind);
		Assert.Equal(table, result.Principal?.Name);
		Assert.Equal(key, result.Name);
		Assert.Equal(value, result.Value);
	}

	[Theory]
	[InlineData(1216)]
	[InlineData(1217)]
	[InlineData(1451)]
	[InlineData(1452)]
	public async Task ForeignKeyPreservesConflictAsync(int number)
	{
		var error = Create((MySqlErrorCode)number, "foreign key");
		var result = Assert.IsType<DataConflictException>(await MySqlDriver.Instance.OnErrorAsync(null, error));
		Assert.Same(error, result.InnerException);
		Assert.Equal(number, result.Code);
		Assert.Equal(MySqlDriver.NAME, result.DriverName);
	}

	[Theory]
	[InlineData("Data too long for column 'Title' at row 1", "Title")]
	[InlineData("incomplete '", null)]
	public async Task TruncationPreservesColumnAndCauseAsync(string message, string column)
	{
		var error = Create((MySqlErrorCode)1406, message);
		var result = Assert.IsType<DataArgumentException>(await MySqlDriver.Instance.OnErrorAsync(null, error));
		Assert.Same(error, result.InnerException);
		Assert.Equal(column, result.Name);
	}

	[Theory]
	[InlineData(1205)]
	[InlineData(1213)]
	[InlineData(1048)]
	public async Task UnmappedErrorsRemainProviderExceptionsAsync(int number)
	{
		var error = Create((MySqlErrorCode)number, "unmapped");
		Assert.Same(error, await MySqlDriver.Instance.OnErrorAsync(null, error));
	}

	//MySqlConnector 没有公开的异常构造方法，离线测试只构造错误，不建立连接。
	[UnsafeAccessor(UnsafeAccessorKind.Constructor)]
	private static extern MySqlException Create(MySqlErrorCode errorCode, string message);
}
