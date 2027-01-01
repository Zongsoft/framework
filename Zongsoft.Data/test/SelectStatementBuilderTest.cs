using System;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Common;
using Zongsoft.Data.Common.Expressions;
using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.Tests;

[Collection(nameof(DataConnectorCollection))]
public sealed class SelectStatementBuilderTest
{
	[Fact]
	public void DistinctLimit_CountsProjectedRows()
	{
		var source = new CommonTableExpression("Filtered", new SelectStatement(new DataEntity(null, "Sales"), "S"));
		var query = new SelectStatement(source) { With = new() { source }, Paging = Paging.Limit(5), OrderBy = new OrderByClause() };
		query.Select.IsDistinct = true;
		query.Select.Members.Add(source.CreateField("Store"));
		query.Select.Members.Add(source.CreateField("Amount"));
		query.OrderBy.Add(source.CreateField("Store"));
		var parameter = Expression.Parameter(42);
		query.Parameters.Add(parameter);
		query.Where = Expression.GreaterThan(source.CreateField("Amount"), parameter);

		var count = query.CreateCount();
		Assert.Same(query.With, count.With);
		Assert.Same(parameter, Assert.Single(count.Parameters));
		Assert.Equal(DataAggregateFunction.Count, Assert.IsType<AggregateExpression>(Assert.Single(count.Select.Members)).Function);
		var rows = Assert.IsType<SelectStatement>(Assert.Single(count.From));
		Assert.Same(source, Assert.Single(rows.From));
		Assert.Same(query.Where, rows.Where);
		Assert.True(rows.Select.IsDistinct);
		Assert.Equal(["Store", "Amount"], GetNames(rows));
		Assert.Null(rows.OrderBy);
		Assert.Null(rows.Paging);
		Assert.NotNull(query.OrderBy);
		Assert.True(query.Paging.IsLimited());
	}

	[Fact]
	public async Task StandaloneAggregate_PreservesArgumentsAndAliases()
	{
		await using var scope = new Scope();
		var count = await scope.BuildAggregateAsync(DataAggregate.Count(" * ", distinct: true));
		Assert.False(count.Distinct);
		Assert.Equal("Count", count.Alias);
		Assert.Equal("*", Assert.IsType<LiteralExpression>(Assert.Single(count.Arguments)).Text);

		var field = await scope.BuildAggregateAsync(DataAggregate.Count("PaymentId", distinct: true, alias: "PaymentsCount"));
		Assert.True(field.Distinct);
		Assert.Equal("PaymentsCount", field.Alias);
		Assert.Equal("PaymentId", Assert.IsType<FieldIdentifier>(Assert.Single(field.Arguments)).Name);
	}

	[Fact]
	public async Task GroupedAggregate_PreservesArgumentsAndAliases()
	{
		await using var scope = new Scope();
		var grouping = Grouping.Group("TenantId").Count(distinct: true, alias: "Rows").Sum("Amount", distinct: true);
		var statement = await scope.BuildAsync(scope.Parse("TenantId"), grouping);

		Assert.Collection(statement.Select.Members.OfType<AggregateExpression>(),
			count =>
			{
				Assert.False(count.Distinct);
				Assert.Equal("Rows", count.Alias);
				Assert.Equal(0, Assert.IsType<ConstantExpression>(Assert.Single(count.Arguments)).Value);
			},
			sum =>
			{
				Assert.True(sum.Distinct);
				Assert.Equal("AmountSum", sum.Alias);
				Assert.Equal("Amount", Assert.IsType<FieldIdentifier>(Assert.Single(sum.Arguments)).Name);
			});
	}

