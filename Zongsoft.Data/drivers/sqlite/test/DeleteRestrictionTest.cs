using System;
using System.IO;
using System.Threading.Tasks;

using Zongsoft.Data.Features;
using Zongsoft.Data.Metadata;
using Zongsoft.Data.Metadata.Profiles;

namespace Zongsoft.Data.SQLite.Tests;

[Collection("Database")]
public class DeleteRestrictionTest(DatabaseFixture database) : IAsyncLifetime
{
	private const string COMMAND = "DeleteRestrictionSetup";
	private MetadataFile _mapping;

	public async ValueTask InitializeAsync()
	{
		Assert.SkipUnless(Global.IsTestingEnabled, "Database tests require ZONGSOFT_DATA_TESTS=1.");
		using var reader = new StringReader(MAPPING);
		_mapping = MetadataFile.Load(reader);

		foreach(var entity in _mapping.Entities)
			Mapping.Entities.Add(entity);

		Mapping.Commands.Add(COMMAND).Script(SQLiteDriver.NAME, "");
		await this.ExecuteAsync("""
			CREATE TABLE IF NOT EXISTS DeleteRestriction_Root(Tenant INTEGER, "Key" INTEGER, Kind INTEGER, PRIMARY KEY(Tenant, "Key"));
			CREATE TABLE IF NOT EXISTS DeleteRestriction_Child(Tenant INTEGER, ChildKey INTEGER, ParentKey INTEGER, Kind INTEGER, PRIMARY KEY(Tenant, ChildKey));
			CREATE TABLE IF NOT EXISTS DeleteRestriction_Grandchild(Tenant INTEGER, GrandKey INTEGER, ChildKey INTEGER, PRIMARY KEY(Tenant, GrandKey));
			CREATE TABLE IF NOT EXISTS DeleteRestriction_Reference(Tenant INTEGER, ReferenceKey INTEGER, ParentKey INTEGER, ChildKey INTEGER, Kind INTEGER, PRIMARY KEY(Tenant, ReferenceKey));
			DELETE FROM DeleteRestriction_Reference;
			DELETE FROM DeleteRestriction_Grandchild;
			DELETE FROM DeleteRestriction_Child;
			DELETE FROM DeleteRestriction_Root;
			INSERT INTO DeleteRestriction_Root VALUES(1,1,1),(1,2,1),(2,1,2);
			INSERT INTO DeleteRestriction_Child VALUES(1,10,1,1),(1,11,1,2),(1,20,2,1),(2,10,1,1);
			INSERT INTO DeleteRestriction_Grandchild VALUES(1,100,10),(1,110,11),(1,200,20),(2,100,10);
			""");
	}

	public async ValueTask DisposeAsync()
	{
		if(_mapping == null)
			return;

		try
		{
			await this.ExecuteAsync("DROP TABLE DeleteRestriction_Reference; DROP TABLE DeleteRestriction_Grandchild; DROP TABLE DeleteRestriction_Child; DROP TABLE DeleteRestriction_Root;");
		}
		finally
		{
			foreach(var entity in _mapping.Entities)
				Mapping.Entities.Remove(entity.QualifiedName);
			Mapping.Commands.Remove(COMMAND);
		}
	}

	[Theory]
	[InlineData(null, false)]
	[InlineData(null, true)]
	[InlineData("References,Children{Grandchildren}", false)]
	[InlineData("References,Children{Grandchildren}", true)]
	public async Task ReferenceRejectsEntireBatchEvenWithExplicitSchema(string schema, bool suppressValidator)
	{
		await this.ExecuteAsync("INSERT INTO DeleteRestriction_Reference VALUES(1,50,1,NULL,1);");
		var exception = await Assert.ThrowsAsync<DataConstraintException>(async () =>
			await database.Accessor.DeleteAsync("Restriction.Root", Condition.Equal("TenantId", 1), schema, suppressValidator ? DataDeleteOptions.SuppressValidator().Build() : null));
		Assert.Equal(DataConstraintKind.ForeignKey, exception.Kind);
		Assert.Equal("Restriction.Reference.Root", exception.Name);
		Assert.Equal("DeleteRestriction_Root", exception.Principal.Name);
		Assert.Equal(new[] { "Tenant", "Key" }, exception.Principal.Fields);
		Assert.Equal("DeleteRestriction_Reference", exception.Foreigner.Name);
		Assert.Equal(new[] { "Tenant", "ParentKey" }, exception.Foreigner.Fields);
		Assert.True(await this.ExistsAsync("Root", 1));
		Assert.True(await this.ExistsAsync("Root", 2));
		Assert.True(await this.ExistsAsync("Child", 10));
		Assert.True(await this.ExistsAsync("Reference", 50));
	}

