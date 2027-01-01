using System.Linq;
using System.Data.Common;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Common;
using Zongsoft.Configuration;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Tests;

internal static class NavigationAggregateTest
{
	public static async Task VerifyAsync(IDataDriver driver, IConnectionSettings settings)
	{
		var cancellation = TestContext.Current.CancellationToken;
		await using var connection = driver.CreateConnection(settings.Value);
		await connection.OpenAsync(cancellation);
		await using var command = connection.CreateCommand();
		command.CommandText = """
			CREATE TABLE Sales(TenantId INTEGER, Id INTEGER, StoreNo INTEGER, Amount INTEGER, Enabled INTEGER);
			CREATE TABLE Stores(Id INTEGER, Code VARCHAR);
			CREATE TABLE Lines(Tenant INTEGER, OwnerId INTEGER, Kind INTEGER, Price INTEGER);
			""";
		await command.ExecuteNonQueryAsync(cancellation);

		DataEnvironment.Drivers.Add(driver);

		try
		{
			await VerifyAsync(settings, command, string.Empty);
		}
		finally
		{
			DataEnvironment.Drivers.Remove(driver);
		}
	}

	public static async Task VerifyAsync(IConnectionSettings settings, DbCommand command, string prefix)
	{
		var cancellation = TestContext.Current.CancellationToken;
		var mapping = new Mapping();
		var name = Model.Naming.Get<Sale>();
		var sale = new DataEntity(null, name) { Alias = prefix + "Sales" };
		sale.Property("TenantId", DataType.Int32).Property("Id", DataType.Int32)
			.Property("Amount", DataType.Int32).Property("Enabled", DataType.Int32);
		var storeId = sale.Properties.Simplex("StoreId", DataType.Int32, true);
		storeId.Alias = "StoreNo";
		storeId.Sortable = true;
		sale.SetKey("TenantId", "Id");
		mapping.Entities.Add(sale);

		var lines = new DataEntity(null, "Lines") { Alias = prefix + "Lines" };
		lines.Properties.Simplex("TenantId", DataType.Int32, false).Alias = "Tenant";
		lines.Properties.Simplex("SaleId", DataType.Int32, false).Alias = "OwnerId";
		lines.Property("Kind", DataType.Int32).Property("Price", DataType.Int32);
		mapping.Entities.Add(lines);

		var stores = new DataEntity(null, "Stores") { Alias = prefix + "Stores" };
		stores.Property("Id", DataType.Int32, false).Property("Code", DataType.String, false);
		mapping.Entities.Add(stores);
		var storeLink = sale.Properties.Complex("Store", "Stores");
		storeLink.Multiplicity = DataAssociationMultiplicity.ZeroOrOne;
		storeLink.Links = [new(storeLink, "Id", "StoreId")];

		AddNavigation("Details", 1);
		AddNavigation("Refunds", 2);

		var data = $"""
			INSERT INTO {prefix}Stores VALUES (10,'Alpha'),(20,'Beta'),(30,'Gamma');
			INSERT INTO {prefix}Sales VALUES (1,1,10,20,1),(1,2,10,30,1),(1,3,20,70,0),(1,4,30,80,1),(2,1,10,60,1);
			INSERT INTO {prefix}Lines VALUES (1,1,1,5),(1,1,1,NULL),(1,1,2,4),(1,1,2,3),(1,2,1,7),(1,3,1,9),(2,1,1,1);
			INSERT INTO {prefix}Sales VALUES (4,1,10,100,1),(4,2,10,200,1),(4,3,10,100,1),(4,4,NULL,50,1),(4,5,20,10,1),(4,6,30,20,1);
			INSERT INTO {prefix}Sales VALUES (5,1,88,10,1),(5,2,88,20,1),(5,3,99,10,1),(5,4,NULL,30,1),(5,5,NULL,30,1);
			INSERT INTO {prefix}Lines VALUES (4,1,1,10),(4,1,1,10),(4,1,1,10),(4,1,1,NULL),(4,2,1,10),(4,2,1,41),
				(4,1,2,5),(4,3,2,7),(4,4,1,23),(4,5,1,NULL);
			""";

		foreach(var insert in data.Split(';', System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries))
		{
			command.CommandText = insert;
			await command.ExecuteNonQueryAsync(cancellation);
		}

		await using var accessor = new DataAccessorProvider().Create("Test", new DataAccessOptions([settings], mapping: mapping));
		var tenant = Condition.Equal("TenantId", 1);
		var empty = Condition.Equal("TenantId", 3);
		Assert.Equal(12, await accessor.CountAsync<Sale>("Details.*", (ICondition)null, cancellation));
		Assert.Equal(3, await accessor.CountAsync<Sale>("Details.*", tenant, cancellation));
		var none = Condition.Expression.Parse("#COUNT(Details.*) = 0").Bind();
		Assert.Equal(2, await accessor.CountAsync<Sale>("*", ConditionCollection.And(tenant, none), cancellation));
		var cast = Condition.Expression.Parse("CAST(#COUNT(Details.*) AS Int32) > 1").Bind();
		Assert.Equal(1, await accessor.CountAsync<Sale>("*", ConditionCollection.And(tenant, cast), cancellation));
		Assert.Equal(0, await accessor.CountAsync<Sale>("Details.*", Condition.Equal("StoreId", 30), cancellation));
		Assert.Equal(0, await accessor.CountAsync<Sale>("Details.*", empty, cancellation));

		var grouping = Grouping.Group("StoreId").Count().Sum("Amount").Count("Details.*").Count("Refunds.*")
			.Count("Details.*", true, "Lines").Count("Refunds.*", "Returns");
		var totals = await accessor.SelectAsync<Total>(name, grouping, tenant, paging: null, [Sorting.Descending("StoreId")], cancellation).ToArrayAsync(cancellation);
		Assert.Equal([30, 20, 10], totals.Select(item => item.StoreId));
		var store = Assert.Single(totals, item => item.StoreId == 10);
		Assert.Equal(2, store.Count);
		Assert.Equal(50, store.AmountSum);
		Assert.Equal(3, store.DetailsCount);
		Assert.Equal(3, store.Lines);
		Assert.Equal(2, store.RefundsCount);
		Assert.Equal(2, store.Returns);
		Assert.All(totals.Where(item => item.StoreId != 10), item =>
		{
			Assert.Equal(0, item.DetailsCount);
			Assert.Equal(0, item.RefundsCount);
			Assert.Equal(0, item.Lines);
			Assert.Equal(0, item.Returns);
		});
		Assert.Empty(await accessor.SelectAsync<Total>(name, grouping, empty, cancellation).ToArrayAsync(cancellation));

		var summary = Grouping.Group(string.Empty).Count("Details.*");
		Assert.Equal(3, Assert.Single(await accessor.SelectAsync<Total>(name, summary, tenant, cancellation).ToArrayAsync(cancellation)).DetailsCount);
		Assert.Equal(0, Assert.Single(await accessor.SelectAsync<Total>(name, summary, empty, cancellation).ToArrayAsync(cancellation)).DetailsCount);

		grouping.Filter = Condition.Expression.Parse("#COUNT(*) > 1").Bind();
		var paging = Paging.Page(1, 1);
		var page = await accessor.SelectAsync<Total>(name, grouping, tenant, paging, cancellation).ToArrayAsync(cancellation);
		Assert.Equal(3, Assert.Single(page).DetailsCount);
		Assert.Equal(1, paging.Total);
		await VerifyFieldsAsync(accessor, name);
		await VerifyDistinctAsync(accessor, name);
		await VerifyPagesAsync(accessor, name, 1);
		await VerifyPagesAsync(accessor, name, 2);

		void AddNavigation(string member, int kind)
		{
			var navigation = sale.Properties.Complex(member, "Lines");
			navigation.Multiplicity = DataAssociationMultiplicity.Many;
			navigation.Links = [new(navigation, "TenantId"), new(navigation, "SaleId", "Id")];
			navigation.Constraints = [
				new("Enabled", DataAssociationConstraintActor.Principal, 1),
				new("Kind", DataAssociationConstraintActor.Foreign, kind),
			];
		}
	}