	[Fact]
	public async Task AggregateIntegerConversionChecksTheRequestedType()
	{
		await using var scope = new Scope();
		using var context = new DataAggregateContext(scope.Access, scope.Entity.QualifiedName, DataAggregate.Sum("Amount"), null);
		await using var session = context.Session;
		var value = (ulong)long.MaxValue + 1;

		foreach(var number in new object[] { new System.Numerics.BigInteger(value), (Int128)value, (UInt128)value })
		{
			context.Result = number;

			Assert.Equal(value, context.GetValue<ulong>());
			Assert.Equal((decimal)value, context.GetValue<decimal>());
			Assert.Throws<OverflowException>(() => context.GetValue<long>());
			Assert.Throws<OverflowException>(() => context.GetValue<int>());
		}

		context.Result = UInt128.MaxValue;

		Assert.Equal(UInt128.MaxValue, context.GetValue<UInt128>());
		Assert.Equal((System.Numerics.BigInteger)UInt128.MaxValue, context.GetValue<System.Numerics.BigInteger>());
		Assert.Throws<OverflowException>(() => context.GetValue<Int128>());

		context.Result = (Int128)(-1);

		Assert.Equal(-1, context.GetValue<int>());
		Assert.Throws<OverflowException>(() => context.GetValue<uint>());
	}

	[Fact]
	public async Task NavigationCount_UsesSeparateJoinsAndAliases()
	{
		await using var scope = new Scope();
		var aggregate = await scope.BuildAggregateStatementAsync(DataAggregate.Count("Payment.*", true));
		var inner = Assert.Single(aggregate.From.OfType<JoinClause>());
		Assert.Equal(JoinType.Inner, inner.Type);
		Assert.IsType<TableIdentifier>(inner.Target);
		var count = Assert.IsType<AggregateExpression>(Assert.Single(aggregate.Select.Members));
		Assert.Equal("PaymentCount", count.Alias);
		Assert.False(count.Distinct);
		Assert.Equal("*", Assert.IsType<LiteralExpression>(Assert.Single(count.Arguments)).Text);

		var grouping = Grouping.Group("Payment.TenantId").Count("Payment.*").Count("Payment.*", "Rows").Count("Payments.*");
		var statement = await scope.BuildAsync(null, grouping);
		Assert.Equal(3, statement.From.OfType<JoinClause>().Count());
		var join = Assert.IsType<JoinClause>(statement.From["Payment.*"]);
		Assert.Equal(JoinType.Left, join.Type);
		var summary = Assert.IsType<SelectStatement>(join.Target);
		Assert.Single(summary.GroupBy.Keys);
		var quantity = Assert.Single(summary.Select.Members.OfType<AggregateExpression>());
		Assert.Equal(DataAggregateFunction.Count, quantity.Function);
		Assert.Equal(nameof(DataAggregateFunction.Count), quantity.Alias);
		var totals = statement.Select.Members.OfType<MethodExpression>().ToArray();
		Assert.Equal(["PaymentCount", "Rows", "PaymentsCount"], totals.Select(item => item.Alias));

		foreach(var item in totals.Take(2))
		{
			Assert.Equal(Functions.Coalesce, item.Name);
			var sum = Assert.IsType<AggregateExpression>(item.Arguments[0]);
			Assert.Equal(DataAggregateFunction.Sum, sum.Function);
			var field = Assert.IsType<FieldIdentifier>(Assert.Single(sum.Arguments));
			Assert.Same(join, field.Table);
			Assert.Equal(quantity.Alias, field.Name);
		}
	}