	[Fact]
	public async Task DirectDeleteDoesNotCascadeAndReferencingRowsCanBeDeleted()
	{
		await this.ExecuteAsync("INSERT INTO DeleteRestriction_Reference VALUES(1,50,1,NULL,1);");
		Assert.Equal(1, await database.Accessor.DeleteAsync("Restriction.Reference", Key(50)));
		Assert.Equal(1, await database.Accessor.DeleteAsync("Restriction.Root", Key(1)));
		Assert.True(await this.ExistsAsync("Child", 10));
		Assert.True(await this.ExistsAsync("Root", 2));
	}

	[Fact]
	public async Task DeepCascadeChecksAllTargetsBeforeDeletingAndDeletesAllMatchingChildren()
	{
		await this.ExecuteAsync("INSERT INTO DeleteRestriction_Reference VALUES(1,50,NULL,10,1);");
		var exception = await Assert.ThrowsAsync<DataConstraintException>(async () =>
			await database.Accessor.DeleteAsync("Restriction.Root", Key(1), "Children{Grandchildren}"));
		Assert.Equal("Restriction.Reference.Child", exception.Name);
		Assert.True(await this.ExistsAsync("Grandchild", 100));
		Assert.True(await this.ExistsAsync("Grandchild", 110));

		Assert.Equal(1, await database.Accessor.DeleteAsync("Restriction.Reference", Key(50)));
		Assert.Equal(5, await database.Accessor.DeleteAsync("Restriction.Root", Key(1), "Children{Grandchildren}"));
		Assert.False(await this.ExistsAsync("Root", 1));
		Assert.False(await this.ExistsAsync("Child", 10));
		Assert.False(await this.ExistsAsync("Child", 11));
		Assert.False(await this.ExistsAsync("Grandchild", 100));
		Assert.False(await this.ExistsAsync("Grandchild", 110));
		Assert.True(await this.ExistsAsync("Child", 20));
		Assert.True(await database.Accessor.ExistsAsync("Restriction.Child", Key(10, 2)));
	}

	[Theory]
	[InlineData("(1,50,NULL,NULL,1)")]
	[InlineData("(1,50,1,NULL,2)")]
	[InlineData("(2,50,1,NULL,1)")]
	public async Task UnrelatedOrInactiveReferencesDoNotBlock(string row)
	{
		await this.ExecuteAsync($"INSERT INTO DeleteRestriction_Reference VALUES{row};");
		Assert.Equal(1, await database.Accessor.DeleteAsync("Restriction.Root", Key(1)));
	}

	[Fact]
	public async Task RestrictionResolvesMultipleNavigationAnchors()
	{
		var property = (DataEntityComplexProperty)_mapping.Entities["Restriction.Reference"].Properties["Root"];
		property.Links = [new(property, "TenantId", "Child.Root.TenantId"), new(property, "Id", "Child.Root.Id")];
		await this.ExecuteAsync("INSERT INTO DeleteRestriction_Reference VALUES(1,50,NULL,10,1);");
		var exception = await Assert.ThrowsAsync<DataConstraintException>(async () =>
			await database.Accessor.DeleteAsync("Restriction.Root", Key(1)));
		Assert.Equal("Restriction.Reference.Root", exception.Name);
		Assert.Equal(new[] { "Child.Root.TenantId", "Child.Root.Id" }, exception.Foreigner.Fields);
		Assert.True(await this.ExistsAsync("Root", 1));
		Assert.Equal(1, await database.Accessor.DeleteAsync("Restriction.Root", Key(2)));
	}

