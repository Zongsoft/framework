/*
 *   _____                                ______
 *  /_   /  ____  ____  ____  _________  / __/ /_
 *    / /  / __ \/ __ \/ __ \/ ___/ __ \/ /_/ __/
 *   / /__/ /_/ / / / / /_/ /\_ \/ /_/ / __/ /_
 *  /____/\____/_/ /_/\__  /____/\____/_/  \__/
 *                   /____/
 *
 * Authors:
 *   钟峰(Popeye Zhong) <zongsoft@qq.com>
 *
 * Copyright (c) Zongsoft Studio. All rights reserved.
 *
 * Licensed under the MIT License (see LICENSE).
 */

using System;
using System.IO;
using System.Xml;
using System.Collections.Generic;

namespace Zongsoft.Data.Metadata.Profiles;

public class MetadataFileResolver
{
	#region 单例字段
	public static readonly MetadataFileResolver Default = new();
	#endregion

	#region 常量定义
	public const string XML_NAMESPACE_URI = "http://schemas.zongsoft.com/data";

	private const string XML_SCHEMA_ELEMENT = "schema";
	private const string XML_MAPPING_ELEMENT = "mapping";
	private const string XML_CONTAINER_ELEMENT = "container";
	private const string XML_ENTITY_ELEMENT = "entity";
	private const string XML_KEY_ELEMENT = "key";
	private const string XML_MEMBER_ELEMENT = "member";
	private const string XML_PROPERTY_ELEMENT = "property";
	private const string XML_COMPLEXPROPERTY_ELEMENT = "complexProperty";
	private const string XML_COMMAND_ELEMENT = "command";
	private const string XML_SCRIPT_ELEMENT = "script";
	private const string XML_PARAMETER_ELEMENT = "parameter";
	private const string XML_LINK_ELEMENT = "link";
	private const string XML_CONSTRAINT_ELEMENT = "constraint";
	private const string XML_CONSTRAINTS_ELEMENT = "constraints";

	private const string XML_NAME_ATTRIBUTE = "name";
	private const string XML_TYPE_ATTRIBUTE = "type";
	private const string XML_HINT_ATTRIBUTE = "hint";
	private const string XML_ROLE_ATTRIBUTE = "role";
	private const string XML_ALIAS_ATTRIBUTE = "alias";
	private const string XML_FIELD_ATTRIBUTE = "field";
	private const string XML_TABLE_ATTRIBUTE = "table";
	private const string XML_INHERITS_ATTRIBUTE = "inherits";
	private const string XML_LENGTH_ATTRIBUTE = "length";
	private const string XML_DEFAULT_ATTRIBUTE = "default";
	private const string XML_NULLABLE_ATTRIBUTE = "nullable";
	private const string XML_SORTABLE_ATTRIBUTE = "sortable";
	private const string XML_SEQUENCE_ATTRIBUTE = "sequence";
	private const string XML_PRECISION_ATTRIBUTE = "precision";
	private const string XML_SCALE_ATTRIBUTE = "scale";
	private const string XML_DIRECTION_ATTRIBUTE = "direction";
	private const string XML_IMMUTABLE_ATTRIBUTE = "immutable";
	private const string XML_MULTIPLICITY_ATTRIBUTE = "multiplicity";
	private const string XML_PORT_ATTRIBUTE = "port";
	private const string XML_ANCHOR_ATTRIBUTE = "anchor";
	private const string XML_ACTOR_ATTRIBUTE = "actor";
	private const string XML_VALUE_ATTRIBUTE = "value";
	private const string XML_PATH_ATTRIBUTE = "path";
	private const string XML_DRIVER_ATTRIBUTE = "driver";
	private const string XML_BEHAVIORS_ATTRIBUTE = "behaviors";
	private const string XML_MUTABILITY_ATTRIBUTE = "mutability";
	#endregion

	#region 构造函数
	protected MetadataFileResolver() { }
	#endregion

	#region 公共方法
	public MetadataFile Resolve(string filePath, string name)
	{
		using(var reader = this.CreateReader((settings, context) => XmlReader.Create(filePath, settings, context)))
		{
			return this.Resolve(reader, filePath, name);
		}
	}

