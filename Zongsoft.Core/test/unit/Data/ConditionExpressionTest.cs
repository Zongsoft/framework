using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

using Zongsoft.Collections;
using Zongsoft.Serialization;

namespace Zongsoft.Data.Tests;

public class ConditionExpressionTest
{
	#region 解析
	[Fact]
	public void References()
	{
		const string TEXT = "  Details EXISTS (Product.Id IN [1, @A, @B] OR Amount - @Discount >= @Min) AND #SUM(Details.Price WHERE Canceled = @Flag) > 0M ";
		var calls = 0;
		var expression = Condition.Expression.Parse(TEXT, term =>
		{
			calls++;
			return term.Operator == ConditionOperator.In ? ConditionBehaviors.IgnoreNull : ConditionBehaviors.None;
		});

		var terms = expression.Terms;
		Assert.Equal(5, terms.Count);
		Assert.Equal(5, calls);
		Assert.Equal(2, terms[0].Offset);
		Assert.True(Assert.Single(terms[0].Fields).IsDirect);
		Assert.Empty(terms[0].Parameters);
		Assert.Equal("Details.Product.Id", Assert.Single(terms[1].Fields).GetFullName());
		Assert.Equal("Product.Id IN [1, @A, @B]", TEXT.Substring(terms[1].Offset, terms[1].Length));
		Assert.Equal(ConditionBehaviors.IgnoreNull, terms[1].Behaviors);
		Assert.Equal([1, 2], terms[1].Parameters.Select(p => p.Index));
		Assert.Equal("@B", TEXT.Substring(terms[1].Parameters[1].Offset, terms[1].Parameters[1].Length));
		Assert.False(terms[2].Fields[0].IsDirect);
		Assert.Equal([-1, 0], terms[2].Parameters.Select(p => p.Index));
		Assert.False(Assert.Single(terms[3].Fields).IsDirect);
		Assert.Empty(terms[3].Parameters);
		Assert.Equal("Details.Canceled", Assert.Single(terms[4].Fields).GetFullName());
		var parameters = new Parameters { ["A"] = null, ["B"] = 3, ["discount"] = null, ["Min"] = 5M, ["flag"] = false };
		Assert.NotSame(expression.Bind(parameters), expression.Bind(parameters));
		Assert.Equal(5, calls);
	}

	[Fact]
	public void ReferenceText()
	{
		const string TEXT = "Details EXISTS (Amount - @Discount >= @Min)";
		var expression = Condition.Expression.Parse(TEXT, ConditionBehaviors.IgnoreNull);
		var term = expression.Terms[1];

		Assert.Equal("Details.Amount", Assert.Single(term.Fields).ToString());
		Assert.Equal("@Discount (Scalar, Index=-1)", term.Parameters[0].ToString());
		Assert.Equal("@Min (Scalar, Index=0)", term.Parameters[1].ToString());
		Assert.Equal($"[16..{TEXT.Length - 1}) GreaterThanEqual (IgnoreNull) Fields=[Details.Amount] Parameters=[@Discount (Scalar, Index=-1), @Min (Scalar, Index=0)]", term.ToString());
		Assert.Contains("Parameters=[]", expression.Terms[0].ToString());
		Assert.NotEmpty(default(Condition.Expression.Term).ToString());
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("Id")]
	[InlineData("AND()")]
	[InlineData("OR()")]
	[InlineData("A = '\\u123X'")]
	[InlineData("A = @")]
	[InlineData("A IN []")]
	[InlineData("A IN [1, null]")]
	[InlineData("A BETWEEN (?~?)")]
	[InlineData("A BETWEEN (1U~2M)")]
	[InlineData("Id BETWEEN (1~'3')")]
	[InlineData("A > null")]
	[InlineData("null < A")]
	[InlineData("null >= A")]
	[InlineData("A = 1 AND")]
	[InlineData("A = 18446744073709551616UL")]
	[InlineData("A = 1.00000000000000000000000000001M")]
	[InlineData("A = 1e500D")]
	[InlineData("A = Unknown'1'")]
	[InlineData("A = 'foo")]
	[InlineData("A EXISTS ()")]
	[InlineData("A + B EXISTS")]
	[InlineData("A = CAST(B AS Invalid)")]
	[InlineData("A = CAST(B AS Decimal(2, 4))")]
	[InlineData("A = #COUNT()")]
	[InlineData("A = #SUM(DISTINCT *)")]
	[InlineData("A = #SUM(DISTINCT Details.*)")]
	[InlineData("A = #COUNT(*.Id)")]
	[InlineData("A = #COUNT(Details.*.Id)")]
	[InlineData("A = #COUNT(`*`)")]
	[InlineData("A = #COUNT(Details.`*`)")]
	[InlineData("A = #COUNT(`*`.Id)")]
	[InlineData("A = #SUM(Details.*)")]
	[InlineData("A = #COUNT(1)")]
	[InlineData("A = #SUM(*)")]
	[InlineData("A = #MAX(B + C)")]
	[InlineData("A = #Other(B)")]
	[InlineData("A = 1;DROP")]
	public void InvalidExpression(string text)
	{
		Assert.False(Condition.Expression.TryParse(text, out var result, out var error, _ => throw new InvalidOperationException()));
		Assert.Null(result);
		Assert.NotEmpty(error.Code);
		Assert.InRange(error.Offset, 0, text.Length);
		Assert.InRange(error.Length, 0, text.Length - error.Offset);
		Assert.Throws<Expressions.SyntaxException>(() => Condition.Expression.Parse(text));
	}