	[Fact]
	public async Task TargetConstraintAndUnmatchedDeleteDoNotBlock()
	{
		await this.ExecuteAsync("INSERT INTO DeleteRestriction_Reference VALUES(2,50,1,NULL,1);");
		Assert.Equal(0, await database.Accessor.DeleteAsync("Restriction.Root", Key(404)));
		Assert.Equal(1, await database.Accessor.DeleteAsync("Restriction.Root", Key(1, 2)));
	}

	[Fact]
	public async Task CascadeRespectsRelationshipConstraints()
	{
		Assert.Equal(3, await database.Accessor.DeleteAsync("Restriction.Root", Key(1), "FilteredChildren{Grandchildren}"));
		Assert.False(await this.ExistsAsync("Child", 10));
		Assert.False(await this.ExistsAsync("Grandchild", 100));
		Assert.True(await this.ExistsAsync("Child", 11));
		Assert.True(await this.ExistsAsync("Grandchild", 110));
	}

	[Fact]
	public async Task ImmutableNavigationIsRejectedBeforeAnyCascadeRuns()
	{
		await Assert.ThrowsAsync<DataException>(async () =>
			await database.Accessor.DeleteAsync("Restriction.Root", Key(1), "Children{Grandchildren},ImmutableChildren"));
		Assert.True(await this.ExistsAsync("Root", 1));
		Assert.True(await this.ExistsAsync("Child", 10));
		Assert.True(await this.ExistsAsync("Grandchild", 100));
	}

	[Fact]
	public async Task ImmutableEntityCannotBeDeletedThroughMutableNavigation()
	{
		_mapping.Entities["Restriction.Child"].Immutable = true;
		await Assert.ThrowsAsync<DataException>(async () =>
			await database.Accessor.DeleteAsync("Restriction.Root", Key(1), "Children"));
		Assert.True(await this.ExistsAsync("Root", 1));
		Assert.True(await this.ExistsAsync("Child", 10));
	}

	[Theory]
	[InlineData("References,Children{Grandchildren}", false)]
	[InlineData("Children,ImmutableChildren", true)]
	public async Task MultitablePreparationRejectsInvalidDeletionBeforeMutation(string schema, bool immutable)
	{
		await this.ExecuteAsync("INSERT INTO DeleteRestriction_Reference VALUES(1,50,1,NULL,1);");
		using var context = new DataDeleteContext(database.Accessor, "Restriction.Root", Key(1), SchemaParser.Instance.Parse("Restriction.Root", schema, null));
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
		await this.ExecuteAsync("CREATE TRIGGER DeleteRestriction_Abort BEFORE DELETE ON DeleteRestriction_Root BEGIN SELECT RAISE(ABORT, 'Delete rejected by database'); END;");
		await Assert.ThrowsAnyAsync<System.Data.Common.DbException>(async () =>
			await database.Accessor.DeleteAsync("Restriction.Root", Key(2), "Children{Grandchildren}"));
		Assert.True(await this.ExistsAsync("Root", 2));
		Assert.True(await this.ExistsAsync("Child", 20));
		Assert.True(await this.ExistsAsync("Grandchild", 200));
	}

	private static ICondition Key(int id, int tenant = 1) => Condition.Equal("TenantId", tenant) & Condition.Equal("Id", id);
	private ValueTask<bool> ExistsAsync(string entity, int id) => database.Accessor.ExistsAsync($"Restriction.{entity}", Key(id));
	private async ValueTask ExecuteAsync(string sql)
	{
		Mapping.Commands[COMMAND].Script(SQLiteDriver.NAME, sql);
		await database.Accessor.ExecuteAsync(COMMAND);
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