	public MetadataFile Resolve(Stream stream, string name)
	{
		using(var reader = this.CreateReader((settings, context) => XmlReader.Create(stream, settings, context)))
		{
			return this.Resolve(reader, (stream is FileStream fs ? fs.Name : null), name);
		}
	}

	public MetadataFile Resolve(TextReader reader, string name)
	{
		using(var xmlReader = this.CreateReader((settings, context) => XmlReader.Create(reader, settings, context)))
		{
			return this.Resolve(xmlReader, null, name);
		}
	}

	public MetadataFile Resolve(XmlReader reader, string name) => this.Resolve(reader, null, name);
	public MetadataFile Resolve(XmlReader reader, string filePath, string name)
	{
		if(reader == null)
			throw new ArgumentNullException(nameof(reader));

		if(string.IsNullOrWhiteSpace(filePath))
			filePath = reader.BaseURI;

		try
		{
			reader.MoveToContent();
		}
		catch(Exception ex)
		{
			if(ex is MetadataFileException)
				throw;

			throw new MetadataFileException(string.Format(Properties.Resources.MetadataFile_InvalidFile_Message, filePath), ex);
		}

		if(reader.LocalName != XML_SCHEMA_ELEMENT && reader.LocalName != XML_MAPPING_ELEMENT)
			throw new MetadataFileException(string.Format(Properties.Resources.MetadataFile_InvalidRootElement_Message, XML_SCHEMA_ELEMENT, filePath));

		var file = new MetadataFile(filePath, reader.GetAttribute(XML_NAME_ATTRIBUTE));
		if(name != null && !string.Equals(name.Trim(), file.Name, StringComparison.OrdinalIgnoreCase))
			return null;

		var root = reader.Depth;
		while(reader.Read() && reader.Depth > root)
		{
			if(reader.NodeType != XmlNodeType.Element)
				continue;

			if(!string.Equals(reader.LocalName, XML_CONTAINER_ELEMENT))
				throw new MetadataFileException();

			//如果是空元素则继续下一个
			if(reader.IsEmptyElement)
				continue;

			//获取当前容器的名称（即子元素的命名空间）
			var @namespace = reader.GetAttribute(XML_NAME_ATTRIBUTE);

			int depth = reader.Depth;

			while(reader.Read() && reader.Depth > depth)
			{
				if(reader.NodeType != XmlNodeType.Element)
					continue;

				switch(reader.LocalName)
				{
					case XML_ENTITY_ELEMENT:
						var entity = ResolveEntity(reader, file, @namespace, () => this.ProcessUnrecognizedElement(reader, file, @namespace));

						if(entity != null)
							file.Entities.Add(entity);

						break;
					case XML_COMMAND_ELEMENT:
						var command = ResolveCommand(reader, file, @namespace, () => this.ProcessUnrecognizedElement(reader, file, @namespace));

						if(command != null)
							file.Commands.Add(command);

						break;
					default:
						this.ProcessUnrecognizedElement(reader, file, @namespace);
						break;
				}
			}
		}

		return file;
	}
	#endregion