	[Fact]
	public void InvalidOperandTypes()
	{
		var field = Operand.Field("Amount");
		var unary = new Operand.UnaryOperand(OperandType.Subtract, field);
		var binary = new Operand.BinaryOperand(OperandType.Negate, field, Operand.Constant(1));

		Assert.Throws<NotSupportedException>(() => unary.ToString("X"));
		Assert.Throws<InvalidOperationException>(() => binary.ToString("X"));
	}

	[Fact]
	public void Errors()
	{
		Assert.False(Condition.Expression.TryParse("Id = 1 AND )", out _, out var error));
		Assert.Equal(11, error.Offset);
		Assert.Equal(1, error.Length);
		Assert.False(Condition.Expression.TryParse("A NOT LIKE 'a'", out _, out error));
		Assert.Equal(6, error.Offset);
		Assert.Equal(4, error.Length);
		Assert.Throws<InvalidOperationException>(() => Condition.Expression.TryParse("A=1", out _, out _, _ => throw new InvalidOperationException()));
		Assert.Throws<FormatException>(() => Condition.Equal("Id", 1).ToString("B"));
		Assert.Throws<NotSupportedException>(() => Operand.Cast("Id", DataType.String, "style").ToString("X"));
		Assert.Throws<NotSupportedException>(() => Condition.Equal("Id", new object()).ToString("X"));
		Assert.Throws<InvalidOperationException>(() => new Condition("Id", Array.Empty<int>(), ConditionOperator.In).ToString("X"));
	}
	#endregion

	#region 绑定
	[Fact]
	public void Bind()
	{
		var expression = Condition.Expression.Parse("StoreId IN @Stores AND TradeDate BETWEEN @Period AND Amount - COALESCE(@Refund,0M) >= @Min", ConditionBehaviors.IgnoreNullOrEmpty);
		Assert.Equal(Condition.Expression.ParameterKind.Collection, expression.Terms[0].Parameters[0].Kind);
		Assert.Equal(Condition.Expression.ParameterKind.Range, expression.Terms[1].Parameters[0].Kind);
		var parameters = new Parameters
		{
			["Stores"] = new object[] { null, 3, " ", 4, 3 },
			["Period"] = Range.Create(8, 4),
			["Refund"] = DBNull.Value,
			["Min"] = 0M,
		};

		var group = Assert.IsType<ConditionCollection>(expression.Bind(parameters));
		Assert.Equal([3, 4, 3], Assert.IsType<int[]>(group.Find("StoreId").Value));
		Assert.Equal("StoreId IN [3, 4, 3] AND TradeDate BETWEEN (4~8) AND Amount - COALESCE(null, 0M) >= 0M", group.ToString("X"));
		parameters["Stores"] = Array.Empty<uint>();
		parameters["Period"] = Range.Empty<int>();
		parameters["Min"] = null;
		Assert.Null(expression.Bind(parameters));
		Assert.Equal(3, group.Count);
		Assert.Throws<DataArgumentException>(() => expression.Bind());
	}

	[Fact]
	public void LeftParameter()
	{
		var expression = Condition.Expression.Parse("@Input = @Value", ConditionBehaviors.IgnoreNullOrEmpty);
		var parameters = new Parameters { ["Input"] = null };
		Assert.Equal("Value", Assert.Throws<DataArgumentException>(() => expression.Bind(parameters)).Name);
		parameters["Value"] = 2;
		Assert.Null(expression.Bind(parameters));
		parameters["Input"] = " ";
		Assert.Null(expression.Bind(parameters));
		parameters["Input"] = 1;
		Assert.Equal("1 = 2", expression.Bind(parameters).ToString("X"));

		var call = Condition.Expression.Parse("COALESCE(@Input, 0) = @Value", ConditionBehaviors.IgnoreNull);
		var first = call.Bind(parameters);
		parameters["Input"] = null;
		Assert.Equal("COALESCE(null, 0) = 2", call.Bind(parameters).ToString("X"));
		Assert.Equal("COALESCE(1, 0) = 2", first.ToString("X"));
	}