	private static async Task VerifyFieldsAsync(DataAccessor accessor, string name)
	{
		var cancellation = TestContext.Current.CancellationToken;
		var tenant = Condition.Equal("TenantId", 4);
		var store = ConditionCollection.And(tenant, Condition.Equal("StoreId", 10));
		Assert.Equal(6, await accessor.CountAsync<Sale>("Details.*", store, cancellation));
		Assert.Equal(5, await accessor.CountAsync<Sale>("Details.Price", store, cancellation));
		Assert.Equal(2, await accessor.AggregateAsync<Sale, int>(DataAggregate.Count("Details.Price", true), store, cancellation));
		Assert.Equal(81, await accessor.AggregateAsync<Sale, int>(DataAggregate.Sum("Details.Price"), store, cancellation));
		Assert.Equal(51L, await accessor.AggregateAsync<Sale, long>(DataAggregate.Sum("Details.Price", true), store, cancellation));
		Assert.Equal(16.2, await accessor.AggregateAsync<Sale, double>(DataAggregate.Average("Details.Price"), store, cancellation));
		Assert.Null(await accessor.AggregateAsync<Sale, long>(DataAggregate.Sum("Details.Price"), Condition.Equal("TenantId", 3), cancellation));

		var grouping = Grouping.Group("StoreId").Count("Details.*").Count().Sum("Amount").Count("Refunds.*")
			.Count("Details.Price").Count("Details.Price", true, "UniqueCount").Sum("Details.Price")
			.Sum("Details.Price", true, "UniqueSum").Average("Details.Price").Average("Details.Price", true, "UniqueAverage")
			.Minimum("Details.Price").Maximum("Details.Price").Sum("Refunds.Price");
		var groups = await accessor.SelectAsync<Total>(name, grouping, tenant, paging: null, [Sorting.Ascending("StoreId")], cancellation).ToArrayAsync(cancellation);
		Assert.Equal(4, groups.Length);
		Assert.Equal([10, 20, 30], groups.Where(item => item.StoreId != null).Select(item => item.StoreId));
		var result = Assert.Single(groups, item => item.StoreId == 10);
		Assert.Equal(3, result.Count);
		Assert.Equal(400L, result.AmountSum);
		Assert.Equal(6, result.DetailsCount);
		Assert.Equal(5, result.DetailsPriceCount);
		Assert.Equal(2, result.UniqueCount);
		Assert.Equal(81L, result.DetailsPriceSum);
		Assert.Equal(51L, result.UniqueSum);
		Assert.Equal(16.2, result.DetailsPriceAverage);
		Assert.Equal(25.5, result.UniqueAverage);
		Assert.Equal(10, result.DetailsPriceMinimum);
		Assert.Equal(41, result.DetailsPriceMaximum);
		Assert.Equal(2L, result.RefundsCount);
		Assert.Equal(12L, result.RefundsPriceSum);
		Assert.Equal(23L, Assert.Single(groups, item => item.StoreId == null).DetailsPriceSum);

		foreach(var item in groups.Where(item => item.StoreId is 20 or 30))
		{
			Assert.Equal(item.StoreId == 20 ? 1 : 0, item.DetailsCount);
			Assert.Equal(0, item.DetailsPriceCount);
			Assert.Null(item.DetailsPriceSum);
			Assert.Null(item.DetailsPriceAverage);
			Assert.Null(item.DetailsPriceMinimum);
			Assert.Null(item.DetailsPriceMaximum);
		}

		var summary = Grouping.Group(string.Empty).Sum("Details.Price").Count("Details.*").Count("Details.Price");
		var all = Assert.Single(await accessor.SelectAsync<Total>(name, summary, tenant, cancellation).ToArrayAsync(cancellation));
		Assert.Equal(104L, all.DetailsPriceSum);
		Assert.Equal(8, all.DetailsCount);
		var empty = Assert.Single(await accessor.SelectAsync<Total>(name, summary, Condition.Equal("TenantId", 3), cancellation).ToArrayAsync(cancellation));
		Assert.Null(empty.DetailsPriceSum);
		Assert.Equal(0, empty.DetailsPriceCount);
		Assert.Equal(0, empty.DetailsCount);

		foreach(var value in new[] { 4, 3 })
		{
			var limit = Paging.Page(1, 10);
			var rows = await accessor.SelectAsync<Total>(name, summary, Condition.Equal("TenantId", value), limit, cancellation).ToArrayAsync(cancellation);
			Assert.Single(rows);
			Assert.Equal(1, limit.Total);
		}

		var filter = Condition.Expression.Parse("TenantId = 4 AND Details EXISTS (Price = 41)").Bind();
		Assert.Equal(51L, Assert.Single(await accessor.SelectAsync<Total>(name, summary, filter, cancellation).ToArrayAsync(cancellation)).DetailsPriceSum);
		grouping.Filter = Condition.Expression.Parse("#COUNT(*) > 1").Bind();
		var paging = Paging.Page(1, 1);
		var page = await accessor.SelectAsync<Total>(name, grouping, tenant, paging, cancellation).ToArrayAsync(cancellation);
		Assert.Equal(81L, Assert.Single(page).DetailsPriceSum);
		Assert.Equal(1, paging.Total);
	}