	#region 解析方法
	private static DataEntity ResolveEntity(XmlReader reader, MetadataFile provider, string @namespace, Action unrecognize)
	{
		//创建实体元素对象
		var entity = new DataEntity(@namespace,
			reader.GetAttribute(XML_NAME_ATTRIBUTE),
			reader.GetAttribute(XML_INHERITS_ATTRIBUTE),
			GetAttributeValue(reader, XML_IMMUTABLE_ATTRIBUTE, false));

		//设置其他属性
		entity.Alias = reader.GetAttribute(XML_ALIAS_ATTRIBUTE) ?? reader.GetAttribute(XML_TABLE_ATTRIBUTE);
		entity.Driver = reader.GetAttribute(XML_DRIVER_ATTRIBUTE);

		var keys = new List<string>();
		int depth = reader.Depth;

		while(reader.Read() && reader.Depth > depth)
		{
			if(reader.NodeType != XmlNodeType.Element)
				continue;

			switch(reader.LocalName)
			{
				case XML_KEY_ELEMENT:
					while(reader.Read() && reader.Depth > depth + 1)
					{
						if(reader.NodeType != XmlNodeType.Element)
							continue;

						if(reader.Name == XML_MEMBER_ELEMENT)
							keys.Add(reader.GetAttribute(XML_NAME_ATTRIBUTE));
						else
							unrecognize();
					}

					break;
				case XML_PROPERTY_ELEMENT:
					var property = new DataEntitySimplexProperty(entity,
						reader.GetAttribute(XML_NAME_ATTRIBUTE),
						DataType.Get(GetAttributeValue<string>(reader, XML_TYPE_ATTRIBUTE)),
						nullable: GetAttributeValue(reader, XML_NULLABLE_ATTRIBUTE, true),
						immutable: GetAttributeValue(reader, XML_IMMUTABLE_ATTRIBUTE, false))
					{
						Hint = GetAttributeValue<string>(reader, XML_HINT_ATTRIBUTE),
						Alias = GetAttributeValue<string>(reader, XML_ALIAS_ATTRIBUTE) ?? GetAttributeValue<string>(reader, XML_FIELD_ATTRIBUTE),
						Length = GetAttributeValue<int>(reader, XML_LENGTH_ATTRIBUTE),
						Precision = GetAttributeValue<byte>(reader, XML_PRECISION_ATTRIBUTE),
						Scale = GetAttributeValue<byte>(reader, XML_SCALE_ATTRIBUTE),
						Sortable = GetAttributeValue(reader, XML_SORTABLE_ATTRIBUTE, false),
					};

					try
					{
						//设置默认值的字面量
						property.DefaultValue = GetAttributeValue<string>(reader, XML_DEFAULT_ATTRIBUTE);
					}
					catch(Exception ex)
					{
						throw new MetadataFileException(string.Format(Properties.Resources.MetadataFile_InvalidDefaultValue_Message, GetAttributeValue<string>(reader, XML_DEFAULT_ATTRIBUTE), property.Name, entity, provider.FilePath), ex);
					}

					try
					{
						//设置序号器元数据信息
						var sequence = GetAttributeValue<string>(reader, XML_SEQUENCE_ATTRIBUTE);

						if(!string.IsNullOrWhiteSpace(sequence))
							property.Sequence = DataEntityPropertySequence.Create(property, sequence);
					}
					catch(Exception ex)
					{
						throw new MetadataFileException(string.Format(Properties.Resources.MetadataFile_InvalidSequence_Message, GetAttributeValue<string>(reader, XML_SEQUENCE_ATTRIBUTE), property.Name, entity, provider.FilePath), ex);
					}

					//将解析成功的属性元素加入到实体的属性集合
					entity.Properties.Add(property);

					break;
				case XML_COMPLEXPROPERTY_ELEMENT:
					var complexProperty = new DataEntityComplexProperty(entity,
						reader.GetAttribute(XML_NAME_ATTRIBUTE),
						reader.GetAttribute(XML_PORT_ATTRIBUTE),
						GetAttributeValue(reader, XML_IMMUTABLE_ATTRIBUTE, false))
					{
						Hint = GetAttributeValue<string>(reader, XML_HINT_ATTRIBUTE),
						Behaviors = GetAttributeValue(reader, XML_BEHAVIORS_ATTRIBUTE, GetBehaviors),
					};

					var multiplicity = reader.GetAttribute(XML_MULTIPLICITY_ATTRIBUTE);

					if(multiplicity != null && multiplicity.Length > 0)
					{
						complexProperty.Multiplicity = multiplicity switch
						{
							"*" => DataAssociationMultiplicity.Many,
							"1" or "!" => DataAssociationMultiplicity.One,
							"?" or "0..1" => DataAssociationMultiplicity.ZeroOrOne,
							_ => throw new DataException(string.Format(Properties.Resources.MetadataFile_InvalidMultiplicity_Message, multiplicity)),
						};
					}

					var links = new List<DataAssociationLink>();

					while(reader.Read() && reader.Depth > depth + 1)
					{
						if(reader.NodeType != XmlNodeType.Element)
							continue;

						if(reader.LocalName == XML_LINK_ELEMENT)
						{
							links.Add(new DataAssociationLink(complexProperty,
									GetAttributeValue<string>(reader, XML_PORT_ATTRIBUTE),
									GetAttributeValue<string>(reader, XML_ANCHOR_ATTRIBUTE)
							));
						}
						else if(reader.LocalName == XML_CONSTRAINTS_ELEMENT)
						{
							if(reader.IsEmptyElement)
								continue;

							var constraints = new List<DataAssociationConstraint>();

							while(reader.Read() && reader.Depth > depth + 2)
							{
								if(reader.NodeType != XmlNodeType.Element)
									continue;

								if(reader.LocalName == XML_CONSTRAINT_ELEMENT)
								{
									constraints.Add(
										new DataAssociationConstraint(
											GetAttributeValue<string>(reader, XML_NAME_ATTRIBUTE),
											GetAttributeValue(reader, XML_ACTOR_ATTRIBUTE,
												complexProperty.Multiplicity == DataAssociationMultiplicity.Many ?
												DataAssociationConstraintActor.Foreign :
												DataAssociationConstraintActor.Principal),
											GetAttributeValue<object>(reader, XML_VALUE_ATTRIBUTE)));
								}
								else
								{
									unrecognize();
								}
							}

							if(constraints.Count > 0)
								complexProperty.Constraints = constraints.ToArray();
						}
						else
							unrecognize();
					}

					if(links == null || links.Count == 0)
						throw new DataException(string.Format(Properties.Resources.MetadataFile_MissingComplexPropertyLinks_Message, complexProperty.Name, provider.FilePath));

					//设置复合属性的链接集属性
					complexProperty.Links = links.ToArray();

					//将解析成功的属性元素加入到实体的属性集合
					entity.Properties.Add(complexProperty);

					break;
				default:
					unrecognize();
					break;
			}
		}

		//主键成员必须在当前定义中声明，不能依赖其他文件补齐
		if(keys.Count > 0)
		{
			for(int i = 0; i < keys.Count; i++)
			{
				var name = keys[i];

				if(string.IsNullOrWhiteSpace(name) || !entity.Properties.TryGetValue(name, out var member) || !member.IsSimplex)
					throw new MetadataFileException(string.Format(Properties.Resources.MetadataFile_InvalidKeyMember_Message, provider.FilePath, entity.QualifiedName, i + 1, name));
			}

			entity.SetKey(keys);
		}

		return entity;
	}