	[Theory]
	[InlineData("=", "Approved = null")]
	[InlineData("!=", "Approved != null")]
	public void NullOnTheLeft(string symbol, string expected)
	{
		var expression = Condition.Expression.Parse($"@Value {symbol} Approved");
		var parameters = new Parameters { ["Value"] = null };
		Assert.Equal(expected, expression.Bind(parameters).ToString("X"));
		parameters["Value"] = DBNull.Value;
		Assert.Equal(expected, expression.Bind(parameters).ToString("X"));
		Assert.Equal(expected, Condition.Expression.Parse($"null {symbol} Approved").Bind().ToString("X"));
		parameters["Value"] = true;
		Assert.Equal($"true {symbol} Approved", expression.Bind(parameters).ToString("X"));
	}

	[Fact]
	public void InvalidNullComparison()
	{
		var parameters = new Parameters { ["Value"] = null };
		foreach(var text in new[] { "@Value < Id", "Id > @Value", "@Value >= Id", "Id <= @Value" })
		{
			Assert.Equal("Value", Assert.Throws<DataArgumentException>(() => Condition.Expression.Parse(text).Bind(parameters)).Name);
			Assert.Null(Condition.Expression.Parse(text, ConditionBehaviors.IgnoreNull).Bind(parameters));
		}

		Assert.Equal("Right", Assert.Throws<DataArgumentException>(() =>
			Condition.Expression.Parse("@Value < @Right", ConditionBehaviors.IgnoreNull).Bind(parameters)).Name);
		Assert.Equal("COALESCE(null, 0) < Id", Condition.Expression.Parse("COALESCE(@Value, 0) < Id").Bind(parameters).ToString("X"));
	}

	[Fact]
	public void Ranges()
	{
		var expression = Condition.Expression.Parse("Amount BETWEEN (@A~@B)", ConditionBehaviors.IgnoreNull);
		Assert.Null(Bind(null, null));
		Assert.Equal("Amount >= 7M", Bind(7M, null));
		Assert.Equal("Amount <= 7M", Bind(null, 7M));
		Assert.Equal("Amount = 7M", Bind(7M, 7M));
		Assert.Equal("Amount BETWEEN (5M~7M)", Bind(7M, 5M));
		Assert.Throws<DataArgumentException>(() => Bind(7M, 8));
		Assert.Equal("A", Assert.Throws<DataArgumentException>(() => Bind("3", null)).Name);
		Assert.False(Condition.Expression.TryParse("Amount BETWEEN ('3'~?)", out _, out var error));
		Assert.Equal("InvalidRange", error.Code);
		Assert.Equal(15, error.Offset);
		Assert.Equal("Amount BETWEEN (0M~5M)", Parse("Amount BETWEEN (0~5M)").ToString("X"));
		Assert.IsType<Range<int>>(Assert.IsType<Condition>(Parse("A BETWEEN (?~20)")).Value);

		string Bind(object a, object b) => expression.Bind(new Parameters { ["A"] = a, ["B"] = b })?.ToString("X");
	}

	[Fact]
	public void Collections()
	{
		var expression = Condition.Expression.Parse("A IN @Ids OR B NOT IN @Ids", ConditionBehaviors.IgnoreNull);
		var count = 0;
		var parameters = new Parameters { ["Ids"] = GetValues() };
		Assert.Equal("A IN [3, 3] OR B NOT IN [3, 3]", expression.Bind(parameters).ToString("X"));
		Assert.Equal(1, count);
		parameters["Ids"] = new object[] { null, DBNull.Value };
		Assert.Null(expression.Bind(parameters));
		parameters["Ids"] = Array.Empty<int>();
		Assert.Throws<DataArgumentException>(() => expression.Bind(parameters));
		Assert.Null(Condition.Expression.Parse("Id IN [@A, @B]", ConditionBehaviors.IgnoreNull).Bind(new Parameters { ["A"] = null, ["B"] = null }));
		Assert.Equal("Id IN ['', 0]", Condition.Expression.Parse("Id IN ['', @X, 0]", ConditionBehaviors.IgnoreEmpty).Bind(new Parameters { ["X"] = " " }).ToString("X"));
		Assert.IsType<object[]>(Assert.IsType<Condition>(Parse("Id IN [1U, 2, 3L]")).Value);

		IEnumerable<int?> GetValues()
		{
			count++;
			yield return null;
			yield return 3;
			yield return 3;
		}
	}

	[Fact]
	public void InvalidParameter()
	{
		var expression = Condition.Expression.Parse("Id = @Id", ConditionBehaviors.IgnoreNull);
		Assert.Throws<DataArgumentException>(() => expression.Bind());
		Assert.Throws<DataArgumentException>(() => expression.Bind(new Parameters { ["Id"] = Operand.Field("Name") }));
		Assert.Throws<DataArgumentException>(() => expression.Bind(new Parameters { ["Id"] = new object() }));
		Assert.Throws<DataArgumentException>(() => expression.Bind(new Parameters { ["Id"] = new[] { 1 } }));
		Assert.Throws<DataArgumentException>(() => Condition.Expression.Parse("Id IN @Id").Bind(new Parameters { ["Id"] = "17" }));
		Assert.Throws<DataArgumentException>(() => Condition.Expression.Parse("Id IN @Id").Bind(new Parameters { ["Id"] = new object[] { 1, null } }));
		Assert.Throws<DataArgumentException>(() => Condition.Expression.Parse("Id BETWEEN @Id").Bind(new Parameters { ["Id"] = "1~2" }));
	}