	private static async Task VerifyDistinctAsync(DataAccessor accessor, string name)
	{
		var cancellation = TestContext.Current.CancellationToken;
		var options = new DataSelectOptions { IsDistinct = true };
		var tenant = Condition.Equal("TenantId", 5);
		var criteria = ConditionCollection.And(tenant, Condition.GreaterThan("StoreId", 0));
		var paging = Paging.Page(2, 1);
		var stores = await accessor.SelectAsync<Total>(name, criteria, "StoreId", paging, options, [Sorting.Ascending("StoreId")], cancellation).ToArrayAsync(cancellation);
		Assert.Equal(99, Assert.Single(stores).StoreId);
		Assert.Equal(2, paging.Total);

		paging = Paging.Page(1, 10);
		var pairs = await accessor.SelectAsync<Total>(name, tenant, "StoreId,Amount", paging, options, cancellation).ToArrayAsync(cancellation);
		Assert.Equal(4, pairs.Length);
		Assert.Equal(4, paging.Total);
		Assert.Equal(30, Assert.Single(pairs, item => item.StoreId == null).Amount);

		var grouping = Grouping.Group("StoreId").Count().Sum("Details.Price");
		grouping.Filter = Condition.Expression.Parse("#COUNT(*) > 1").Bind();
		paging = Paging.Page(1, 1);
		var groups = await accessor.SelectAsync<Total>(name, grouping, tenant, (string)null, paging, options, cancellation).ToArrayAsync(cancellation);
		Assert.Single(groups);
		Assert.Equal(2, paging.Total);

		var summary = Grouping.Group(string.Empty).Count().Sum("Details.Price");
		paging = Paging.Page(1, 1);
		var rows = await accessor.SelectAsync<Total>(name, summary, Condition.Equal("TenantId", 3), (string)null, paging, options, cancellation).ToArrayAsync(cancellation);
		Assert.Equal(0, Assert.Single(rows).Count);
		Assert.Equal(1, paging.Total);
	}

