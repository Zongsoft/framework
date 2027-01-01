using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Exploring;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Metadata.Profiles;

namespace Zongsoft.Data.Tests;

public class DataExplorerTest
{
	[Fact]
	public async Task MappingIsIndependentOfSourcesAndObjectKindsAsync()
	{
		var cancellation = TestContext.Current.CancellationToken;
		var mapping = new Mapping("Retail");
		var entity = new DataEntity("Sales", "Posting");
		entity.Property("StoreId", DataType.Int32).SetKey("StoreId");
		mapping.Entities.Add(entity);
		mapping.Commands.Add("Sales.Posting", DataCommandMutability.Update).Parameter("Date", DataType.Date);
		var anonymous = mapping.Commands.Script("Sample", "SELECT 1");
		await using var access = new DataAccessor("Test", new DataAccessOptions(mapping: mapping));
		var explorer = access.Explorer;
		Assert.Empty(explorer.Probers);
		var table = await explorer.GetTablatureAsync("SALES.Posting", cancellation);
		Assert.Same(table.Fields["StoreId"], Assert.Single(table.Key));
		var operation = await explorer.GetProcedureAsync("Sales.Posting", cancellation);
		Assert.Equal("Date", Assert.Single(operation.Parameters).Name);
		Assert.Equal(DataCommandMutability.Update, operation.Mutability);
		Assert.Null(operation.Result);
		Assert.Null(await explorer.GetProcedureAsync(anonymous.QualifiedName, cancellation));
		Assert.Null(await explorer.GetProcedureAsync("Missing", cancellation));
		Assert.Null(await explorer.GetTablatureAsync("Missing", cancellation));

		var names = new List<string>();
		await foreach(var item in explorer.GetProceduresAsync(cancellation))
		{
			names.Add(item.QualifiedName);
			Assert.Equal(DataCommandMutability.Update, item.Mutability);
			Assert.Null(item.Result);
		}

		Assert.Equal("Sales.Posting", Assert.Single(names));
		names.Clear();

		await foreach(var item in explorer.GetTablaturesAsync(cancellation))
			names.Add(item.QualifiedName);

		Assert.Equal("Sales.Posting", Assert.Single(names));
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await explorer.GetProcedureAsync("Missing", new CancellationToken(true)));
	}

	[Fact]
	public void MappingPreservesOptionalFacets()
	{
		using var reader = new StringReader("""
			<schema xmlns="http://schemas.zongsoft.com/data">
				<container name="Sales">
					<command name="GetDailyNet" type="procedure" alias="get_net">
						<parameter name="Amount" type="decimal" precision="16" scale="0" nullable="false" value="0" />
						<parameter name="Store" type="int" />
					</command>
				</container>
			</schema>
			""");
		var mapping = MetadataFile.Load(reader);
		var parameters = mapping.Commands["Sales.GetDailyNet"].Parameters;
		Assert.Equal((byte)16, parameters[0].Precision);
		Assert.Equal((byte)0, parameters[0].Scale);
		Assert.False(parameters[0].Nullable);
		Assert.True(parameters[0].HasDefaultValue);
		Assert.Null(parameters[1].Precision);
		Assert.Null(parameters[1].Scale);
		Assert.Null(parameters[1].Nullable);
		Assert.False(parameters[1].HasDefaultValue);
	}

	[Theory]
	[InlineData("<member />")]
	[InlineData("<member name=' ' />")]
	[InlineData("<member name='Missing' />")]
	[InlineData("<member name='Store' />")]
	[InlineData("<member name='StoreId' />")]
	public void XmlKeysMustBeLocalScalarProperties(string member)
	{
		var loaders = new Mapping.LoaderCollection(new DailyLoader(member));

		var failure = Assert.Throws<DataException>(() => loaders.GetMapping("Reports"));

		Assert.IsType<MetadataFileException>(failure.InnerException);
	}

	[Fact]
	public void LocalKeysMergeInDefinitionOrder()
	{
		var loaders = new Mapping.LoaderCollection(new DailyLoader("<member name='DAY' />"));
		var entity = loaders.GetMapping("Reports").Entities["Sales.Daily"];

		Assert.Equal(2, entity.Key.Length);
		Assert.Same(entity.Properties["StoreId"], entity.Key[0]);
		Assert.Same(entity.Properties["Day"], entity.Key[1]);
	}

	[Fact]
	public async Task XmlCompositeKeyAndOverriddenMembersAsync()
	{
		using var reader = new StringReader("""
			<schema xmlns="http://schemas.zongsoft.com/data">
				<container name="Sales">
					<entity name="Document">
						<key>
							<member name="b" />
							<member name="a" />
						</key>
						<property name="A" type="int" />
						<property name="B" type="long" />
						<property name="Amount" type="int" />
					</entity>
				</container>
			</schema>
			""");
		var mapping = new Mapping();
		var entity = MetadataFile.Load(reader).Entities["Sales.Document"];
		var invoice = new DataEntity("Sales", "Invoice", "Document");
		invoice.Property("A", DataType.Int64).Property("amount", DataType.Decimal);
		mapping.Entities.Add(entity);
		mapping.Entities.Add(invoice);

		Assert.Same(entity.Properties["B"], entity.Key[0]);
		Assert.Same(entity.Properties["A"], entity.Key[1]);

		await using var access = new DataAccessor("Test", new DataAccessOptions(mapping: mapping));
		var cancellation = TestContext.Current.CancellationToken;
		var table = await access.Explorer.GetTablatureAsync("Sales.Invoice", cancellation);

		Assert.Equal(DataType.Int64, table.Fields["A"].Type);
		Assert.Equal(DataType.Decimal, table.Fields["Amount"].Type);
		Assert.Same(table.Fields["B"], table.Key[0]);
		Assert.Same(table.Fields["A"], table.Key[1]);

		var count = 0;
		await foreach(var item in access.Explorer.GetTablaturesAsync(cancellation))
		{
			Assert.Equal(3, item.Fields.Count);
			Assert.Same(item.Fields["B"], item.Key[0]);
			Assert.Same(item.Fields["A"], item.Key[1]);
			count++;
		}

		Assert.Equal(2, count);
	}

	private sealed class DailyLoader(string member) : Mapping.Loader
	{
		protected override IEnumerable<Result> OnLoad()
		{
			using var first = new StringReader("""
				<schema xmlns="http://schemas.zongsoft.com/data">
					<container name="Sales">
						<entity name="Daily">
							<key><member name="STOREID" /></key>
							<property name="StoreId" type="int" />
						</entity>
					</container>
				</schema>
				""");

			yield return new("Reports", "first.mapping", MetadataFile.Load(first).Entities);

			using var second = new StringReader($"""
				<schema xmlns="http://schemas.zongsoft.com/data">
					<container name="Sales">
						<entity name="Daily">
							<key><member name="day" />{member}</key>
							<property name="Day" type="date" />
							<complexProperty name="Store" port="Daily">
								<link port="StoreId" />
							</complexProperty>
						</entity>
					</container>
				</schema>
				""");

			using var reader = System.Xml.XmlReader.Create(second);
			var file = MetadataFileResolver.Default.Resolve(reader, "second.mapping", null);

			yield return new("Reports", file.FilePath, file.Entities);
		}
	}
}