	[Fact]
	public void Filters()
	{
		var expression = Condition.Expression.Parse("Details NOT EXISTS (Id = @Id) OR #SUM(Details.Amount WHERE Id = @Id) > 0M", ConditionBehaviors.IgnoreNull);
		Assert.Equal("#SUM(Details.Amount) > 0M", expression.Bind(new Parameters { ["Id"] = null }).ToString("X"));
		Assert.Equal("Details NOT EXISTS (Id = 3) OR #SUM(Details.Amount WHERE Id = 3) > 0M", expression.Bind(new Parameters { ["Id"] = 3 }).ToString("X"));
	}

	[Fact]
	public void ConcurrentBinding()
	{
		var expression = Condition.Expression.Parse("Id = @Id AND Hash = Binary'AQID'");
		Parallel.For(0, 100, i =>
		{
			var result = expression.Bind(new Parameters { ["id"] = i });
			Assert.True(result.TryGetValue("Id", out var value));
			Assert.Equal(i, value);
			var binary = Assert.IsType<byte[]>(result.Find("Hash").Value);
			Assert.Equal(1, binary[0]);
			binary[0] = 0;
		});
	}
	#endregion

	#region 模型转换
	[Fact]
	public void ModelValues()
	{
		var criteria = Model.Build<FilterCriteria>();
		criteria.Ids = [];
		criteria.Codes = [null, " ", ""];
		Assert.Null(Criteria.Transform(criteria));

		criteria.Codes = [null, "X", " ", "X"];
		var conditions = Assert.IsType<ConditionCollection>(Criteria.Transform(criteria));
		Assert.Single(conditions);
		Assert.Equal(["X", "X"], Assert.IsType<string[]>(conditions.Find("Codes").Value));
		Assert.Equal(4, criteria.Codes.Count);

		criteria.Ids = [1, 2];
		criteria.Codes = ["A", "B"];
		criteria.Search = "ab";
		var result = Criteria.Transform(criteria);
		Assert.Same(criteria.Ids, result.Find("Ids").Value);
		Assert.Same(criteria.Codes, result.Find("Codes").Value);
		Assert.Equal("ab%", result.Find("Title").Value);
		Assert.Equal("ab%", result.Find("Name").Value);
	}

	[Fact]
	public void NestedModel()
	{
		var criteria = Model.Build<FilterCriteria>();
		criteria.Items = Model.Build<FilterCriteria>();
		criteria.Items.Codes = [];
		Assert.Null(criteria.Transform());
		criteria.Items.Ids = [1];
		Assert.Equal("Items EXISTS (AND(Ids IN [1]))", criteria.Transform().ToString("X"));

		var single = Model.Build<FilterCriteria>();
		single.Split = " , foo ; bar,, ";
		Assert.Equal("Split IN ['foo', 'bar']", single.Transform().ToString("X"));
		single.Split = ",,";
		Assert.Null(single.Transform());
		single.Values = new Mixture<int>(Array.Empty<int>());
		Assert.Null(single.Transform());
		single.Values = new Mixture<int>([3, 5]);
		Assert.Equal("AND(Values IN [3, 5])", single.Transform().ToString("X"));
	}

	public abstract class FilterCriteria : CriteriaBase
	{
		public abstract int[] Ids { get; set; }
		public abstract List<string> Codes { get; set; }
		public abstract Mixture<int> Values { get; set; }

		[Condition(ConditionOperator.Like, "Title", "Name")]
		public abstract string Search { get; set; }

		[Condition(ConditionOperator.Exists)]
		public abstract FilterCriteria Items { get; set; }

		[Condition(typeof(ConditionConverter.StringSplitter))]
		public abstract string Split { get; set; }
	}
	#endregion

	#region 持久化
	[Fact]
	public void Keywords()
	{
		string[] names = ["AND", "or", "NOT", "LIKE", "in", "BETWEEN", "EXISTS", "as", "where", "DISTINCT", "cast", "null", "True", "false"];

		foreach(var name in names)
		{
			var text = Condition.Equal(name, 1).ToString("X");
			Assert.Equal($"`{name}` = 1", text);
			Assert.Equal(name, Assert.IsType<Condition>(Parse(text)).Name);
		}

		Assert.Null(Assert.IsType<Condition>(Parse("Value = NULL")).Value);
		Assert.True(Assert.IsType<bool>(Assert.IsType<Condition>(Parse("Value = TRUE")).Value));
		Assert.False(Assert.IsType<bool>(Assert.IsType<Condition>(Parse("Value = false")).Value));
		Assert.Equal("OrderId = 1", Parse("OrderId = 1").ToString("X"));
	}

