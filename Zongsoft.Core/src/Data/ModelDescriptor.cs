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
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Reflection;
using System.ComponentModel;
using System.Collections.Generic;

using Zongsoft.Common;
using Zongsoft.Reflection;

namespace Zongsoft.Data;

/// <summary>表示数据模型元信息的类。</summary>
public partial class ModelDescriptor : INotifyPropertyChanged, INotifyPropertyChanging, IJsonOnDeserializing, IJsonOnDeserialized
{
	#region 事件定义
	public event PropertyChangedEventHandler PropertyChanged;
	public event PropertyChangingEventHandler PropertyChanging;
	#endregion

	#region 成员字段
	private ModelPropertyDescriptor.SimplexPropertyDescriptor[] _key;
	private bool _deserializing;
	#endregion

	#region 构造函数
	public ModelDescriptor()
	{
		_key = [];
		this.Properties = new(this);
	}

	public ModelDescriptor(Type type) : this() => this.Populate(type);
	#endregion

	#region 公共属性
	/// <summary>获取或设置所属命名空间。</summary>
	public string Namespace
	{
		get; set
		{
			this.OnPropertyChanging(nameof(this.Namespace));
			field = value;
			this.OnPropertyChanged(nameof(this.Namespace));
		}
	}

	/// <summary>获取或设置模型名称。</summary>
	public string Name
	{
		get; set
		{
			this.OnPropertyChanging(nameof(this.Name));
			field = value;
			this.OnPropertyChanged(nameof(this.Name));
		}
	}

	/// <summary>获取或设置限定名称。</summary>
	public string QualifiedName
	{
		get => string.IsNullOrEmpty(this.Namespace) ? this.Name : $"{this.Namespace}{Type.Delimiter}{this.Name}";
		set
		{
			this.OnPropertyChanging(nameof(this.QualifiedName));

			if(string.IsNullOrEmpty(value))
			{
				this.Name = string.Empty;
				this.Namespace = null;
			}
			else
			{
				var index = value.LastIndexOf(Type.Delimiter);

				if(index < 0)
				{
					this.Name = value;
					this.Namespace = null;
				}
				else
				{
					this.Name = value[(index + 1)..];
					this.Namespace = value[..index];
				}
			}

			this.OnPropertyChanged(nameof(this.QualifiedName));
		}
	}

	/// <summary>获取或设置模型别名。</summary>
	public string Alias
	{
		get; set
		{
			this.OnPropertyChanging(nameof(this.Alias));
			field = value;
			this.OnPropertyChanged(nameof(this.Alias));
		}
	}

	/// <summary>获取或设置一个值，指示是否为不可变模型。</summary>
	public bool Immutable
	{
		get; set
		{
			this.OnPropertyChanging(nameof(this.Immutable));
			field = value;
			this.OnPropertyChanged(nameof(this.Immutable));
		}
	}

	/// <summary>获取或设置模型类型。</summary>
	public Type Type
	{
		get; set
		{
			this.OnPropertyChanging(nameof(this.Type));
			field = value;
			this.OnPropertyChanged(nameof(this.Type));
		}
	}

	/// <summary>获取或设置模型标题。</summary>
	public string Title
	{
		get => string.IsNullOrEmpty(field) ? this.GetTitle() : field;
		set
		{
			this.OnPropertyChanging(nameof(this.Title));
			field = value;
			this.OnPropertyChanged(nameof(this.Title));
		}
	}

	/// <summary>获取或设置模型描述文本。</summary>
	public string Description
	{
		get => string.IsNullOrEmpty(field) ? this.GetDescription() : field;
		set
		{
			this.OnPropertyChanging(nameof(this.Description));
			field = value;
			this.OnPropertyChanged(nameof(this.Description));
		}
	}

	/// <summary>获取一个值，指示模型是否定义了主键。</summary>
	[JsonIgnore]
	[Serialization.SerializationMember(Ignored = true)]
	public bool HasKey => _key.Length > 0;

	/// <summary>获取或设置按主键顺序排列的模型单值属性，空值表示清除主键。</summary>
	[JsonConverter(typeof(KeyJsonConverter))]
	public ModelPropertyDescriptor.SimplexPropertyDescriptor[] Key
	{
		get => _key;
		set
		{
			value ??= [];

			//JSON 中主键名称可以先于属性集出现，待整个模型读取完毕后再绑定
			if(_deserializing)
			{
				_key = value;
				return;
			}

			if(_key.SequenceEqual(value, ReferenceEqualityComparer.Instance))
				return;

			for(int i = 0; i < value.Length; i++)
			{
				var member = value[i];

				if(string.IsNullOrWhiteSpace(member?.Name) || !this.Properties.TryGetValue(member.Name, out var property) ||
				   !ReferenceEquals(property, member) || value.AsSpan(0, i).Contains(member, ReferenceEqualityComparer.Instance))
					throw new ArgumentException(this.GetKeyError(member?.Name), nameof(value));
			}

			this.ChangeKey(value);
		}
	}