	private static async Task VerifyPagesAsync(DataAccessor accessor, string name, int index)
	{
		var cancellation = TestContext.Current.CancellationToken;
		var tenant = Condition.Equal("TenantId", 4);
		var grouping = Grouping.Group("Store.Code", "TenantId").Sum("Details.Price").Count("Details.*");
		var groups = await accessor.SelectAsync<Total>(name, grouping, tenant, cancellation).ToArrayAsync(cancellation);
		Assert.Equal(23L, Assert.Single(groups, item => item.Code == null).DetailsPriceSum);
		Assert.Equal(81L, Assert.Single(groups, item => item.Code == "Alpha").DetailsPriceSum);

		var byAlias = Grouping.Group("Store.Code:City").Count().Sum("Details.Price");
		byAlias.Filter = Condition.Equal("City", "Alpha");
		var limit = Paging.Page(index, 1);
		var cities = await accessor.SelectAsync<Total>(name, byAlias, tenant, limit, cancellation).ToArrayAsync(cancellation);
		Assert.Equal(1, limit.Total);

		if(index == 1)
			Assert.Equal(81L, Assert.Single(cities).DetailsPriceSum);
		else
			Assert.Empty(cities);

		//单结果集驱动只发出当前页的查询，总数由执行器单独取得。
		grouping.Filter = Condition.Expression.Parse("#COUNT(*) > 1").Bind();
		var paging = Paging.Page(index, 1);
		var validator = new Validator(tenant);
		using var context = new DataSelectContext(accessor, name, typeof(Total), grouping, null, null, paging, null) { Validator = validator };
		await using var session = context.Session;
		var statement = Assert.IsType<SelectStatement>(await new SelectStatementBuilder().BuildAsync(context, cancellation).SingleAsync(cancellation));
		Assert.Equal(1, validator.Calls);
		Assert.Single(statement.With);
		statement.Paging = paging.ToLimited();
		await new DataSelectExecutor().ExecuteAsync(context, statement, cancellation);
		var page = await Assert.IsAssignableFrom<IAsyncEnumerable<Total>>(context.Result).ToArrayAsync(cancellation);
		Assert.Equal(1, paging.Total);

		if(index == 1)
			Assert.Equal("Alpha", Assert.Single(page).Code);
		else
			Assert.Empty(page);
	}