	[Theory]
	[InlineData("#'COUNT'(*) > 0", 7)]
	[InlineData("#'SUM'(Amount) > 0", 5)]
	public void InvalidAggregateName(string text, int length)
	{
		Assert.False(Condition.Expression.TryParse(text, out _, out var error));
		Assert.Equal("InvalidAggregate", error.Code);
		Assert.Equal(1, error.Offset);
		Assert.Equal(length, error.Length);
	}

	[Fact]
	public void InvalidAggregate()
	{
		Assert.False(Condition.Expression.TryParse("#UNKNOWN(Amount) > 0", out _, out var error));
		Assert.Equal("InvalidAggregate", error.Code);
		Assert.Throws<NotSupportedException>(() => Operand.Aggregate((DataAggregateFunction)999, "Amount").ToString("X"));
	}

	[Fact]
	public void CountRows()
	{
		var count = Operand.Count();
		Assert.Equal(string.Empty, count.Member);
		Assert.Equal("#COUNT(*)", count.ToString("X"));
		Assert.Equal(string.Empty, Operand.Count("*").Member);
		Assert.Equal(count, Operand.Count("*"));
		Assert.Equal(count.GetHashCode(), Operand.Count("*").GetHashCode());
		var filter = Condition.Equal("Enabled", true);
		Assert.Equal(Operand.Count(filter), Operand.Count("*", filter));
		Assert.Equal("#COUNT(* WHERE Enabled = true)", Operand.Count("*", filter).ToString("X"));
		Assert.False(Operand.Count(distinct: true).Distinct);
		Assert.False(Operand.Count(string.Empty, distinct: true).Distinct);
		Assert.False(Operand.Count("*", distinct: true).Distinct);
		Assert.False(Operand.Count("Details.*", filter, distinct: true).Distinct);
		Assert.True(Operand.Count("Details.Id", distinct: true).Distinct);
		Assert.True(Operand.Sum("Details.Price", distinct: true).Distinct);
		Assert.Throws<ArgumentException>("member", () => Operand.Count("*.Id"));
		Assert.Throws<ArgumentException>("member", () => Operand.Count("Details.*.Id"));
		Assert.Throws<ArgumentException>("member", () => Operand.Count(".*"));
		Assert.Throws<ArgumentNullException>("member", () => Operand.Sum(string.Empty));
		Assert.Throws<ArgumentException>("member", () => Operand.Sum("*"));
		Assert.Throws<ArgumentException>("member", () => Operand.Sum("Details.*"));

		var condition = Assert.IsType<Condition>(Parse("#COUNT(*) > 0"));
		Assert.Equal(count, Assert.IsType<Operand.AggregateOperand>(condition.Field));
	}

	[Fact]
	public void CountRelatedRows()
	{
		const string TEXT = "#COUNT(`Details` . * WHERE Canceled = @Canceled) > @Min";
		var expression = Condition.Expression.Parse(TEXT, ConditionBehaviors.IgnoreNull);
		Assert.Equal(2, expression.Terms.Count);
		var navigation = Assert.Single(expression.Terms[0].Fields);
		Assert.Equal("Details", navigation.Name);
		Assert.False(navigation.IsDirect);
		Assert.Equal("`Details`", TEXT.Substring(navigation.Offset, navigation.Length));
		Assert.Equal("Min", Assert.Single(expression.Terms[0].Parameters).Name);
		Assert.Equal("Details.Canceled", Assert.Single(expression.Terms[1].Fields).GetFullName());
		Assert.Equal("Canceled", Assert.Single(expression.Terms[1].Parameters).Name);

		var parameters = new Parameters { ["Min"] = 1, ["Canceled"] = false };
		var condition = Assert.IsType<Condition>(expression.Bind(parameters));
		var count = Assert.IsType<Operand.AggregateOperand>(condition.Field);
		Assert.Equal("Details.*", count.Member);
		Assert.Equal(Operand.Count("Details.*", Condition.Equal("Canceled", false)), count);
		Assert.Equal("#COUNT(Details.* WHERE Canceled = false) > 1", condition.ToString("X"));
		parameters["Canceled"] = null;
		Assert.Equal("#COUNT(Details.*) > 1", expression.Bind(parameters).ToString("X"));

		var nested = Condition.Expression.Parse("Orders EXISTS (#COUNT(Details.* WHERE Canceled = false) > 0)");
		Assert.Equal("Orders.Details", Assert.Single(nested.Terms[1].Fields).GetFullName());
		Assert.Equal("Orders.Details.Canceled", Assert.Single(nested.Terms[2].Fields).GetFullName());
	}

