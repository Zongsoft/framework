using System;
using System.Globalization;
using System.ComponentModel;

using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.Tests;

public class DataEntityPropertyTokenTest
{
	[Fact]
	public void ConvertOnlyNonNullValues()
	{
		var property = new DataEntitySimplexProperty(nameof(Row.Stage), DataType.Int16, true);
		var token = new DataEntityPropertyToken(property, typeof(Row).GetProperty(nameof(Row.Stage)));

		Verify("Ready", (short)1);
		Verify((short)0, (short)0);
		Verify(null, null);
		Verify(DBNull.Value, DBNull.Value);

		void Verify(object input, object expected)
		{
			var row = new Row { Stage = input };
			Assert.Equal(expected, token.GetValue(row, typeof(short)));
			Assert.True(token.TryGetValue(row, typeof(short), out var value));
			Assert.Equal(expected, value);
		}
	}

	private sealed class Row
	{
		[TypeConverter(typeof(StageConverter))]
		public object Stage { get; init; }
	}

	private sealed class StageConverter : TypeConverter
	{
		public override bool CanConvertTo(ITypeDescriptorContext context, Type destinationType) => destinationType == typeof(short);
		public override object ConvertTo(ITypeDescriptorContext context, CultureInfo culture, object value, Type destinationType) =>
			value is "Ready" ? (short)1 : throw new NotSupportedException();
	}
}