	/// <summary>获取模型属性信息集。</summary>
	[JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
	public ModelPropertyDescriptorCollection Properties { get; }
	#endregion

	#region 内部方法
	internal void ChangeKey(ModelPropertyDescriptor.SimplexPropertyDescriptor[] value, Action update = null)
	{
		var changed = this.HasKey != (value.Length > 0);
		var members = new List<ModelPropertyDescriptor.SimplexPropertyDescriptor>();

		foreach(var member in _key)
		{
			if(!value.Contains(member, ReferenceEqualityComparer.Instance))
				members.Add(member);
		}

		foreach(var member in value)
		{
			if(!member.IsPrimaryKey)
				members.Add(member);
		}

		this.OnPropertyChanging(nameof(this.Key));
		if(changed)
			this.OnPropertyChanging(nameof(this.HasKey));

		foreach(var member in members)
			member.OnPrimaryKeyChanging();

		update?.Invoke();
		_key = value;

		foreach(var member in members)
			member.OnPrimaryKeyChanged();

		if(changed)
			this.OnPropertyChanged(nameof(this.HasKey));

		this.OnPropertyChanged(nameof(this.Key));
	}

	private void Populate(Type type)
	{
		type = Model.GetModelType(type);
		if(type == null || type.ContainsGenericParameters || (type.IsGenericType && typeof(System.Collections.IEnumerable).IsAssignableFrom(type)))
			return;

		this.Type = type;

		(var @namespace, var name) = GetQualifiedName(type, out var attribute);
		this.Name = name;
		this.Namespace = @namespace;

		if(attribute != null)
		{
			this.Alias = attribute.Alias;
			this.Immutable = attribute.Immutable;
		}

		var fields = type.GetFields(BindingFlags.Public | BindingFlags.Instance);
		for(int i = 0; i < fields.Length; i++)
		{
			var field = fields[i];
			if(field.IsInitOnly)
				continue;

			SetProperty(this, field);
		}

		var properties = GetProperties(type);
		for(int i = 0; i < properties.Length; i++)
		{
			var property = properties[i];
			if(property.IsIndexer() || !property.CanRead || !property.CanWrite)
				continue;

			SetProperty(this, property);
		}

		if(attribute?.Key is { Length: > 0 })
		{
			_key = this.ResolveKey(attribute.Key, out var error) ?? throw new InvalidOperationException(error);

			foreach(var member in _key)
			{
				member.Nullable = false;
				member.Sortable = true;
			}
		}

		static PropertyInfo[] GetProperties(Type type)
		{
			var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance);
			if(!type.IsInterface)
				return properties;

			var members = new Dictionary<string, PropertyInfo>(StringComparer.OrdinalIgnoreCase);
			foreach(var property in properties)
				members.TryAdd(property.Name, property);

			foreach(var contract in type.GetInterfaces())
			{
				foreach(var property in contract.GetProperties(BindingFlags.Public | BindingFlags.Instance))
				{
					if(!members.TryGetValue(property.Name, out var existing) || existing.DeclaringType.IsAssignableFrom(property.DeclaringType))
						members[property.Name] = property;
				}
			}

			return [.. members.Values];
		}

		static void SetProperty(ModelDescriptor descriptor, MemberInfo member)
		{
			if(descriptor.Properties.TryGetValue(member.Name, out var property))
				property.Populate(member);
			else
			{
				property = ModelPropertyDescriptor.Create(member);

				if(property != null)
					descriptor.Properties.Add(property);
			}
		}
	}

	internal ModelPropertyDescriptor.SimplexPropertyDescriptor[] ResolveKey(IEnumerable<string> names, out string error)
	{
		var members = new List<ModelPropertyDescriptor.SimplexPropertyDescriptor>();

		foreach(var name in names)
		{
			if(string.IsNullOrWhiteSpace(name) || !this.Properties.TryGetValue(name, out var property) ||
			   !property.IsSimplex(out var member) || members.Contains(member, ReferenceEqualityComparer.Instance))
			{
				error = this.GetKeyError(name);
				return null;
			}

			members.Add(member);
		}

		error = null;
		return [.. members];
	}