	private static MetadataCommand ResolveCommand(XmlReader reader, MetadataFile provider, string @namespace, Action unrecognize)
	{
		//创建命令元素对象
		var command = new MetadataCommand(@namespace,
			reader.GetAttribute(XML_NAME_ATTRIBUTE),
			reader.GetAttribute(XML_ALIAS_ATTRIBUTE))
		{
			Type = GetAttributeValue(reader, XML_TYPE_ATTRIBUTE, DataCommandType.Text),
			Alias = GetAttributeValue<string>(reader, XML_ALIAS_ATTRIBUTE),
			Mutability = GetAttributeValue(reader, XML_MUTABILITY_ATTRIBUTE, DataCommandMutability.Delete | DataCommandMutability.Insert | DataCommandMutability.Update),
		};

		//注意：首先尝试从外部脚本文件中加载命令文本
		command.Scriptor.Load(Path.GetDirectoryName(provider.FilePath));

		int depth = reader.Depth;

		while(reader.Read() && reader.Depth > depth)
		{
			if(reader.NodeType != XmlNodeType.Element)
				continue;

			switch(reader.LocalName)
			{
				case XML_PARAMETER_ELEMENT:
					var parameter = new DataCommandParameter(reader.GetAttribute(XML_NAME_ATTRIBUTE), DataType.Get(GetAttributeValue<string>(reader, XML_TYPE_ATTRIBUTE)))
					{
						Direction = GetAttributeValue(reader, XML_DIRECTION_ATTRIBUTE, value => GetDirection(value)),
						Alias = GetAttributeValue<string>(reader, XML_ALIAS_ATTRIBUTE),
						Length = GetAttributeValue<int>(reader, XML_LENGTH_ATTRIBUTE),
						Precision = GetAttributeValue<byte?>(reader, XML_PRECISION_ATTRIBUTE),
						Scale = GetAttributeValue<byte?>(reader, XML_SCALE_ATTRIBUTE),
						Nullable = GetAttributeValue<bool?>(reader, XML_NULLABLE_ATTRIBUTE),
						Value = GetAttributeValue<object>(reader, XML_VALUE_ATTRIBUTE),
					};

					//将解析成功的命令参数元素加入到命令的参数集合
					command.Parameters.Add(parameter);

					break;
				case XML_SCRIPT_ELEMENT:
					var driver = reader.GetAttribute(XML_DRIVER_ATTRIBUTE);

					if(reader.Read() && (reader.NodeType == XmlNodeType.Text || reader.NodeType == XmlNodeType.CDATA))
						command.Scriptor.SetScript(driver, reader.Value);

					break;
				default:
					unrecognize();
					break;
			}
		}

		return command;

		static System.Data.ParameterDirection GetDirection(string value)
		{
			if(string.IsNullOrEmpty(value))
				return System.Data.ParameterDirection.Input;

			if(Enum.TryParse<System.Data.ParameterDirection>(value, true, out var direction))
				return direction;

			return value.ToLowerInvariant() switch
			{
				"in" => System.Data.ParameterDirection.Input,
				"out" => System.Data.ParameterDirection.Output,
				"both" => System.Data.ParameterDirection.InputOutput,
				"result" => System.Data.ParameterDirection.ReturnValue,
				"return" => System.Data.ParameterDirection.ReturnValue,
				_ => throw new MetadataFileException(string.Format(Properties.Resources.MetadataFile_InvalidAttributeValue_Message, value, XML_DIRECTION_ATTRIBUTE, XML_PARAMETER_ELEMENT)),
			};
		}
	}
	#endregion