	[Fact]
	public void CountFilter()
	{
		var expression = Condition.Expression.Parse("Details EXISTS (#COUNT(* WHERE Canceled = @Flag) > @Min)", ConditionBehaviors.IgnoreNull);
		Assert.Equal(3, expression.Terms.Count);
		Assert.Empty(expression.Terms[1].Fields);
		Assert.Equal("Min", Assert.Single(expression.Terms[1].Parameters).Name);
		Assert.Equal("Details.Canceled", Assert.Single(expression.Terms[2].Fields).GetFullName());
		Assert.Equal("Flag", Assert.Single(expression.Terms[2].Parameters).Name);

		var parameters = new Parameters { ["Min"] = 1, ["Flag"] = false };
		Assert.Equal("Details EXISTS (#COUNT(* WHERE Canceled = false) > 1)", expression.Bind(parameters).ToString("X"));
		parameters["Flag"] = null;
		Assert.Equal("Details EXISTS (#COUNT(*) > 1)", expression.Bind(parameters).ToString("X"));
	}

	[Theory]
	[InlineData("COUNT", DataAggregateFunction.Count)]
	[InlineData("SUM", DataAggregateFunction.Sum)]
	[InlineData("AVG", DataAggregateFunction.Average)]
	[InlineData("MEDIAN", DataAggregateFunction.Median)]
	[InlineData("MAX", DataAggregateFunction.Maximum)]
	[InlineData("MIN", DataAggregateFunction.Minimum)]
	[InlineData("STDEV", DataAggregateFunction.Deviation)]
	[InlineData("STDEV_POP", DataAggregateFunction.DeviationPopulation)]
	[InlineData("VAR", DataAggregateFunction.Variance)]
	[InlineData("VAR_POP", DataAggregateFunction.VariancePopulation)]
	public void AggregateNames(string name, DataAggregateFunction function)
	{
		var condition = Assert.IsType<Condition>(Parse($"#{name.ToLowerInvariant()}(Amount) > 0"));
		Assert.Equal(function, Assert.IsType<Operand.AggregateOperand>(condition.Field).Function);
		Assert.Equal($"#{name}(Amount) > 0", condition.ToString("X"));
		Assert.Equal($"#{name}(Amount)", Operand.Aggregate(function, "Amount").ToString("X"));
	}

	[Theory]
	[InlineData("A = 1", ConditionOperator.Equal, "A = 1")]
	[InlineData("A == 1", ConditionOperator.Equal, "A = 1")]
	[InlineData("A != 1", ConditionOperator.NotEqual, "A != 1")]
	[InlineData("A > 1", ConditionOperator.GreaterThan, "A > 1")]
	[InlineData("A >= 1", ConditionOperator.GreaterThanEqual, "A >= 1")]
	[InlineData("A < 1", ConditionOperator.LessThan, "A < 1")]
	[InlineData("A <= 1", ConditionOperator.LessThanEqual, "A <= 1")]
	[InlineData("A like 'B%'", ConditionOperator.Like, "A LIKE 'B%'")]
	[InlineData("A *= 'B%'", ConditionOperator.Like, "A LIKE 'B%'")]
	[InlineData("A between (100~500)", ConditionOperator.Between, "A BETWEEN (100~500)")]
	[InlineData("A in [1]", ConditionOperator.In, "A IN [1]")]
	[InlineData("A not  in [1]", ConditionOperator.NotIn, "A NOT IN [1]")]
	[InlineData("A exists", ConditionOperator.Exists, "A EXISTS")]
	[InlineData("A not exists", ConditionOperator.NotExists, "A NOT EXISTS")]
	public void ConditionSymbols(string text, ConditionOperator @operator, string expected)
	{
		var condition = Assert.IsType<Condition>(Parse(text));
		Assert.Equal(@operator, condition.Operator);
		Assert.Equal(expected, condition.ToString("X"));
		Assert.Equal(@operator, Assert.IsType<Condition>(Parse(expected)).Operator);
	}

	[Theory]
	[InlineData(OperandType.Negate, "-", "-A")]
	[InlineData(OperandType.Not, "!", "!A")]
	[InlineData(OperandType.BitwiseNot, "~", "~A")]
	[InlineData(OperandType.Add, "+", "A + B")]
	[InlineData(OperandType.Subtract, "-", "A - B")]
	[InlineData(OperandType.Multiply, "*", "A * B")]
	[InlineData(OperandType.Divide, "/", "A / B")]
	[InlineData(OperandType.Modulo, "%", "A % B")]
	[InlineData(OperandType.And, "&", "A & B")]
	[InlineData(OperandType.Or, "|", "A | B")]
	[InlineData(OperandType.Xor, "^", "A ^ B")]
	public void OperandSymbols(OperandType type, string symbol, string text)
	{
		Assert.Equal(symbol, Operand.GetSymbol(type));
		var condition = Assert.IsType<Condition>(Parse(text + " = 0"));
		Assert.Equal(type, condition.Field.Type);
		Assert.Equal(text, condition.Field.ToString("X"));
		Assert.Equal(text + " = 0", condition.ToString("X"));
	}

