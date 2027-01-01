using System;
using System.IO;
using System.Threading.Tasks;
using System.Text.RegularExpressions;

using Zongsoft.Data.Features;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Metadata.Profiles;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Tests;

public abstract class DeleteRestrictionTestBase(DataAccessor accessor, bool enabled, string driver, IExpressionDialect dialect, Type databaseError) : IAsyncLifetime
{
	private readonly string _prefix = $"Restriction_{Guid.NewGuid():N}_";
	private readonly string _command = $"DeleteRestrictionSetup_{Guid.NewGuid():N}";
	private MetadataFile _mapping;

	public async ValueTask InitializeAsync()
	{
		Assert.SkipUnless(enabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		using var reader = new StringReader(MAPPING.Replace("DeleteRestriction_", _prefix));
		_mapping = MetadataFile.Load(reader);

		foreach(var entity in _mapping.Entities)
			accessor.Mapping.Entities.Add(entity);

		accessor.Mapping.Commands.Add(_command).Script(driver, "");
		await this.ExecuteAsync("""
			CREATE TABLE "DeleteRestriction_Root"("Tenant" INTEGER NOT NULL, "Key" INTEGER NOT NULL, "Kind" INTEGER, PRIMARY KEY("Tenant", "Key"));
			CREATE TABLE "DeleteRestriction_Child"("Tenant" INTEGER NOT NULL, "ChildKey" INTEGER NOT NULL, "ParentKey" INTEGER, "Kind" INTEGER, PRIMARY KEY("Tenant", "ChildKey"));
			CREATE TABLE "DeleteRestriction_Grandchild"("Tenant" INTEGER NOT NULL, "GrandKey" INTEGER NOT NULL, "ChildKey" INTEGER, PRIMARY KEY("Tenant", "GrandKey"));
			CREATE TABLE "DeleteRestriction_Reference"("Tenant" INTEGER NOT NULL, "ReferenceKey" INTEGER NOT NULL, "ParentKey" INTEGER, "ChildKey" INTEGER, "Kind" INTEGER, PRIMARY KEY("Tenant", "ReferenceKey"));
			INSERT INTO "DeleteRestriction_Root" VALUES(1,1,1),(1,2,1),(2,1,2);
			INSERT INTO "DeleteRestriction_Child" VALUES(1,10,1,1),(1,11,1,2),(1,20,2,1),(2,10,1,1);
			INSERT INTO "DeleteRestriction_Grandchild" VALUES(1,100,10),(1,110,11),(1,200,20),(2,100,10);
			""");
	}

	public async ValueTask DisposeAsync()
	{
		if(_mapping == null)
			return;

		try
		{
			await this.ExecuteAsync("DROP TABLE IF EXISTS \"DeleteRestriction_Blocker\"; DROP TABLE IF EXISTS \"DeleteRestriction_Reference\"; DROP TABLE IF EXISTS \"DeleteRestriction_Grandchild\"; DROP TABLE IF EXISTS \"DeleteRestriction_Child\"; DROP TABLE IF EXISTS \"DeleteRestriction_Root\";");
		}
		finally
		{
			foreach(var entity in _mapping.Entities)
				accessor.Mapping.Entities.Remove(entity.QualifiedName);
			accessor.Mapping.Commands.Remove(_command);
		}
	}

	[Theory]
	[InlineData(null, false)]
	[InlineData(null, true)]
	[InlineData("References,Children{Grandchildren}", false)]
	[InlineData("References,Children{Grandchildren}", true)]
	public async Task ReferenceRejectsEntireBatchEvenWithExplicitSchema(string schema, bool suppressValidator)
	{
		await this.ExecuteAsync("INSERT INTO \"DeleteRestriction_Reference\" VALUES(1,50,1,NULL,1);");
		var exception = await Assert.ThrowsAsync<DataConstraintException>(async () =>
			await accessor.DeleteAsync("Restriction.Root", Condition.Equal("TenantId", 1), schema, suppressValidator ? DataDeleteOptions.SuppressValidator().Build() : null));
		Assert.Equal(DataConstraintKind.ForeignKey, exception.Kind);
		Assert.Equal("Restriction.Reference.Root", exception.Name);
		Assert.Equal(_prefix + "Root", exception.Principal.Name);
		Assert.Equal(new[] { "Tenant", "Key" }, exception.Principal.Fields);
		Assert.Equal(_prefix + "Reference", exception.Foreigner.Name);
		Assert.Equal(new[] { "Tenant", "ParentKey" }, exception.Foreigner.Fields);
		Assert.True(await this.ExistsAsync("Root", 1));
		Assert.True(await this.ExistsAsync("Root", 2));
		Assert.True(await this.ExistsAsync("Child", 10));
		Assert.True(await this.ExistsAsync("Reference", 50));
	}

	[Fact]
	public async Task DirectDeleteDoesNotCascadeAndReferencingRowsCanBeDeleted()
	{
		await this.ExecuteAsync("INSERT INTO \"DeleteRestriction_Reference\" VALUES(1,50,1,NULL,1);");
		Assert.Equal(1, await accessor.DeleteAsync("Restriction.Reference", Key(50)));
		Assert.Equal(1, await accessor.DeleteAsync("Restriction.Root", Key(1)));
		Assert.True(await this.ExistsAsync("Child", 10));
		Assert.True(await this.ExistsAsync("Root", 2));
	}

	[Fact]
	public async Task DeepCascadeChecksAllTargetsBeforeDeletingAndDeletesAllMatchingChildren()
	{
		await this.ExecuteAsync("INSERT INTO \"DeleteRestriction_Reference\" VALUES(1,50,NULL,10,1);");
		var exception = await Assert.ThrowsAsync<DataConstraintException>(async () =>
			await accessor.DeleteAsync("Restriction.Root", Key(1), "Children{Grandchildren}"));
		Assert.Equal("Restriction.Reference.Child", exception.Name);
		Assert.True(await this.ExistsAsync("Grandchild", 100));
		Assert.True(await this.ExistsAsync("Grandchild", 110));

		Assert.Equal(1, await accessor.DeleteAsync("Restriction.Reference", Key(50)));
		Assert.Equal(5, await accessor.DeleteAsync("Restriction.Root", Key(1), "Children{Grandchildren}"));
		Assert.False(await this.ExistsAsync("Root", 1));
		Assert.False(await this.ExistsAsync("Child", 10));
		Assert.False(await this.ExistsAsync("Child", 11));
		Assert.False(await this.ExistsAsync("Grandchild", 100));
		Assert.False(await this.ExistsAsync("Grandchild", 110));
		Assert.True(await this.ExistsAsync("Child", 20));
		Assert.True(await accessor.ExistsAsync("Restriction.Child", Key(10, 2)));
	}

	[Theory]
	[InlineData("(1,50,NULL,NULL,1)")]
	[InlineData("(1,50,1,NULL,2)")]
	[InlineData("(2,50,1,NULL,1)")]
	public async Task UnrelatedOrInactiveReferencesDoNotBlock(string row)
	{
		await this.ExecuteAsync($"INSERT INTO \"DeleteRestriction_Reference\" VALUES{row};");
		Assert.Equal(1, await accessor.DeleteAsync("Restriction.Root", Key(1)));
	}

	[Theory]
	[InlineData("Child.Root")]
	[InlineData("ViaChild")]
	public async Task RestrictionResolvesMultipleNavigationAnchors(string path)
	{
		var entity = _mapping.Entities["Restriction.Reference"];
		var property = (DataEntityComplexProperty)entity.Properties["Root"];
		var navigation = entity.Properties.Complex("ViaChild", "Child:Root");
		navigation.Links = [new(navigation, "TenantId"), new(navigation, "Id", "ChildId")];
		property.Links = [new(property, "TenantId", $"{path}.TenantId"), new(property, "Id", $"{path}.Id")];
		await this.ExecuteAsync("INSERT INTO \"DeleteRestriction_Reference\" VALUES(1,50,NULL,10,1);");
		var exception = await Assert.ThrowsAsync<DataConstraintException>(async () =>
			await accessor.DeleteAsync("Restriction.Root", Key(1)));
		Assert.Equal("Restriction.Reference.Root", exception.Name);
		Assert.Equal(new[] { $"{path}.TenantId", $"{path}.Id" }, exception.Foreigner.Fields);
		Assert.True(await this.ExistsAsync("Root", 1));
		Assert.Equal(1, await accessor.DeleteAsync("Restriction.Root", Key(2)));
	}

	[Fact]
	public async Task TargetConstraintAndUnmatchedDeleteDoNotBlock()
	{
		await this.ExecuteAsync("INSERT INTO \"DeleteRestriction_Reference\" VALUES(2,50,1,NULL,1);");
		Assert.Equal(0, await accessor.DeleteAsync("Restriction.Root", Key(404)));
		Assert.Equal(1, await accessor.DeleteAsync("Restriction.Root", Key(1, 2)));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task CascadeRespectsRelationshipConstraints(bool self)
	{
		if(self)
		{
			var root = _mapping.Entities["Restriction.Root"];
			var navigation = root.Properties.Complex("Self", "Root");
			navigation.Links = [new(navigation, "TenantId"), new(navigation, "Id")];
			var children = (DataEntityComplexProperty)root.Properties["FilteredChildren"];
			children.Links = [new(children, "TenantId", "Self.TenantId"), new(children, "ParentId", "Self.Self.Id")];
		}

		Assert.Equal(3, await accessor.DeleteAsync("Restriction.Root", Key(1), "FilteredChildren{Grandchildren}"));
		Assert.False(await this.ExistsAsync("Child", 10));
		Assert.False(await this.ExistsAsync("Grandchild", 100));
		Assert.True(await this.ExistsAsync("Child", 11));
		Assert.True(await this.ExistsAsync("Grandchild", 110));
	}

	[Fact]
	public async Task ImmutableNavigationIsRejectedBeforeAnyCascadeRuns()
	{
		await Assert.ThrowsAsync<DataException>(async () =>
			await accessor.DeleteAsync("Restriction.Root", Key(1), "Children{Grandchildren},ImmutableChildren"));
		Assert.True(await this.ExistsAsync("Root", 1));
		Assert.True(await this.ExistsAsync("Child", 10));
		Assert.True(await this.ExistsAsync("Grandchild", 100));
	}

	[Fact]
	public async Task ImmutableEntityCannotBeDeletedThroughMutableNavigation()
	{
		_mapping.Entities["Restriction.Child"].Immutable = true;
		await Assert.ThrowsAsync<DataException>(async () =>
			await accessor.DeleteAsync("Restriction.Root", Key(1), "Children"));
		Assert.True(await this.ExistsAsync("Root", 1));
		Assert.True(await this.ExistsAsync("Child", 10));
	}

	[Theory]
	[InlineData("References,Children{Grandchildren}", false)]
	[InlineData("Children,ImmutableChildren", true)]
	public async Task MultitablePreparationRejectsInvalidDeletionBeforeMutation(string schema, bool immutable)
	{
		await this.ExecuteAsync("INSERT INTO \"DeleteRestriction_Reference\" VALUES(1,50,1,NULL,1);");
		using var context = new DataDeleteContext(accessor, "Restriction.Root", Key(1), new SchemaParser(accessor.Mapping).Parse("Restriction.Root", schema, null));
		await using var session = context.Session;
		var features = context.Source.Features;
		var original = features.Get<IMultitableFeature>();
		features.Set<IMultitableFeature>(new MultitableFeature(false, true));

		try
		{
			if(immutable)
				await Assert.ThrowsAsync<DataException>(async () => await context.Provider.ExecuteAsync(context));
			else
				await Assert.ThrowsAsync<DataConstraintException>(async () => await context.Provider.ExecuteAsync(context));
		}
		finally { features.Set(original); }

		Assert.True(await this.ExistsAsync("Root", 1));
		Assert.True(await this.ExistsAsync("Child", 10));
		Assert.True(await this.ExistsAsync("Reference", 50));
	}

	[Fact]
	public async Task DatabaseFailureRollsBackPreviouslyDeletedChildren()
	{
		await this.CreateDatabaseFailureAsync();
		await Assert.ThrowsAsync(databaseError, async () =>
			await accessor.DeleteAsync("Restriction.Root", Key(2), "Children{Grandchildren}"));
		Assert.True(await this.ExistsAsync("Root", 2));
		Assert.True(await this.ExistsAsync("Child", 20));
		Assert.True(await this.ExistsAsync("Grandchild", 200));
	}

	private static ICondition Key(int id, int tenant = 1) => Condition.Equal("TenantId", tenant) & Condition.Equal("Id", id);
	private ValueTask<bool> ExistsAsync(string entity, int id) => accessor.ExistsAsync($"Restriction.{entity}", Key(id));
	protected virtual ValueTask CreateDatabaseFailureAsync() => this.ExecuteAsync("""
		CREATE TABLE "DeleteRestriction_Blocker"("Tenant" INTEGER NOT NULL, "ParentKey" INTEGER NOT NULL,
			FOREIGN KEY("Tenant", "ParentKey") REFERENCES "DeleteRestriction_Root"("Tenant", "Key"));
		INSERT INTO "DeleteRestriction_Blocker" VALUES(1,2);
		""");

	protected async ValueTask ExecuteAsync(string sql)
	{
		sql = Regex.Replace(sql, "\"([^\"]+)\"", match => dialect.GetIdentifier(match.Groups[1].Value.Replace("DeleteRestriction_", _prefix)));
		accessor.Mapping.Commands[_command].Script(driver, sql);
		await accessor.ExecuteAsync(_command);
	}

	private const string MAPPING = """
		<schema xmlns="http://schemas.zongsoft.com/data">
			<container name="Restriction">
				<entity name="Root" table="DeleteRestriction_Root">
					<key><member name="TenantId" /><member name="Id" /></key>
					<property name="TenantId" field="Tenant" type="int" nullable="false" />
					<property name="Id" field="Key" type="int" />
					<property name="Kind" field="Kind" type="int" />
					<complexProperty name="Children" port="Child" multiplicity="*">
						<link port="TenantId" anchor="TenantId" />
						<link port="ParentId" anchor="Id" />
					</complexProperty>
					<complexProperty name="ImmutableChildren" port="Child" multiplicity="*" immutable="true">
						<link port="TenantId" anchor="TenantId" />
						<link port="ParentId" anchor="Id" />
					</complexProperty>
					<complexProperty name="FilteredChildren" port="Child" multiplicity="*">
						<link port="TenantId" anchor="TenantId" />
						<link port="ParentId" anchor="Id" />
						<constraints><constraint name="Kind" actor="Foreign" value="1" /></constraints>
					</complexProperty>
					<complexProperty name="References" port="Reference" multiplicity="*">
						<link port="TenantId" anchor="TenantId" />
						<link port="ParentId" anchor="Id" />
					</complexProperty>
				</entity>
				<entity name="Child" table="DeleteRestriction_Child">
					<key><member name="TenantId" /><member name="Id" /></key>
					<property name="TenantId" field="Tenant" type="int" nullable="false" />
					<property name="Id" field="ChildKey" type="int" />
					<property name="ParentId" field="ParentKey" type="int" />
					<property name="Kind" field="Kind" type="int" />
					<complexProperty name="Grandchildren" port="Grandchild" multiplicity="*">
						<link port="TenantId" anchor="TenantId" />
						<link port="ChildId" anchor="Id" />
					</complexProperty>
					<complexProperty name="Root" port="Root" immutable="true">
						<link port="TenantId" anchor="TenantId" />
						<link port="Id" anchor="ParentId" />
					</complexProperty>
				</entity>
				<entity name="Grandchild" table="DeleteRestriction_Grandchild">
					<key><member name="TenantId" /><member name="Id" /></key>
					<property name="TenantId" field="Tenant" type="int" nullable="false" />
					<property name="Id" field="GrandKey" type="int" />
					<property name="ChildId" field="ChildKey" type="int" />
				</entity>
				<entity name="Reference" table="DeleteRestriction_Reference">
					<key><member name="TenantId" /><member name="Id" /></key>
					<property name="TenantId" field="Tenant" type="int" nullable="false" />
					<property name="Id" field="ReferenceKey" type="int" />
					<property name="ParentId" field="ParentKey" type="int" />
					<property name="ChildId" field="ChildKey" type="int" />
					<property name="Kind" field="Kind" type="int" />
					<complexProperty name="Root" port="Root" behaviors="principal,restricts" immutable="true">
						<link port="TenantId" anchor="TenantId" />
						<link port="Id" anchor="ParentId" />
						<constraints><constraint name="Kind" actor="Principal" value="1" /><constraint name="Kind" actor="Foreign" value="1" /></constraints>
					</complexProperty>
					<complexProperty name="Child" port="Child" behaviors="restricts" immutable="true">
						<link port="TenantId" anchor="TenantId" />
						<link port="Id" anchor="ChildId" />
					</complexProperty>
				</entity>
			</container>
		</schema>
		""";
}