	[Theory]
	[InlineData("Unknown.*")]
	[InlineData("Amount.*")]
	[InlineData("Unlinked.*")]
	[InlineData("InvalidKey.*")]
	[InlineData("Indirect.*")]
	[InlineData("ViaMany.*")]
	[InlineData("ViaMany.Status")]
	[InlineData("ViaIndirect.*")]
	[InlineData("Payments.Unknown")]
	[InlineData("Payments.Branch.BranchId")]
	[InlineData("Payments.Branch")]
	public async Task NavigationCount_InvalidMember(string member)
	{
		await using var scope = new Scope();
		scope.Entity.Properties.Complex("Unlinked", "Payment");
		var invalid = scope.Entity.Properties.Complex("InvalidKey", "Payment");
		invalid.Links = [new(invalid, "Unknown", "PaymentId")];
		var indirect = scope.Entity.Properties.Complex("Indirect", "Payment:Branch");
		indirect.Links = [new(indirect, "PaymentId")];
		var many = scope.Entity.Properties.Complex("ViaMany", "Payment", false, DataAssociationMultiplicity.Many);
		many.Links = [new(many, "PaymentId", "Payments.PaymentId")];
		var jump = scope.Entity.Properties.Complex("ViaIndirect", "Payment");
		jump.Links = [new(jump, "TenantId", "Indirect.TenantId")];
		await Assert.ThrowsAsync<Zongsoft.Data.DataException>(() => scope.BuildAggregateAsync(DataAggregate.Count(member)));
		await Assert.ThrowsAsync<Zongsoft.Data.DataException>(() => scope.BuildAsync(null, Grouping.Group("TenantId").Count(member)));
	}

	[Fact]
	public async Task GroupedNavigation_DoesNotAddEntityKeysOrChangeGrouping()
	{
		await using var scope = new Scope();
		var schema = scope.Parse("Payment{Branch{TenantId,BranchId,Name}}");
		var grouping = Grouping.Group("Payment.TenantId", "Payment.BranchId", "Payment.Status").Count().Sum("Amount");

		var statement = await scope.BuildAsync(schema, grouping);

		Assert.Equal(["TenantId", "BranchId", "Status"], statement.GroupBy.Keys.Select(field => field.Name));
		Assert.Equal(["TenantId", "BranchId", "Status", "Payment.Branch.TenantId", "Payment.Branch.BranchId", "Payment.Branch.Name"], GetNames(statement));
		Assert.Collection(statement.Select.Members.OfType<AggregateExpression>(),
			aggregate => Assert.Equal(DataAggregateFunction.Count, aggregate.Function),
			aggregate => Assert.Equal(DataAggregateFunction.Sum, aggregate.Function));
		Assert.Equal("Payment{Branch{TenantId,BranchId,Name}}", schema.ToString());
	}

