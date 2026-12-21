using System;
using System.IO;
using System.Xml;

using Zongsoft.Data.Metadata;
using Zongsoft.Data.Metadata.Profiles;

namespace Zongsoft.Data.Tests;

public class MetadataBehaviorsTest
{
	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void LoadSimplexProperty(bool immutable, bool nullable)
	{
		using var reader = new StringReader($"""
			<schema xmlns="http://schemas.zongsoft.com/data">
				<container name="">
					<entity name="Sample">
						<property name="Value" type="int" immutable="{immutable.ToString().ToLowerInvariant()}" nullable="{nullable.ToString().ToLowerInvariant()}" />
						<property name="DefaultValue" type="int" />
					</entity>
				</container>
			</schema>
			""");
		var properties = MetadataFile.Load(reader).Entities["Sample"].Properties;
		var property = Assert.IsAssignableFrom<IDataEntitySimplexProperty>(properties["Value"]);
		Assert.Equal(immutable, property.Immutable);
		Assert.Equal(nullable, property.Nullable);

		var other = Assert.IsAssignableFrom<IDataEntitySimplexProperty>(properties["DefaultValue"]);
		Assert.False(other.Immutable);
		Assert.True(other.Nullable);
	}

	[Theory]
	[InlineData(null, DataCommandMutability.Delete | DataCommandMutability.Insert | DataCommandMutability.Update)]
	[InlineData("none", DataCommandMutability.None)]
	[InlineData("update", DataCommandMutability.Update)]
	public void CommandSchemaAndLoaderAgree(string mutability, DataCommandMutability expected)
	{
		var text = $$"""
			<schema xmlns="http://schemas.zongsoft.com/data">
				<container name="">
					<command name="Sample" {{(mutability == null ? "" : $"mutability=\"{mutability}\"")}}>
						<parameter name="stamp" type="datetimeoffset" />
						<script driver="sqlite">SELECT @stamp</script>
					</command>
				</container>
			</schema>
			""";
		var settings = new XmlReaderSettings { ValidationType = ValidationType.Schema };
		settings.Schemas.Add("http://schemas.zongsoft.com/data", Path.GetFullPath("../../../../Zongsoft.Data.xsd", AppContext.BaseDirectory));
		using var input = new StringReader(text);
		using var reader = XmlReader.Create(input, settings);

		while(reader.Read())
		{
			if(reader.NodeType == XmlNodeType.Element && reader.LocalName == "command")
				Assert.Equal(mutability, reader.GetAttribute("mutability"));
		}

		using var mapping = new StringReader(text);
		var command = MetadataFile.Load(mapping).Commands["Sample"];
		Assert.Equal(expected, command.Mutability);
		Assert.Equal(DataType.DateTimeOffset, command.Parameters["stamp"].Type);
	}

	[Theory]
	[InlineData(null, DataEntityComplexPropertyBehaviors.None)]
	[InlineData("none", DataEntityComplexPropertyBehaviors.None)]
	[InlineData("principal", DataEntityComplexPropertyBehaviors.Principal)]
	[InlineData("restricts", DataEntityComplexPropertyBehaviors.Restricts)]
	[InlineData("principal, restricts", DataEntityComplexPropertyBehaviors.Principal | DataEntityComplexPropertyBehaviors.Restricts)]
	[InlineData("RESTRICTS, Principal", DataEntityComplexPropertyBehaviors.Principal | DataEntityComplexPropertyBehaviors.Restricts)]
	public void LoadBehaviors(string value, DataEntityComplexPropertyBehaviors expected)
	{
		using var reader = new StringReader(GetMapping(value));
		var mapping = MetadataFile.Load(reader);
		var property = Assert.IsAssignableFrom<IDataEntityComplexProperty>(mapping.Entities["Child"].Properties["Parent"]);
		Assert.Equal(expected, property.Behaviors);
		Assert.False(property.Immutable);
	}

	[Theory]
	[InlineData("")]
	[InlineData("2")]
	[InlineData("unknown")]
	[InlineData("principal,")]
	[InlineData("principal|restricts")]
	public void RejectInvalidBehaviors(string value)
	{
		using var reader = new StringReader(GetMapping(value));
		Assert.Throws<MetadataFileException>(() => MetadataFile.Load(reader));
	}

	[Theory]
	[InlineData(null)]
	[InlineData("none")]
	[InlineData("principal")]
	[InlineData("restricts")]
	[InlineData("principal, restricts")]
	public void SchemaAcceptsBehaviorsAndUsesRuntimeImmutableDefault(string value)
	{
		var settings = new XmlReaderSettings { ValidationType = ValidationType.Schema };
		settings.Schemas.Add("http://schemas.zongsoft.com/data", Path.GetFullPath("../../../../Zongsoft.Data.xsd", AppContext.BaseDirectory));
		using var text = new StringReader(GetMapping(value));
		using var reader = XmlReader.Create(text, settings);
		var found = false;

		while(reader.Read())
		{
			if(reader.NodeType == XmlNodeType.Element && reader.LocalName == "complexProperty")
			{
				Assert.Equal("false", reader.GetAttribute("immutable"));
				found = true;
			}
		}

		Assert.True(found);
	}

	private static string GetMapping(string behaviors) => $$"""
		<schema xmlns="http://schemas.zongsoft.com/data">
			<container name="">
				<entity name="Child">
					<property name="ParentId" type="int" />
					<complexProperty name="Parent" port="Parent" {{(behaviors == null ? "" : $"behaviors=\"{behaviors}\"")}}>
						<link port="Id" anchor="ParentId" />
					</complexProperty>
				</entity>
			</container>
		</schema>
		""";
}