	internal static (string @namespace, string name) GetQualifiedName(Type type, out ModelAttribute attribute)
	{
		if(type == null)
		{
			attribute = null;
			return default;
		}

		var elementType = TypeExtension.GetElementType(type);
		var name = elementType != null ? elementType.Name : type.Name;

		attribute = type.GetCustomAttribute<ModelAttribute>(true);
		if(attribute != null && !string.IsNullOrEmpty(attribute.Name))
		{
			(name, var @namespace) = DataUtility.Qualify(attribute.Name);

			//注：如果模型注解的名称为完整限定名则直接使用它
			if(!string.IsNullOrEmpty(@namespace))
				return (@namespace, name);
		}

		var module = Services.ApplicationModuleAttribute.Find(type);
		if(module == null || string.IsNullOrEmpty(module.Name))
			return (null, name);

		return (module.Name, name);
	}
	#endregion

	#region 事件触发
	protected virtual void OnPropertyChanged(string propertyName) => this.PropertyChanged?.Invoke(this, new(propertyName));
	protected virtual void OnPropertyChanging(string propertyName) => this.PropertyChanging?.Invoke(this, new(propertyName));
	#endregion

	#region 显式实现
	void IJsonOnDeserializing.OnDeserializing() => _deserializing = true;
	void IJsonOnDeserialized.OnDeserialized()
	{
		_deserializing = false;

		if(this.HasKey)
			_key = this.ResolveKey(_key.Select(static key => key.Name), out var error) ?? throw new JsonException(error);
	}
	#endregion

	#region 私有方法
	private string GetKeyError(string name) => string.Format(Zongsoft.Properties.Resources.Model_InvalidKeyMember_Message, this.QualifiedName, name);

	private string GetTitle() => this.GetResourceString(
		$"{this.QualifiedName}.{nameof(this.Title)}",
		this.QualifiedName,
		$"{this.QualifiedName}.{nameof(this.Title)}",
		this.Name);

	private string GetDescription() => this.GetResourceString(
		$"{this.QualifiedName}.{nameof(this.Description)}",
		$"{this.Name}.{nameof(this.Description)}");

	internal string GetResourceString(params ReadOnlySpan<string> names)
	{
		var type = this.Type;
		if(type != null)
			return Resources.ResourceUtility.GetResourceString(type, names);

		var assemblies = AppDomain.CurrentDomain.GetAssemblies();

		for(int i = 0; i < assemblies.Length; i++)
		{
			var module = Services.ApplicationModuleAttribute.Find(assemblies[i]);

			if(module != null && Equals(module.Name, this.Namespace))
			{
				var result = Resources.ResourceUtility.GetResourceString(assemblies[i], names);

				if(!string.IsNullOrEmpty(result))
					return result;
			}
		}

		return null;

		static bool Equals(string a, string b, StringComparison comparison = StringComparison.OrdinalIgnoreCase) =>
			(string.IsNullOrEmpty(a) && string.IsNullOrEmpty(b)) || string.Equals(a, b, comparison);
	}
	#endregion

	#region 嵌套子类
	private sealed class KeyJsonConverter : JsonConverter<ModelPropertyDescriptor.SimplexPropertyDescriptor[]>
	{
		public override ModelPropertyDescriptor.SimplexPropertyDescriptor[] Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
		{
			if(reader.TokenType != JsonTokenType.StartArray)
				throw new JsonException();

			var members = new List<ModelPropertyDescriptor.SimplexPropertyDescriptor>();
			while(reader.Read())
			{
				if(reader.TokenType == JsonTokenType.EndArray)
					return [.. members];

				if(reader.TokenType != JsonTokenType.String)
					throw new JsonException();

				members.Add(new() { Name = reader.GetString() });
			}

			throw new JsonException();
		}

		public override void Write(Utf8JsonWriter writer, ModelPropertyDescriptor.SimplexPropertyDescriptor[] value, JsonSerializerOptions options)
		{
			writer.WriteStartArray();

			foreach(var member in value)
				writer.WriteStringValue(member.Name);

			writer.WriteEndArray();
		}
	}
	#endregion

	#region 重写方法
	public override string ToString()
	{
		if(this.Type == null)
			return string.IsNullOrEmpty(this.Alias) ?
				$"{this.QualifiedName}" :
				$"{this.QualifiedName}({this.Alias})";
		else
			return string.IsNullOrEmpty(this.Alias) ?
				$"{this.QualifiedName}:{TypeAlias.GetAlias(this.Type)}" :
				$"{this.QualifiedName}:{TypeAlias.GetAlias(this.Type)}({this.Alias})";
	}
	#endregion
}