	[Fact]
	public async Task OrdinaryThenGrouped_ReusesUnmodifiedSchema()
	{
		await using var scope = new Scope();
		var schema = scope.Parse("Payment{Branch{Name}}");
		var original = schema.ToString();

		var ordinary = await scope.BuildAsync(schema);
		Assert.Equal(["Payment.Branch.Name", "Payment.Branch.TenantId", "Payment.Branch.BranchId", "Payment.PaymentId"], GetNames(ordinary));
		Assert.Equal(original, schema.ToString());

		var grouped = await scope.BuildAsync(schema, Grouping.Group("Payment.BranchId").Count());
		Assert.Equal(["BranchId", "Payment.Branch.Name"], GetNames(grouped));
		Assert.Single(grouped.GroupBy.Keys);
		Assert.Equal(original, schema.ToString());

		var repeated = await scope.BuildAsync(schema);
		Assert.Equal(GetNames(ordinary), GetNames(repeated));
		Assert.Equal(original, schema.ToString());
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task OrdinaryNavigation_RetainsIdentityAndNullSemantics(bool present)
	{
		await using var scope = new Scope();
		var statement = await scope.BuildAsync(scope.Parse("RefundId,Payment{Note}"));
		Assert.Equal(["RefundId", "Payment.Note", "Payment.PaymentId"], GetNames(statement));
		using var table = new DataTable();

		foreach(var field in statement.Select.Members.Cast<FieldIdentifier>())
			table.Columns.Add(field.Alias ?? field.Name, field.Name == "Note" ? typeof(string) : typeof(int));

		table.Rows.Add(7, DBNull.Value, present ? 42 : DBNull.Value);
		using var reader = table.CreateDataReader();
		Assert.True(reader.Read());

		var populator = ModelPopulatorProvider.Instance.GetPopulator(scope.Driver, typeof(Refund), reader, scope.Entity);
		var result = populator.Populate<Refund>(reader);

		Assert.Equal(7, result.RefundId);
		if(present)
		{
			Assert.NotNull(result.Payment);
			Assert.Equal(42, result.Payment.PaymentId);
			Assert.Null(result.Payment.Note);
		}
		else
			Assert.Null(result.Payment);
	}

	[Fact]
	public async Task IndirectNavigation_UsesTargetKeysAndProperties()
	{
		await using var scope = new Scope();
		var current = scope.Entity.Properties.Complex(nameof(Refund.Current), "Payment:Branch");
		current.Links = [new(current, "PaymentId")];
		var schema = scope.Parse("Current{Name}");
		var ordinary = await scope.BuildAsync(schema);
		Assert.Equal(["Current.Name", "Current.TenantId", "Current.BranchId"], GetNames(ordinary));

		var grouped = await scope.BuildAsync(schema, Grouping.Group("TenantId").Count());
		Assert.Equal(["TenantId", "Current.Name"], GetNames(grouped));

		using var table = new DataTable();
		table.Columns.Add("Current.Name", typeof(string));
		table.Columns.Add("Current.TenantId", typeof(int));
		table.Columns.Add("Current.BranchId", typeof(int));
		table.Rows.Add("North", 3, 8);
		using var reader = table.CreateDataReader();
		Assert.True(reader.Read());

		var populator = DictionaryPopulatorProvider.Instance.GetPopulator(scope.Driver, typeof(Dictionary<string, object>), reader, scope.Entity);
		var dictionary = populator.Populate<Dictionary<string, object>>(reader);
		Assert.Equal("North", dictionary["Name"]);
		Assert.Equal(3, dictionary["TenantId"]);
		Assert.Equal(8, dictionary["BranchId"]);

		var model = ModelPopulatorProvider.Instance.GetPopulator(scope.Driver, typeof(Refund), reader, scope.Entity).Populate<Refund>(reader);
		Assert.Equal("North", model.Current.Name);
		Assert.Equal(3, model.Current.TenantId);
		Assert.Equal(8, model.Current.BranchId);
	}

	[Fact]
	public async Task IndirectNavigation_ReusesTargetForProjectionFilterAndSorting()
	{
		await using var scope = new Scope();
		var current = scope.Entity.Properties.Complex(nameof(Refund.Current), "Payment:Branch");
		current.Links = [new(current, "PaymentId")];
		Assert.IsType<DataEntitySimplexProperty>(scope.Entity.Find("Current.Name")).Sortable = true;
		using var context = new DataSelectContext(scope.Access, scope.Entity.QualifiedName, typeof(Refund), null,
			Condition.Equal("Current.Name", "North"), scope.Parse("Current{Name}"), null, [Sorting.Ascending("Current.Name")]);
		await using var session = context.Session;
		var statement = Assert.IsType<SelectStatement>(await new SelectStatementBuilder().BuildAsync(context, TestContext.Current.CancellationToken).SingleAsync(TestContext.Current.CancellationToken));
		var joins = statement.From.OfType<JoinClause>().ToArray();
		Assert.Equal(2, joins.Length);
		Assert.Equal("Payment", Assert.IsType<TableIdentifier>(joins[0].Target).Entity.Name);
		Assert.Equal("Branch", Assert.IsType<TableIdentifier>(joins[1].Target).Entity.Name);
		Assert.All(statement.Select.Members.Cast<FieldIdentifier>(), field => Assert.Same(joins[1], field.Table));
		Assert.Same(joins[1], Assert.IsType<FieldIdentifier>(Assert.IsType<BinaryExpression>(statement.Where).Left).Table);
		Assert.Same(joins[1], Assert.Single(statement.OrderBy.Members).Field.Table);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Collection_ResolvesEachAnchorFromParent(bool reverse)
	{
		await using var scope = new Scope();
		scope.Entity.Properties.Simplex("Id", DataType.Int32, false);
		var customer = scope.Entity.Properties.Complex("Customer", scope.Entity.Name);
		customer.Links = [new(customer, "RefundId", "PaymentId")];
		var payments = Assert.IsType<DataEntityComplexProperty>(scope.Entity.Properties[nameof(Refund.Payments)]);
		var nested = new DataAssociationLink(payments, "PaymentId", "Customer.Id");
		var direct = new DataAssociationLink(payments, "TenantId");
		payments.Links = reverse ? [direct, nested] : [nested, direct];

		var statement = await scope.BuildAsync(scope.Parse("Payments{Note}"));
		var fields = statement.Select.Members.OfType<FieldIdentifier>().ToArray();
		Assert.Same(statement.From["Customer"], Assert.Single(fields, field => field.Alias == "$Payments:Id").Table);
		Assert.Same(statement.Table, Assert.Single(fields, field => field.Alias == "$Payments:TenantId").Table);
		var slave = Assert.IsType<SelectStatement>(Assert.Single(statement.Slaves));
		Assert.True(slave.Parameters.Contains("Id"));
		Assert.True(slave.Parameters.Contains("TenantId"));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Collection_BindsSameNamedAnchorsBySource(bool reverse)
	{
		await using var scope = new Scope();
		scope.Entity.Properties.Simplex("Id", DataType.Int32, false);
		var owner = scope.Entity.Properties.Complex("Owner", scope.Entity.Name);
		owner.Links = [new(owner, "RefundId", "PaymentId")];
		var payments = Assert.IsType<DataEntityComplexProperty>(scope.Entity.Properties[nameof(Refund.Payments)]);
		var nested = new DataAssociationLink(payments, "PaymentId", "Owner.Id");
		var direct = new DataAssociationLink(payments, "TenantId", "Id");
		payments.Links = reverse ? [direct, nested] : [nested, direct];

		var statement = await scope.BuildAsync(scope.Parse("Payments{Note}"));
		var slave = Assert.IsType<SelectStatement>(Assert.Single(statement.Slaves));
		Assert.Equal(2, slave.Parameters.Count);
		Assert.True(slave.Parameters.Contains("Id"));

		var prefix = "$" + slave.Alias + ":";
		var values = statement.Select.Members.OfType<FieldIdentifier>().ToDictionary(
			field => field.Alias[prefix.Length..],
			field => field.Table == statement.Table ? 42 : 88);
		var condition = Assert.IsType<BinaryExpression>(slave.Where);

		foreach(var item in new[] { condition.Left, condition.Right })
		{
			var comparison = Assert.IsType<BinaryExpression>(item);
			var field = Assert.IsType<FieldIdentifier>(comparison.Left);
			var parameter = Assert.IsType<ParameterExpression>(comparison.Right);
			Assert.Same(slave.Parameters[parameter.Name], parameter);
			Assert.Equal(field.Name == "TenantId" ? 42 : 88, values[parameter.Name]);
		}
	}

	[Fact]
	public async Task AggregateWithoutKeys_DoesNotAddEntityKeys()
	{
		await using var scope = new Scope();
		var statement = await scope.BuildAsync(scope.Parse("Payment{Note}"), Grouping.Group(string.Empty).Count());

		Assert.Null(statement.GroupBy);
		Assert.Equal(["Payment.Note"], GetNames(statement));
		Assert.Equal(DataAggregateFunction.Count, Assert.Single(statement.Select.Members.OfType<AggregateExpression>()).Function);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task GroupedNavigation_PopulatesExplicitNestedKeysWithoutIdentity(bool present)
	{
		await using var scope = new Scope();
		var schema = scope.Parse("Payment{Branch{TenantId,BranchId,Name}}");
		var statement = await scope.BuildAsync(schema, Grouping.Group("Payment.TenantId", "Payment.BranchId").Count());
		using var table = new DataTable();

		foreach(var field in statement.Select.Members.OfType<FieldIdentifier>())
			table.Columns.Add(field.Alias ?? field.Name, field.Name == "Name" ? typeof(string) : typeof(int));

		table.Rows.Add(3, 8, present ? 3 : DBNull.Value, present ? 8 : DBNull.Value, DBNull.Value);
		using var reader = table.CreateDataReader();
		Assert.True(reader.Read());
		var result = ModelPopulatorProvider.Instance.GetPopulator(scope.Driver, typeof(Refund), reader, scope.Entity).Populate<Refund>(reader);

		Assert.Equal(3, result.TenantId);
		if(present)
		{
			Assert.NotNull(result.Payment);
			Assert.Equal(0, result.Payment.PaymentId);
			Assert.NotNull(result.Payment.Branch);
			Assert.Equal(3, result.Payment.Branch.TenantId);
			Assert.Equal(8, result.Payment.Branch.BranchId);
			Assert.Null(result.Payment.Branch.Name);
		}
		else
			Assert.Null(result.Payment);
	}

	[Fact]
	public async Task GroupedCollection_RetainsKeysInIndependentChildQuery()
	{
		await using var scope = new Scope();
		var schema = scope.Parse("Payments{Branch{Name}}");
		var original = schema.ToString();
		var statement = await scope.BuildAsync(schema, Grouping.Group("TenantId").Count());
		var child = Assert.IsType<SelectStatement>(Assert.Single(statement.Slaves));

		Assert.Single(statement.GroupBy.Keys);
		Assert.Null(child.GroupBy);
		Assert.Equal(["Branch.Name", "Branch.TenantId", "Branch.BranchId"], GetNames(child));
		Assert.Equal(original, schema.ToString());
	}

	[Fact]
	public async Task GroupedNavigation_PreservesExplicitKey()
	{
		await using var scope = new Scope();
		var statement = await scope.BuildAsync(scope.Parse("Payment{PaymentId}"), Grouping.Group("Payment.PaymentId").Count());

		Assert.Equal(["PaymentId", "Payment.PaymentId"], GetNames(statement));
		Assert.Equal("PaymentId", Assert.Single(statement.GroupBy.Keys).Name);
	}

	private static string[] GetNames(SelectStatement statement) => statement.Select.Members.OfType<FieldIdentifier>().Select(field => field.Alias ?? field.Name).ToArray();

	private sealed class Scope : IAsyncDisposable
	{
		private readonly DataAccessor _access;
		private readonly DataEntity[] _entities;
		public Scope()
		{
			var prefix = $"SelectTests{Guid.NewGuid():N}";
			var branch = new DataEntity(prefix, nameof(Branch));
			branch.Properties.Simplex(nameof(Branch.TenantId), DataType.Int32, false);
			branch.Properties.Simplex(nameof(Branch.BranchId), DataType.Int32, false);
			branch.Properties.Simplex(nameof(Branch.Name), DataType.String, 50, true);
			branch.SetKey(nameof(Branch.TenantId), nameof(Branch.BranchId));

			var payment = new DataEntity(prefix, nameof(Payment));
			payment.Properties.Simplex(nameof(Payment.PaymentId), DataType.Int32, false);
			payment.Properties.Simplex(nameof(Payment.TenantId), DataType.Int32, false);
			payment.Properties.Simplex(nameof(Payment.BranchId), DataType.Int32, false);
			payment.Properties.Simplex(nameof(Payment.Status), DataType.Int32, false);
			payment.Properties.Simplex(nameof(Payment.Note), DataType.String, 50, true);
			payment.SetKey(nameof(Payment.PaymentId));
			var navigation = payment.Properties.Complex(nameof(Payment.Branch), branch.Name);
			navigation.Links = [new(navigation, "TenantId"), new(navigation, "BranchId")];

			this.Entity = new DataEntity(prefix, nameof(Refund));
			this.Entity.Properties.Simplex(nameof(Refund.RefundId), DataType.Int32, false);
			this.Entity.Properties.Simplex(nameof(Refund.PaymentId), DataType.Int32, false);
			this.Entity.Properties.Simplex(nameof(Refund.TenantId), DataType.Int32, false);
			this.Entity.Properties.Simplex(nameof(Refund.Amount), DataType.Decimal, false);
			this.Entity.SetKey(nameof(Refund.RefundId));
			navigation = this.Entity.Properties.Complex(nameof(Refund.Payment), payment.Name);
			navigation.Links = [new(navigation, "PaymentId")];
			navigation = this.Entity.Properties.Complex(nameof(Refund.Payments), payment.Name, false, DataAssociationMultiplicity.Many);
			navigation.Links = [new(navigation, "TenantId")];
			_entities = [branch, payment, this.Entity];

			foreach(var entity in _entities)
				Mapping.Default.Entities.Add(entity);

			_access = new DataAccessor(prefix);
			((DataProvider)_access.Provider).Multiplexer = new Multiplexer(new DataConnectorTest.DataSourceMocker(this.Driver));
		}

		public DataAccessor Access => _access;
		public DataEntity Entity { get; }
		public DataConnectorTest.DataDriverMocker Driver { get; } = new();
		public Schema Parse(string text) => (Schema)new SchemaParser(Mapping.Default).Parse(this.Entity.QualifiedName, text, typeof(Refund));
		public async Task<AggregateExpression> BuildAggregateAsync(DataAggregate aggregate)
		{
			var result = await this.BuildAggregateStatementAsync(aggregate);
			return Assert.IsType<AggregateExpression>(Assert.Single(result.Select.Members));
		}

		public async Task<AggregateStatement> BuildAggregateStatementAsync(DataAggregate aggregate)
		{
			using var context = new DataAggregateContext(_access, this.Entity.QualifiedName, aggregate, null);
			await using var session = context.Session;
			var statements = new List<IStatementBase>();

			await foreach(var statement in new AggregateStatementBuilder().BuildAsync(context))
				statements.Add(statement);

			return Assert.IsType<AggregateStatement>(Assert.Single(statements));
		}

		public async Task<SelectStatement> BuildAsync(Schema schema, Grouping grouping = null)
		{
			using var context = new DataSelectContext(_access, this.Entity.QualifiedName, typeof(Refund), grouping, null, schema, null, null);
			await using var session = context.Session;
			var statements = new List<IStatementBase>();

			await foreach(var statement in new SelectStatementBuilder().BuildAsync(context))
				statements.Add(statement);

			return Assert.IsType<SelectStatement>(Assert.Single(statements));
		}

		public async ValueTask DisposeAsync()
		{
			try
			{
				await _access.DisposeAsync();
			}
			finally
			{
				foreach(var entity in _entities)
					Mapping.Default.Entities.Remove(entity.QualifiedName);
			}
		}
	}

	private sealed class Multiplexer(IDataSource source) : IDataMultiplexer
	{
		public IDataSourceProvider Provider => throw new NotSupportedException();
		public IDataSourceSelector Selector => throw new NotSupportedException();
		public IDataSource GetSource(IDataAccessContextBase context) => source;
	}

	private sealed class Refund
	{
		public int RefundId { get; set; }
		public int PaymentId { get; set; }
		public int TenantId { get; set; }
		public decimal Amount { get; set; }
		public Payment Payment { get; set; }
		public Branch Current { get; set; }
		public IList<Payment> Payments { get; set; }
	}

	private sealed class Payment
	{
		public int PaymentId { get; set; }
		public int TenantId { get; set; }
		public int BranchId { get; set; }
		public int Status { get; set; }
		public string Note { get; set; }
		public Branch Branch { get; set; }
	}

	private sealed class Branch
	{
		public int TenantId { get; set; }
		public int BranchId { get; set; }
		public string Name { get; set; }
	}
}