	[Fact]
	public void MinusSigns()
	{
		Assert.Empty(Operand.GetSymbol(OperandType.Field));
		Assert.Empty(Operand.GetSymbol(OperandType.Function));
		Assert.Empty(Operand.GetSymbol(OperandType.Constant));
		Assert.Empty(Operand.GetSymbol((OperandType)999));
		var condition = Assert.IsType<Condition>(Parse("-A--2M=-3M"));
		var difference = Assert.IsType<Operand.BinaryOperand>(condition.Field);
		Assert.Equal(OperandType.Subtract, difference.Type);
		Assert.Equal(OperandType.Negate, Assert.IsType<Operand.UnaryOperand>(difference.Left).Type);
		Assert.Equal(-2M, Assert.IsType<Operand.ConstantOperand<decimal>>(difference.Right).Value);
		Assert.Equal(-3M, Assert.IsType<decimal>(condition.Value));
		Assert.Equal("-A - -2M = -3M", condition.ToString("X"));
		Assert.Equal("A - -B = -2147483648", Parse("A--B=-2147483648").ToString("X"));
		Assert.Equal("A BETWEEN (-10~-2)", Parse("A BETWEEN (-10~-2)").ToString("X"));
		Assert.False(Condition.Expression.TryParse("A ~ B = 0", out _));
		Assert.False(Condition.Expression.TryParse("A ! B = 0", out _));
		Assert.False(Condition.Expression.TryParse("Amount = -1U", out _));
		Assert.False(Condition.Expression.TryParse("Amount = -1UL", out _));
	}

	[Fact]
	public void UnaryOperators()
	{
		var field = Operand.Field("Flags");
		Assert.Equal(OperandType.Not, (!field).Type);
		Assert.Equal(OperandType.BitwiseNot, (~field).Type);
		Assert.Equal("!Flags", (!field).ToString("X"));
		Assert.Equal("~Flags", (~field).ToString("X"));
		Assert.Equal("Amount BETWEEN (100~500)", Condition.Equal("Amount", Range.Create(100, 500)).ToString("X"));
	}

	[Fact]
	public void OperandPrecedence()
	{
		var condition = Assert.IsType<Condition>(Parse("-A * B + C = !X & (Y | Z)"));
		var sum = Assert.IsType<Operand.BinaryOperand>(condition.Field);
		Assert.Equal(OperandType.Add, sum.Type);
		var product = Assert.IsType<Operand.BinaryOperand>(sum.Left);
		Assert.Equal(OperandType.Multiply, product.Type);
		Assert.Equal(OperandType.Negate, Assert.IsType<Operand.UnaryOperand>(product.Left).Type);
		var and = Assert.IsType<Operand.BinaryOperand>(condition.Value);
		Assert.Equal(OperandType.And, and.Type);
		Assert.Equal(OperandType.Not, Assert.IsType<Operand.UnaryOperand>(and.Left).Type);
		Assert.Equal(OperandType.Or, Assert.IsType<Operand.BinaryOperand>(and.Right).Type);
		Assert.Equal("-A * B + C = !X & (Y | Z)", condition.ToString("X"));
		Assert.Equal("-(A * B) = !(X & Y)", Parse("-(A*B) = !(X&Y)").ToString("X"));
	}

	[Theory]
	[InlineData("Amount = -(1U)", "Amount = -(1U)")]
	[InlineData("Amount = -(1UL)", "Amount = -(1UL)")]
	[InlineData("A - -(1U) = -1", "A - -(1U) = -1")]
	[InlineData("(~Flags & 7) = 3", "~Flags & 7 = 3")]
	[InlineData("!Enabled = false AND ~(Flags & 7) = -4", "!Enabled = false AND ~(Flags & 7) = -4")]
	[InlineData("A = ~-B + ~C * 2", "A = ~-B + ~C * 2")]
	[InlineData("Name *= '张%'", "Name LIKE '张%'")]
	[InlineData("A==1 or B!=2 and C >= -3", "A = 1 OR B != 2 AND C >= -3")]
	[InlineData("A = (B + C) * D - (E - F)", "A = (B + C) * D - (E - F)")]
	[InlineData("-(A+1) > !Flags & 3 ^ (A | B)", "-(A + 1) > !Flags & 3 ^ (A | B)")]
	[InlineData("Details EXISTS", "Details EXISTS")]
	[InlineData("Details NOT EXISTS (Product.Id=1)", "Details NOT EXISTS (Product.Id = 1)")]
	[InlineData("CAST(A-B AS decimal(18,2))>=10m", "CAST(A - B AS Decimal(18, 2)) >= 10M")]
	[InlineData("CAST(Code AS String(32))='A'", "CAST(Code AS String(32)) = 'A'")]
	[InlineData("CAST(T AS DateTime2) = Created", "CAST(T AS DateTime2) = Created")]
	[InlineData("round(A,2)=#avg(distinct B where C=true)", "ROUND(A, 2) = #AVG(DISTINCT B WHERE C = true)")]
	[InlineData("A = #COUNT(*)", "A = #COUNT(*)")]
	[InlineData("#count(* where Enabled = true) >= 2", "#COUNT(* WHERE Enabled = true) >= 2")]
	[InlineData("#count(Details.*) = 1", "#COUNT(Details.*) = 1")]
	[InlineData("#count(Details.* where Canceled=false)>1", "#COUNT(Details.* WHERE Canceled = false) > 1")]
	[InlineData("#COUNT(`Order Lines`.*) > 0", "#COUNT(`Order Lines`.*) > 0")]
	[InlineData("`*` = 1", "`*` = 1")]
	[InlineData("#COUNT(DISTINCT *) > 0", "#COUNT(*) > 0")]
	[InlineData("#COUNT(DISTINCT Details.*) > 0", "#COUNT(Details.*) > 0")]
	[InlineData("#COUNT(DISTINCT Details.* WHERE Enabled = true) > 0", "#COUNT(Details.* WHERE Enabled = true) > 0")]
	[InlineData("#COUNT(DISTINCT Details.ProductId) > 0", "#COUNT(DISTINCT Details.ProductId) > 0")]
	[InlineData("#COUNT(DISTINCT Id) > 0", "#COUNT(DISTINCT Id) > 0")]
	[InlineData("A = #COUNT(Details.Id)", "A = #COUNT(Details.Id)")]
	[InlineData("A=`AND`.`a``b`", "A = `AND`.`a``b`")]
	[InlineData("Id IN [Byte'1',Byte'2']", "Id IN [Byte'1', Byte'2']")]
	public void Persistence(string input, string expected)
	{
		var condition = Parse(input);
		Assert.Equal(expected, condition.ToString("X"));
		Assert.Equal(expected, Parse(expected).ToString("X"));
		var json = Serializer.Json.Serialize(condition);
		Assert.Equal(expected, Serializer.Json.Deserialize<ICondition>(json).ToString("X"));
	}