	#region 虚拟方法
	protected virtual XmlReader CreateReader(Func<XmlReaderSettings, XmlParserContext, XmlReader> createThunk)
	{
		var nameTable = CreateXmlNameTable();
		var settings = new XmlReaderSettings()
		{
			CloseInput = false,
			IgnoreComments = true,
			IgnoreWhitespace = true,
			NameTable = nameTable,
			ValidationType = ValidationType.None,
		};

		var namespaceManager = new XmlNamespaceManager(nameTable);
		namespaceManager.AddNamespace(string.Empty, XML_NAMESPACE_URI);

		return createThunk(settings, new XmlParserContext(nameTable, namespaceManager, XML_SCHEMA_ELEMENT, XmlSpace.None));
	}

	protected virtual bool OnUnrecognizedElement(XmlReader reader, MetadataFile file, object container) => false;
	#endregion

	#region 私有方法
	private static T GetAttributeValue<T>(XmlReader reader, string name, T defaultValue = default)
	{
		string elementName = reader.NodeType == XmlNodeType.Element ? reader.Name : string.Empty;

		if(reader.MoveToAttribute(name))
		{
			//首先获取当前特性的文本值
			object attributeValue = reader.Value.Trim();

			//将读取器的指针移到当前特性所属的元素
			reader.MoveToElement();

			if(typeof(T) == typeof(string))
				return (T)attributeValue;

			//为指定名称的特性值做类型转换，如果转换失败则抛出异常
			if(!Zongsoft.Common.Convert.TryConvertValue<T>(attributeValue, out var result))
				throw new MetadataFileException(string.Format(Properties.Resources.MetadataFile_InvalidAttributeValue_Message, attributeValue, name, elementName));

			return result;
		}

		//返回默认值
		return defaultValue;
	}

	private static T GetAttributeValue<T>(XmlReader reader, string name, Func<string, T> converter)
	{
		if(reader.MoveToAttribute(name))
		{
			//首先获取当前特性的文本值
			var attributeValue = reader.Value.Trim();

			//将读取器的指针移到当前特性所属的元素
			reader.MoveToElement();

			if(typeof(T) == typeof(string))
				return (T)(object)attributeValue;

			return converter(attributeValue);
		}

		//返回默认值
		return converter(null);
	}

	private void ProcessUnrecognizedElement(XmlReader reader, MetadataFile file, object container)
	{
		if(reader == null)
			throw new ArgumentNullException(nameof(reader));

		string elementName = null;

		if(reader.ReadState == ReadState.Initial && reader.Read())
			elementName = reader.Name;
		else if(reader.NodeType == XmlNodeType.Element)
			elementName = reader.Name;

		if(!this.OnUnrecognizedElement(reader, file, container))
		{
			var filePath = file != null ? file.FilePath : string.Empty;

			if(string.IsNullOrWhiteSpace(elementName))
				throw new MetadataFileException(string.Format(Properties.Resources.MetadataFile_UnrecognizedElements_Message, filePath));
			else
				throw new MetadataFileException(string.Format(Properties.Resources.MetadataFile_UnrecognizedElement_Message, elementName, filePath));
		}
	}

