using System;
using System.Data;

using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Tests;

public sealed class ParameterExpressionTest
{
	[Theory]
	[InlineData(0, 0, null, null)]
	[InlineData(18, 0, 18, 0)]
	[InlineData(0, 3, null, 3)]
	public void FieldFacetsAndExplicitNull(int precision, int scale, int? expectedPrecision, int? expectedScale)
	{
		var property = new DataEntitySimplexProperty("Amount", DataType.Decimal, (byte)precision, (byte)scale, false) { Length = 32 };
		var field = new FieldIdentifier(property.Name) { Token = new DataEntityPropertyToken(property) };
		var unbound = Expression.Parameter(field, (SchemaMember)null);
		var assigned = Expression.Parameter(field, 4);
		var empty = Expression.Parameter(field, null, null);

		Assert.False(unbound.IsChanged);
		Assert.True(assigned.IsChanged);
		Assert.True(empty.IsChanged);
		Assert.Null(empty.Value);

		property.Length = 7;

		foreach(var expression in new[] { unbound, assigned, empty })
		{
			var copy = expression.Clone();

			Assert.Equal(expression.IsChanged, copy.IsChanged);
			Assert.Equal(DataType.Decimal, copy.Type);
			Assert.Equal(32, copy.Length);
			Assert.Equal(expectedPrecision, (int?)copy.Precision);
			Assert.Equal(expectedScale, (int?)copy.Scale);
			Assert.False(copy.Nullable);
		}
	}

	[Fact]
	public void UntypedValuesCanBeInferredAgain()
	{
		var field = new FieldIdentifier("Total");
		var missing = Expression.Parameter(field, (SchemaMember)null);

		Assert.Equal(DataType.Object, missing.Type);
		Assert.False(missing.IsChanged);
		Assert.True(Expression.Parameter("p", DataType.String, null).IsChanged);

		foreach(var parameter in new[] { Expression.Parameter(12), Expression.Parameter(field, 12), Expression.Parameter("p", DataType.Object, 12) })
		{
			Assert.Equal(DataType.Int32, parameter.Type);

			var copy = parameter.Clone();
			copy.Value = "text";

			Assert.Equal(DataType.String, copy.Type);

			copy.Value = DBNull.Value;

			Assert.Equal(DataType.String, copy.Type);

			copy.Value = DayOfWeek.Tuesday;

			Assert.Equal(DataType.Int32, copy.Type);
			Assert.Equal(2, copy.Value);
			Assert.Equal(12, parameter.Value);
		}
	}

	[Fact]
	public void NullCommandParameterIsRejected()
	{
		var error = Assert.Throws<ArgumentNullException>(() => Expression.Parameter((IDataCommandParameter)null));

		Assert.Equal("parameter", error.ParamName);
	}

	[Fact]
	public void DeclaredTypesSurviveAssignmentsAndClones()
	{
		foreach(var type in new[] { DataType.AnsiString, DataType.Json, DataType.DateTime2, DataType.Get("int[]"), DataType.Get("interval") })
		{
			var parameter = Expression.Parameter(new DataCommandParameter("input", type));

			Assert.False(parameter.IsChanged);

			parameter.Value = "value";

			Assert.Same(type, parameter.Type);

			var clone = parameter.Clone();
			clone.Value = 12;

			Assert.Same(type, clone.Type);
		}

		var inferred = Expression.Parameter(1);
		inferred.Type = DataType.Json;
		inferred.Value = "{}";

		Assert.Equal(DataType.Json, inferred.Type);
	}

	[Fact]
	public void LinkedValueUsesDestinationFacets()
	{
		var mapping = new Mapping();
		var entity = new DataEntity(null, "Parent");
		entity.Properties.Simplex("Code", DataType.String, true);
		mapping.Entities.Add(entity);
		var schema = Assert.IsType<Schema>(new SchemaParser(mapping).Parse(entity.Name, "Code", typeof(object)));
		var member = schema.Find("Code");
		var target = new DataEntitySimplexProperty("ParentCode", DataType.AnsiString, 24, false);
		var field = new FieldIdentifier(target.Name) { Token = new DataEntityPropertyToken(target) };
		var linked = Expression.Parameter(field, member);
		linked.Value = "ABC";

		Assert.Same(member, linked.Schema);
		Assert.Equal(DataType.AnsiString, linked.Type);
		Assert.Equal(24, linked.Length);
		Assert.False(linked.Nullable);

		var fallback = Expression.Parameter(new FieldIdentifier("Alias"), member);

		Assert.Equal(DataType.String, fallback.Type);
		Assert.Equal(100, fallback.Length);
		Assert.True(fallback.Nullable);
	}

	[Fact]
	public void InferDateOnly()
	{
		var value = new DateOnly(2024, 2, 29);
		Assert.Equal(DbType.Date, Expression.Parameter(value).Type.DbType);

		var parameter = Expression.Parameter(new DataCommandParameter("day", DataType.Date));
		parameter.Value = value;

		Assert.Equal(DbType.Date, parameter.Type.DbType);
		Assert.Equal(value, parameter.Value);
	}

	[Fact]
	public void InferTimeOnly()
	{
		var value = new TimeOnly(23, 59, 59, 123);
		Assert.Equal(DbType.Time, Expression.Parameter(value).Type.DbType);

		var parameter = Expression.Parameter(new DataCommandParameter("time", DataType.Time));
		parameter.Value = value;

		Assert.Equal(DbType.Time, parameter.Type.DbType);
		Assert.Equal(value, parameter.Value);
	}

	[Fact]
	public void TimeSpanPreservesDeclaredClockAndDurationTypes()
	{
		var time = Expression.Parameter("clock", DataType.Time);
		var interval = Expression.Parameter("duration", DataType.Get("interval"));

		time.Value = TimeSpan.FromHours(12);
		interval.Value = TimeSpan.FromHours(36);

		Assert.Equal(DataType.Time, time.Type);
		Assert.Equal(DataType.Get("interval"), interval.Type);
	}

	[Theory]
	[InlineData(DbType.Date)]
	[InlineData(DbType.Time)]
	public void NullPreservesParameterType(DbType type)
	{
		var parameter = Expression.Parameter("value", type);

		Assert.False(parameter.IsChanged);

		parameter.Value = DBNull.Value;

		Assert.True(parameter.IsChanged);
		Assert.Equal(type, parameter.Type.DbType);
		Assert.Same(DBNull.Value, parameter.Value);

		parameter.Value = type == DbType.Date ? new DateOnly(2024, 2, 29) : TimeOnly.MinValue;
		parameter.Value = null;

		Assert.Equal(type, parameter.Type.DbType);
		Assert.Null(parameter.Value);
	}
}