	[Fact]
	public void Literals()
	{
		Common.TypeAlias.Aliases.Map("TestConditionStatus", typeof(Status));
		object[] values = [
			null, true, false, "a\t\r\n'\\\u0001😀", '张', sbyte.MinValue, byte.MaxValue, short.MinValue, ushort.MaxValue,
			int.MinValue, long.MinValue, long.MaxValue, uint.MaxValue, ulong.MaxValue, decimal.MaxValue, 1.009M,
			float.Epsilon, double.MaxValue, double.NaN, float.PositiveInfinity, double.NegativeInfinity, Guid.NewGuid(),
			new DateOnly(2026, 7, 1), TimeOnly.MinValue, TimeOnly.MaxValue, TimeSpan.FromDays(-1.5),
			DateTime.UtcNow, DateTime.Now, DateTime.MinValue, DateTimeOffset.Now, new byte[] { 1, 2, 3 }, Status.Active,
		];

		foreach(var value in values)
		{
			var text = new Condition("Item", value).ToString("X");
			var result = Assert.IsType<Condition>(Parse(text));
			Assert.Equal(value?.GetType(), result.Value?.GetType());
			Assert.Equal(value, result.Value);
			Assert.Equal(text, result.ToString("X"));
		}

		Assert.Equal("Amount = 100M", new Condition("Amount", Operand.Constant(100M)).ToString("X"));
		Assert.Equal("Item = null", new Condition("Item", DBNull.Value).ToString("X"));
	}

	[Theory]
	[InlineData(ConditionCombination.Or, "OR(Id = 17)", false)]
	[InlineData(ConditionCombination.And, "AND(Id = 17)", true)]
	public void SingleGroup(ConditionCombination combination, string text, bool resolved)
	{
		var input = new ConditionCollection(combination) { Condition.Equal("Id", 17) };
		Assert.Equal(text, input.ToString("X"));
		var result = Assert.IsType<ConditionCollection>(Parse(text));
		Assert.Equal(combination, result.Combination);
		Assert.Equal(resolved, result.TryGetValue("Id", out _));
		var json = Serializer.Json.Serialize(input);
		var restored = Serializer.Json.Deserialize<ConditionCollection>(json);
		Assert.Equal(combination, restored.Combination);
		Assert.Equal(resolved, restored.TryGetValue("Id", out _));
		Assert.False(Parse("Type = 1 AND OR(Id = 17)").TryGetValue("Id", out _));
	}

	[Fact]
	public void Json()
	{
		Assert.Null(Serializer.Json.Deserialize<ICondition>("null"));
		Assert.Equal("null", Serializer.Json.Serialize(ConditionCollection.Or()));
		Assert.Equal(ConditionCombination.And, Serializer.Json.Deserialize<ConditionCollection>("\"Id=3\"").Combination);
		Assert.Throws<JsonException>(() => Serializer.Json.Deserialize<Condition>("\"Id=3 OR Id=4\""));

		foreach(var text in new[] { "\"\"", "{}", "[]", "123", "\"Id = @Id\"", "\"Id=\"" })
			Assert.Throws<JsonException>(() => Serializer.Json.Deserialize<ICondition>(text));
	}

	private static ICondition Parse(string text) => Condition.Expression.Parse(text).Bind();

	private enum Status
	{
		Active = 1,
	}
	#endregion
}