	private static DataEntityComplexPropertyBehaviors GetBehaviors(string value)
	{
		if(value == null)
			return DataEntityComplexPropertyBehaviors.None;

		var behaviors = DataEntityComplexPropertyBehaviors.None;
		foreach(var part in value.Split(','))
		{
			behaviors |= part.Trim().ToLowerInvariant() switch
			{
				"none" => DataEntityComplexPropertyBehaviors.None,
				"principal" => DataEntityComplexPropertyBehaviors.Principal,
				"restricts" => DataEntityComplexPropertyBehaviors.Restricts,
				_ => throw new MetadataFileException(string.Format(Properties.Resources.MetadataFile_InvalidAttributeValue_Message, value, XML_BEHAVIORS_ATTRIBUTE, XML_COMPLEXPROPERTY_ELEMENT)),
			};
		}

		return behaviors;
	}

	private static NameTable CreateXmlNameTable()
	{
		var nameTable = new NameTable();

		nameTable.Add(XML_SCHEMA_ELEMENT);
		nameTable.Add(XML_MAPPING_ELEMENT);
		nameTable.Add(XML_CONTAINER_ELEMENT);
		nameTable.Add(XML_ENTITY_ELEMENT);
		nameTable.Add(XML_KEY_ELEMENT);
		nameTable.Add(XML_MEMBER_ELEMENT);
		nameTable.Add(XML_PROPERTY_ELEMENT);
		nameTable.Add(XML_COMPLEXPROPERTY_ELEMENT);
		nameTable.Add(XML_COMMAND_ELEMENT);
		nameTable.Add(XML_PARAMETER_ELEMENT);
		nameTable.Add(XML_SCRIPT_ELEMENT);
		nameTable.Add(XML_LINK_ELEMENT);
		nameTable.Add(XML_CONSTRAINTS_ELEMENT);
		nameTable.Add(XML_CONSTRAINT_ELEMENT);

		nameTable.Add(XML_NAME_ATTRIBUTE);
		nameTable.Add(XML_TYPE_ATTRIBUTE);
		nameTable.Add(XML_HINT_ATTRIBUTE);
		nameTable.Add(XML_ROLE_ATTRIBUTE);
		nameTable.Add(XML_ALIAS_ATTRIBUTE);
		nameTable.Add(XML_FIELD_ATTRIBUTE);
		nameTable.Add(XML_TABLE_ATTRIBUTE);
		nameTable.Add(XML_INHERITS_ATTRIBUTE);
		nameTable.Add(XML_LENGTH_ATTRIBUTE);
		nameTable.Add(XML_DEFAULT_ATTRIBUTE);
		nameTable.Add(XML_NULLABLE_ATTRIBUTE);
		nameTable.Add(XML_SORTABLE_ATTRIBUTE);
		nameTable.Add(XML_SEQUENCE_ATTRIBUTE);
		nameTable.Add(XML_PRECISION_ATTRIBUTE);
		nameTable.Add(XML_SCALE_ATTRIBUTE);
		nameTable.Add(XML_DIRECTION_ATTRIBUTE);
		nameTable.Add(XML_IMMUTABLE_ATTRIBUTE);
		nameTable.Add(XML_MULTIPLICITY_ATTRIBUTE);
		nameTable.Add(XML_PORT_ATTRIBUTE);
		nameTable.Add(XML_ANCHOR_ATTRIBUTE);
		nameTable.Add(XML_ACTOR_ATTRIBUTE);
		nameTable.Add(XML_VALUE_ATTRIBUTE);
		nameTable.Add(XML_PATH_ATTRIBUTE);
		nameTable.Add(XML_DRIVER_ATTRIBUTE);
		nameTable.Add(XML_BEHAVIORS_ATTRIBUTE);
		nameTable.Add(XML_MUTABILITY_ATTRIBUTE);

		return nameTable;
	}
	#endregion
}
