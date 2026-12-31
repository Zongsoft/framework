using System;
using System.Data;
using System.Data.Common;
using System.Linq;
using System.Threading.Tasks;

namespace Zongsoft.Data.Tests;

public class DataReaderExtensionTest
{
	[Fact]
	public async Task ExternalReaderKeepsOrderAndPositionAsync()
	{
		using var first = new DataTable();
		first.Columns.Add("Id", typeof(int));
		first.Columns.Add("Body", typeof(byte[]));
		first.Rows.Add(31, new byte[256]);

		using var second = new DataTable();
		second.Columns.Add("Caption", typeof(string)).MaxLength = 64;

		await using var reader = new DataTableReader([first, second]);
		var cancellation = TestContext.Current.CancellationToken;

		var fields = await reader.GetFieldsAsync(cancellation);

		Assert.Equal(["Id", "Body"], fields.Select(field => field.Name));

		Assert.Equal(DataType.Int32, fields[0].Type);
		Assert.Null(fields[0].Length);

		Assert.Equal(DataType.Binary, fields[1].Type);

		var repeated = await reader.GetFieldsAsync(column => new Exploring.Field("Value", DataType.Get(column.DataType)), cancellation);

		Assert.Equal(["Value", "Value"], repeated.Select(field => field.Name));

		Assert.True(await reader.ReadAsync(cancellation));
		Assert.Equal(31, reader.GetInt32(0));
		Assert.Equal(256, ((byte[])reader[1]).Length);

		Assert.True(await reader.NextResultAsync(cancellation));
		var field = Assert.Single(await reader.GetFieldsAsync(cancellation));

		Assert.Equal("Caption", field.Name);
		Assert.Equal(64, field.Length);

		Assert.False(await reader.ReadAsync(cancellation));
	}

	[Fact]
	public void ConversionPreservesKnownFacets()
	{
		var field = new Column(typeof(decimal), 16, 0).ToField();

		Assert.Equal(DataType.Decimal, field.Type);
		Assert.Equal((byte)16, field.Precision);
		Assert.Equal((byte)0, field.Scale);
		Assert.False(field.Nullable);
		Assert.Null(field.Length);
		Assert.Null(field.Sortable);

		var binary = new Column(typeof(byte[]), 0, 0, -1).ToField();

		Assert.Null(binary.Length);

		var unknown = new Column(null, 256, -1).ToField();

		Assert.Equal(DataType.Object, unknown.Type);
		Assert.Null(unknown.Precision);
		Assert.Null(unknown.Scale);
	}

	private sealed class Column : DbColumn
	{
		public Column(Type type, int precision, int scale, int size = 12)
		{
			this.ColumnName = "Amount";
			this.DataType = type;
			this.NumericPrecision = precision;
			this.NumericScale = scale;
			this.ColumnSize = size;
			this.AllowDBNull = false;
		}
	}
}