	private sealed class Validator(ICondition filter) : IDataValidator
	{
		public int Calls { get; private set; }

		public ValueTask<ICondition> ValidateAsync(IDataAccessContextBase context, ICondition criteria, System.Threading.CancellationToken cancellation = default)
		{
			this.Calls++;
			return ValueTask.FromResult(filter);
		}

		public ValueTask<DataValidatorResult> OnImportAsync(DataImportContextBase context, IDataEntityProperty property, System.Threading.CancellationToken cancellation = default) => default;
		public ValueTask<DataValidatorResult> OnInsertAsync(IDataMutateContextBase context, IDataEntityProperty property, System.Threading.CancellationToken cancellation = default) => default;
		public ValueTask<DataValidatorResult> OnUpdateAsync(IDataMutateContextBase context, IDataEntityProperty property, System.Threading.CancellationToken cancellation = default) => default;
	}

	private sealed class Sale { }

	public sealed class Total
	{
		public string Code { get; set; }
		public string City { get; set; }
		public int? StoreId { get; set; }
		public int Count { get; set; }
		public int Amount { get; set; }
		public long AmountSum { get; set; }
		public int DetailsCount { get; set; }
		public long RefundsCount { get; set; }
		public int? Lines { get; set; }
		public long? Returns { get; set; }
		public int DetailsPriceCount { get; set; }
		public int UniqueCount { get; set; }
		public long? DetailsPriceSum { get; set; }
		public long? RefundsPriceSum { get; set; }
		public long? UniqueSum { get; set; }
		public double? DetailsPriceAverage { get; set; }
		public double? UniqueAverage { get; set; }
		public int? DetailsPriceMinimum { get; set; }
		public int? DetailsPriceMaximum { get; set; }
	}
}
