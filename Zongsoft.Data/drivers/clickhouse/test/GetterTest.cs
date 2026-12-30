using System;
using System.Data;

using Zongsoft.Data.Common;

namespace Zongsoft.Data.ClickHouse.Tests;

public class GetterTest
{
	[Theory]
	[InlineData(typeof(bool))]
	[InlineData(typeof(int))]
	[InlineData(typeof(ulong))]
	[InlineData(typeof(double))]
	[InlineData(typeof(decimal))]
	public void NumericScalarsUseDriverGetter(Type type)
	{
		var driver = ClickHouseDriver.Instance;
		var provider = ScalarPopulatorProvider.Instance;

		Assert.Same(driver.Getter, provider.GetPopulator(driver, type, null));
		Assert.Same(driver.Getter, provider.GetPopulator(driver, typeof(Nullable<>).MakeGenericType(type), null));
	}

	[Theory]
	[InlineData(typeof(char))]
	[InlineData(typeof(char?))]
	[InlineData(typeof(DayOfWeek))]
	[InlineData(typeof(DayOfWeek?))]
	[InlineData(typeof(string))]
	[InlineData(typeof(byte[]))]
	[InlineData(typeof(DateTime?))]
	public void OtherScalarsKeepDefaultPopulator(Type type)
	{
		var provider = ScalarPopulatorProvider.Instance;
		var expected = provider.GetPopulator(null, type, null);
		Assert.Same(expected, provider.GetPopulator(ClickHouseDriver.Instance, type, null));
	}

	[Fact]
	public void EnumValuesRequireMatchingType()
	{
		using var table = new DataTable();
		table.Columns.Add("Day", typeof(object));
		table.Rows.Add(DayOfWeek.Monday);
		table.Rows.Add(DBNull.Value);
		table.Rows.Add(1UL);

		using var reader = table.CreateDataReader();
		var getter = ClickHouseDriver.Instance.Getter;

		Assert.True(reader.Read());
		Assert.Equal(DayOfWeek.Monday, getter.GetValue<DayOfWeek>(reader, 0));
		Assert.Equal(DayOfWeek.Monday, getter.GetValue<DayOfWeek?>(reader, 0));

		Assert.True(reader.Read());
		Assert.Null(getter.GetValue<DayOfWeek?>(reader, 0));
		Assert.Throws<InvalidCastException>(() => getter.GetValue<DayOfWeek>(reader, 0));

		Assert.True(reader.Read());
		Assert.Throws<InvalidCastException>(() => getter.GetValue<DayOfWeek>(reader, 0));
		Assert.Throws<InvalidCastException>(() => getter.GetValue<DayOfWeek?>(reader, 0));
	}

	[Fact]
	public void CharactersAndArraysKeepTheirOriginalTypes()
	{
		using var table = new DataTable();
		table.Columns.Add("Code", typeof(char));
		table.Columns.Add("Names", typeof(string[]));
		table.Columns.Add("Data", typeof(byte[]));
		table.Rows.Add('A', new[] { "Alice", "Bob" }, new byte[] { 1, 2 });
		table.Rows.Add(DBNull.Value, Array.Empty<string>(), DBNull.Value);

		using var reader = table.CreateDataReader();
		var getter = ClickHouseDriver.Instance.Getter;

		Assert.True(reader.Read());
		Assert.Equal('A', getter.GetValue<char?>(reader, 0));
		Assert.Equal(["Alice", "Bob"], getter.GetValue<string[]>(reader, 1));
		Assert.Equal(new byte[] { 1, 2 }, getter.GetValue<byte[]>(reader, 2));

		Assert.True(reader.Read());
		Assert.Null(getter.GetValue<char?>(reader, 0));
		Assert.Empty(getter.GetValue<string[]>(reader, 1));
		Assert.Null(getter.GetValue<byte[]>(reader, 2));
	}

	[Fact]
	public void ArrayValuesHandleNullAndTypeMismatch()
	{
		using var table = new DataTable();
		table.Columns.Add("Names", typeof(object));
		table.Rows.Add(DBNull.Value);
		table.Rows.Add(new int[] { 1, 2 });

		using var reader = table.CreateDataReader();
		var getter = ClickHouseDriver.Instance.Getter;

		Assert.True(reader.Read());
		Assert.Null(getter.GetValue<string[]>(reader, 0));

		Assert.True(reader.Read());
		Assert.Throws<InvalidCastException>(() => getter.GetValue<string[]>(reader, 0));
	}

	[Fact]
	public void FieldReaderUsesCurrentRecordAndOrdinal()
	{
		using var table = new DataTable();
		table.Columns.Add("Enabled", typeof(byte));
		table.Columns.Add("Visible", typeof(bool));
		table.Columns.Add("Name", typeof(string));
		table.Rows.Add((byte)1, false, "Alice");
		table.Rows.Add((byte)0, true, "Bob");

		using var reader = table.CreateDataReader();
		var getter = ClickHouseDriver.Instance.Getter;

		Assert.True(reader.Read());
		Assert.True(getter.GetValue<bool>(reader, 0));
		Assert.False(getter.GetValue<bool>(reader, 1));
		Assert.Equal("Alice", getter.GetValue<string>(reader, 2));

		Assert.True(reader.Read());
		Assert.False(getter.GetValue<bool>(reader, 0));
		Assert.True(getter.GetValue<bool>(reader, 1));
		Assert.Equal("Bob", getter.GetValue<string>(reader, 2));
	}

	[Fact]
	public void ReadsAreIndependentAcrossTargetTypes()
	{
		using var table = new DataTable();
		table.Columns.Add("Count", typeof(ulong));
		table.Rows.Add(42UL);
		table.Rows.Add(DBNull.Value);
		table.Rows.Add((ulong)int.MaxValue + 1);

		using var reader = table.CreateDataReader();
		var getter = ClickHouseDriver.Instance.Getter;

		Assert.True(reader.Read());
		Assert.Equal(42, getter.GetValue<int>(reader, 0));
		Assert.Equal(42m, getter.GetValue<decimal?>(reader, 0));

		Assert.True(reader.Read());
		Assert.Null(getter.GetValue<int?>(reader, 0));
		Assert.Throws<InvalidCastException>(() => getter.GetValue<int>(reader, 0));

		Assert.True(reader.Read());
		Assert.Throws<OverflowException>(() => getter.GetValue<int?>(reader, 0));
		Assert.Equal(2147483648m, getter.GetValue<decimal?>(reader, 0));
	}

	[Fact]
	public void ScalarAndMemberUseSameConversion()
	{
		using var table = new DataTable();
		table.Columns.Add("Count", typeof(ulong));
		table.Rows.Add(42UL);
		table.Rows.Add(DBNull.Value);
		table.Rows.Add(ulong.MaxValue);

		using var reader = table.CreateDataReader();
		var driver = ClickHouseDriver.Instance;
		var populator = ScalarPopulatorProvider.Instance.GetPopulator(driver, typeof(int?), reader);

		Assert.True(reader.Read());
		Assert.Equal(42, populator.Populate<int?>(reader));
		Assert.Equal(42, driver.Getter.GetValue<int?>(reader, 0));

		Assert.True(reader.Read());
		Assert.Null(populator.Populate<int?>(reader));
		Assert.Null(driver.Getter.GetValue<int?>(reader, 0));

		Assert.True(reader.Read());
		Assert.Throws<OverflowException>(() => populator.Populate<int?>(reader));
		Assert.Throws<OverflowException>(() => driver.Getter.GetValue<int?>(reader, 0));
	}
}
