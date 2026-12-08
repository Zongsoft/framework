using System;
using System.Collections.Generic;

namespace Zongsoft.Data.Tests;

public class CriteriaTest
{
	[Fact]
	public void Test()
	{
		var criteria = Model.Build<DummyCriteria>();

		Assert.Null(criteria.CorporationId);
		Assert.Null(criteria.DepartmentId);
		Assert.Null(criteria.Name);
		Assert.Null(criteria.CreatedTime);

		Assert.Null(criteria.Transform());

		criteria.CorporationId = 0;
		criteria.DepartmentId = null;
		Assert.NotNull(criteria.CorporationId);
		Assert.Null(criteria.DepartmentId);
		Assert.Equal(0, criteria.CorporationId);

		criteria.CreatedTime = new Range<DateTime>(new DateTime(2010, 1, 1), null);
		Assert.NotNull(criteria.CreatedTime);
		Assert.Equal(new DateTime(2010, 1, 1), criteria.CreatedTime.Value.Minimum);

		criteria.Staffs = Range.Create(50, 100);
		Assert.Equal(50, criteria.Staffs.Minimum);
		Assert.Equal(100, criteria.Staffs.Maximum);

		var conditions = (ConditionCollection)criteria.Transform();
		Assert.NotNull(conditions);
		Assert.NotEmpty(conditions);

		Assert.True(conditions.Match(nameof(DummyCriteria.CreatedTime), condition =>
		{
			Assert.Equal(ConditionOperator.GreaterThanEqual, condition.Operator);
			Assert.IsType<DateTime>(condition.Value);
			Assert.False(Range.IsRange(condition.Value));
		}));

		Assert.True(conditions.Match(nameof(DummyCriteria.Staffs), condition =>
		{
			Assert.Equal(ConditionOperator.Between, condition.Operator);
			Assert.IsType<Range<int>>(condition.Value);
			Assert.True(Range.IsRange(condition.Value));
			Assert.False(Range.IsEmpty(condition.Value));

			var range = (Range<int>)condition.Value;
			Assert.Equal(50, range.Minimum);
			Assert.Equal(100, range.Maximum);
		}));
	}

	[Theory]
	[InlineData("Calendar")]
	[InlineData("creator.unknown")]
	[InlineData("unknown.phone")]
	[InlineData("ignored")]
	[InlineData("name.Length")]
	[InlineData("GetType")]
	public void TestUndefinedCondition(string name)
	{
		var error = Assert.Throws<DataArgumentException>(() => Criteria.Transform<DummyCriteria>(name, true));
		Assert.Equal(name, error.Name);
		Assert.Null(error.InnerException);
		Assert.Null(Criteria.Transform<DummyCriteria>(name, false));
	}

	[Fact]
	public void TestNonStrictExpression()
	{
		var condition = Assert.IsType<Condition>(Criteria.Transform<DummyCriteria>("unknown:1+creator.phone:123+creator.unknown:2", false));
		Assert.Equal("Creator.Phone", condition.Name);
		Assert.Equal("123", condition.Value);
	}

	[Theory]
	[InlineData("creator.phone:123+Creator.Email:test")]
	[InlineData("creator.phone:123+Creator.Mail:test")]
	public void TestNestedConditions(string expression)
	{
		var conditions = Assert.IsType<ConditionCollection>(Criteria.Transform<DummyCriteria>(expression));
		Assert.Equal(2, conditions.Count);
		Assert.True(conditions.Match("Creator.Phone", condition => Assert.Equal("123", condition.Value)));
		Assert.True(conditions.Match("Creator.Email", condition => Assert.Equal("test", condition.Value)));
	}

	[Fact]
	public void TestConditionValues()
	{
		var conditions = Assert.IsType<ConditionCollection>(Criteria.Transform<DummyCriteria>("enabled+ids:[1,2]+codes:(a,b)"));
		Assert.Equal(3, conditions.Count);
		Assert.True(conditions.Match("Enabled", condition => Assert.Equal(true, condition.Value)));
		Assert.True(conditions.Match("Ids", condition => Assert.Equal(new[] { 1, 2 }, Assert.IsType<int[]>(condition.Value))));
		Assert.True(conditions.Match("Codes", condition => Assert.Equal(new[] { "a", "b" }, Assert.IsType<List<string>>(condition.Value))));
	}

	[Fact]
	public void TestExpression()
	{
		var text = @"name:popeye+createdTime:thisyear+creator.phone:13812345678";
		var criteria = Criteria.Transform(typeof(DummyCriteria), text) as ConditionCollection;

		Assert.NotNull(criteria);
		Assert.Equal(3, criteria.Count);

		var conditions = criteria[0] as ConditionCollection;
		Assert.NotNull(conditions);
		Assert.Equal(2, conditions.Count);
		Assert.IsType<Condition>(conditions[0]);
		Assert.IsType<Condition>(conditions[1]);
		Assert.Equal("Name", ((Condition)conditions[0]).Name);
		Assert.NotNull(((Condition)conditions[0]).Value);
		Assert.True(((Condition)conditions[0]).Value.ToString().Contains("popeye", StringComparison.OrdinalIgnoreCase));
		Assert.Equal("PinYin", ((Condition)conditions[1]).Name);
		Assert.NotNull(((Condition)conditions[1]).Value);
		Assert.True(((Condition)conditions[1]).Value.ToString().Contains("popeye", StringComparison.OrdinalIgnoreCase));

		var condition = criteria[1] as Condition;
		Assert.NotNull(condition);
		Assert.Equal("CreatedTime", condition.Name);
		Assert.IsType<Zongsoft.Data.Range<DateTime>>(condition.Value);
		var range = (Zongsoft.Data.Range<DateTime>)condition.Value;
		Assert.Equal(DateTime.Today.Year, range.Minimum.Value.Year);
		Assert.Equal(1, range.Minimum.Value.Month);
		Assert.Equal(1, range.Minimum.Value.Day);
		Assert.Equal(DateTime.Today.Year, range.Maximum.Value.Year);
		Assert.Equal(12, range.Maximum.Value.Month);
		Assert.Equal(31, range.Maximum.Value.Day);

		condition = criteria[2] as Condition;
		Assert.NotNull(condition);
		Assert.Equal($"{nameof(DummyCriteria.Creator)}.{nameof(UserCriteria.Phone)}", condition.Name);
		Assert.Equal("13812345678", condition.Value);
	}

	public abstract class DummyCriteria : CriteriaBase
	{
		public abstract bool? Enabled { get; set; }
		public abstract int[] Ids { get; set; }
		public abstract ICollection<string> Codes { get; set; }
		public abstract int? CorporationId { get; set; }
		public abstract short? DepartmentId { get; set; }
		[Condition(ConditionOperator.Like, "Name", "PinYin")]
		public abstract string Name { get; set; }
		public abstract Range<DateTime>? CreatedTime { get; set; }
		public abstract Range<int> Staffs { get; set; }
		public abstract UserCriteria Creator { get; set; }
		[Condition(true)]
		public abstract string Ignored { get; set; }
	}

	public abstract class UserCriteria : CriteriaBase
	{
		public abstract string Phone { get; set; }
		[Components.Alias("Mail")]
		public abstract string Email { get; set; }
		public abstract Range<DateTime> Birthdate { get; set; }
	}
}
