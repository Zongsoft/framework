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
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using System.Collections;
using System.Collections.Generic;

namespace Zongsoft.Data;

public abstract class DataExistContextBase : DataAccessContextBase<IDataExistsOptions>
{
	#region 构造函数
	protected DataExistContextBase(IDataAccess dataAccess, string name, ICondition criteria, IDataExistsOptions options = null) : base(dataAccess, name, DataAccessMethod.Exists, options ?? new DataExistsOptions())
	{
		this.Criteria = criteria;
		this.Entity = dataAccess.GetEntity(name);
	}
	#endregion

	#region 公共属性
	/// <summary>获取数据访问对应的实体元数据。</summary>
	public Metadata.IDataEntity Entity { get; }

	/// <summary>获取数据访问实体支持的驱动。</summary>
	public string Driver => this.Entity.Driver;

	/// <summary>获取或设置判断操作的条件。</summary>
	public ICondition Criteria { get; set; }

	/// <summary>获取或设置判断操作的结果，即指定条件的数据是否存在。</summary>
	public bool Result { get; set; }

	/// <summary>获取或设置当前判断操作的验证器。</summary>
	public IDataValidator Validator { get; init; }
	#endregion

	#region 公共方法
	public ValueTask<ICondition> ValidateAsync(CancellationToken cancellation = default) => this.ValidateAsync(null, cancellation);

	public ValueTask<ICondition> ValidateAsync(ICondition criteria, CancellationToken cancellation = default)
	{
		var validator = this.Options.ValidatorSuppressed ? null : this.Validator;

		return validator == null ?
			ValueTask.FromResult(criteria ?? this.Criteria) :
			validator.ValidateAsync(this, criteria ?? this.Criteria, cancellation);
	}
	#endregion
}

public abstract class DataExecuteContextBase : DataAccessContextBase<IDataExecuteOptions>
{
	#region 构造函数
	protected DataExecuteContextBase(IDataAccess dataAccess, string name, bool isScalar, Type resultType, IEnumerable<Parameter> parameters, IDataExecuteOptions options = null) : base(dataAccess, name, DataAccessMethod.Execute, options ?? new DataExecuteOptions())
	{
		this.IsScalar = isScalar;
		this.ResultType = resultType;
		this.Parameters = parameters;
		this.Command = dataAccess.GetCommand(name);
	}
	#endregion

	#region 公共属性
	/// <summary>获取数据访问对应的命令元数据。</summary>
	public Metadata.IDataCommand Command { get; }

	/// <summary>获取一个值，指示是否为返回单值。</summary>
	public bool IsScalar { get; }

	/// <summary>获取或设置执行结果的类型。</summary>
	public Type ResultType { get; set; }

	/// <summary>获取或设置执行操作的结果。</summary>
	public object Result { get; set; }

	/// <summary>获取执行操作的参数集。</summary>
	public IEnumerable<Parameter> Parameters { get; }
	#endregion
}

public abstract class DataAggregateContextBase : DataAccessContextBase<IDataAggregateOptions>
{
	#region 构造函数
	protected DataAggregateContextBase(IDataAccess dataAccess, string name, DataAggregate aggregate, ICondition criteria, IDataAggregateOptions options = null) : base(dataAccess, name, DataAccessMethod.Aggregate, options ?? new DataAggregateOptions())
	{
		this.Criteria = criteria;
		this.Aggregate = aggregate;
		this.Entity = dataAccess.GetEntity(name);
	}
	#endregion

	#region 公共属性
	/// <summary>获取数据访问对应的实体元数据。</summary>
	public Metadata.IDataEntity Entity { get; }

	/// <summary>获取数据访问实体支持的驱动。</summary>
	public string Driver => this.Entity.Driver;

	/// <summary>获取或设置聚合操作的结果。</summary>
	public object Result { get; set; }

	/// <summary>获取聚合操作的聚合元素。</summary>
	public DataAggregate Aggregate { get; }

	/// <summary>获取或设置聚合操作的条件。</summary>
	public ICondition Criteria { get; set; }

	/// <summary>获取或设置当前聚合操作的验证器。</summary>
	public IDataValidator Validator { get; init; }
	#endregion

	#region 公共方法
	public ValueTask<ICondition> ValidateAsync(CancellationToken cancellation = default) => this.ValidateAsync(null, cancellation);

	public ValueTask<ICondition> ValidateAsync(ICondition criteria, CancellationToken cancellation = default)
	{
		var validator = this.Options.ValidatorSuppressed ? null : this.Validator;

		return validator == null ?
			ValueTask.FromResult(criteria ?? this.Criteria) :
			validator.ValidateAsync(this, criteria ?? this.Criteria, cancellation);
	}

	public T? GetValue<T>() where T : struct, IEquatable<T>
	{
		if(this.Result is BigInteger or Int128 or UInt128 && !typeof(T).IsEnum)
		{
			//部分驱动以宽整数返回 SUM，保留完整数值，按请求的类型检查溢出
			BigInteger integer = this.Result switch
			{
				Int128 signed => signed,
				UInt128 unsigned => unsigned,
				_ => (BigInteger)this.Result,
			};

			object number = Type.GetTypeCode(typeof(T)) switch
			{
				TypeCode.Byte => byte.CreateChecked(integer),
				TypeCode.SByte => sbyte.CreateChecked(integer),
				TypeCode.Int16 => short.CreateChecked(integer),
				TypeCode.UInt16 => ushort.CreateChecked(integer),
				TypeCode.Int32 => int.CreateChecked(integer),
				TypeCode.UInt32 => uint.CreateChecked(integer),
				TypeCode.Int64 => long.CreateChecked(integer),
				TypeCode.UInt64 => ulong.CreateChecked(integer),
				TypeCode.Single => float.CreateChecked(integer),
				TypeCode.Double => double.CreateChecked(integer),
				TypeCode.Decimal => decimal.CreateChecked(integer),
				_ when typeof(T) == typeof(BigInteger) => integer,
				_ when typeof(T) == typeof(Int128) => Int128.CreateChecked(integer),
				_ when typeof(T) == typeof(UInt128) => UInt128.CreateChecked(integer),
				_ => null,
			};

			if(number != null)
				return (T)number;
		}

		return this.Result == null ? null : Zongsoft.Common.Convert.ConvertValue<T>(this.Result);
	}
	#endregion
}

public abstract class DataImportContextBase : DataAccessContextBase<IDataImportOptions>
{
	#region 构造函数
	protected DataImportContextBase(IDataAccess dataAccess, string name, object data, IEnumerable<string> members, IDataImportOptions options = null) : base(dataAccess, name, DataAccessMethod.Import, options ?? new DataImportOptions())
	{
		this.Data = data ?? throw new ArgumentNullException(nameof(data));
		this.Members = members == null ? Array.Empty<string>() : members.ToArray();
		this.Entity = dataAccess.GetEntity(name);
	}
	#endregion

	#region 公共属性
	/// <summary>获取数据访问对应的实体元数据。</summary>
	public Metadata.IDataEntity Entity { get; }

	/// <summary>获取数据访问实体支持的驱动。</summary>
	public string Driver => this.Entity.Driver;

	/// <summary>获取或设置导入的记录数。</summary>
	public int Count { get; set; }

	/// <summary>获取或设置导入操作的数据。</summary>
	public object Data { get; set; }

	/// <summary>获取或设置导入操作的数据成员(字段)名数组。</summary>
	public string[] Members { get; set; }

	/// <summary>获取插入数据的元素类型。</summary>
	public virtual Type ModelType
	{
		get
		{
			var data = this.Data;

			if(data == null)
				return null;

			return Collections.Enumerable.IsAsyncEnumerable(data, out var elementType) ? elementType : Common.TypeExtension.GetElementType(data.GetType());
		}
	}
	#endregion
}

public abstract class DataSelectContextBase : DataAccessContextBase<IDataSelectOptions>
{
	#region 成员字段
	private object _result;
	#endregion

	#region 构造函数
	protected DataSelectContextBase(IDataAccess dataAccess, string name, Type modelType, Grouping grouping, ICondition criteria, ISchema schema, Paging paging, Sorting[] sortings, IDataSelectOptions options = null) : base(dataAccess, name, DataAccessMethod.Select, options ?? new DataSelectOptions())
	{
		this.Grouping = grouping;
		this.Criteria = criteria;
		this.Schema = schema;
		this.Paging = paging;
		this.Sortings = sortings;
		this.Entity = dataAccess.GetEntity(name);
		this.ModelType = modelType ?? typeof(object);
	}
	#endregion

	#region 公共属性
	/// <summary>获取数据访问对应的实体元数据。</summary>
	public Metadata.IDataEntity Entity { get; }

	/// <summary>获取数据访问实体支持的驱动。</summary>
	public string Driver => this.Entity.Driver;

	/// <summary>获取查询要返回的结果集元素类型。</summary>
	public Type ModelType { get; }

	/// <summary>获取或设置查询操作的条件。</summary>
	public ICondition Criteria { get; set; }

	/// <summary>获取或设置查询操作的结果数据模式（即查询结果的形状结构）。</summary>
	public ISchema Schema { get; set; }

	/// <summary>获取或设置查询操作的分组。</summary>
	public Grouping Grouping { get; set; }

	/// <summary>获取或设置查询操作的分页设置。</summary>
	public Paging Paging { get; set; }

	/// <summary>获取或设置查询操作的排序设置。</summary>
	public Sorting[] Sortings { get; set; }

	/// <summary>获取或设置查询操作的结果集。</summary>
	public object Result
	{
		get => _result;
		set => _result = value ?? throw new ArgumentNullException();
	}

	/// <summary>获取或设置当前查询操作的验证器。</summary>
	public IDataValidator Validator { get; init; }
	#endregion

	#region 公共方法
	public ValueTask<ICondition> ValidateAsync(CancellationToken cancellation = default) => this.ValidateAsync(null, cancellation);

	public ValueTask<ICondition> ValidateAsync(ICondition criteria, CancellationToken cancellation = default)
	{
		var validator = this.Options.ValidatorSuppressed ? null : this.Validator;

		return validator == null ?
			ValueTask.FromResult(criteria ?? this.Criteria) :
			validator.ValidateAsync(this, criteria ?? this.Criteria, cancellation);
	}
	#endregion
}

public abstract class DataDeleteContextBase : DataAccessContextBase<IDataDeleteOptions>, IDataMutateContextBase
{
	#region 构造函数
	protected DataDeleteContextBase(IDataAccess dataAccess, string name, ICondition criteria, ISchema schema, IDataDeleteOptions options = null) : base(dataAccess, name, DataAccessMethod.Delete, options ?? new DataDeleteOptions())
	{
		this.Criteria = criteria;
		this.Schema = schema;
		this.Entity = dataAccess.GetEntity(name);
	}
	#endregion

	#region 公共属性
	/// <summary>获取数据访问对应的实体元数据。</summary>
	public Metadata.IDataEntity Entity { get; }

	/// <summary>获取数据访问实体支持的驱动。</summary>
	public string Driver => this.Entity.Driver;

	/// <summary>获取或设置删除操作的受影响记录数。</summary>
	public int Count { get; set; }

	/// <summary>获取或设置删除操作的条件。</summary>
	public ICondition Criteria { get; set; }

	/// <summary>获取或设置删除操作的数据模式（即删除数据的形状结构）。</summary>
	public ISchema Schema { get; set; }

	/// <summary>获取写入操作的选项对象。</summary>
	IDataMutateOptions IDataMutateContextBase.Options => this.Options;

	/// <inheritdoc cref="IDataMutateContextBase.Returning"/>
	public Returning Returning { get; } = new([]);

	/// <summary>获取或设置当前删除操作的验证器。</summary>
	public IDataValidator Validator { get; init; }
	#endregion

	#region 公共方法
	public ValueTask<ICondition> ValidateAsync(CancellationToken cancellation = default) => this.ValidateAsync(null, cancellation);

	public ValueTask<ICondition> ValidateAsync(ICondition criteria, CancellationToken cancellation = default)
	{
		var validator = this.Options.ValidatorSuppressed ? null : this.Validator;

		return validator == null ?
			ValueTask.FromResult(criteria ?? this.Criteria) :
			validator.ValidateAsync(this, criteria ?? this.Criteria, cancellation);
	}
	#endregion

	#region 显式实现
	object IDataMutateContextBase.Data { get => null; set { } }
	#endregion
}

public abstract class DataInsertContextBase : DataAccessContextBase<IDataInsertOptions>, IDataMutateContextBase
{
	#region 构造函数
	protected DataInsertContextBase(IDataAccess dataAccess, string name, bool isMultiple, object data, ISchema schema, IDataInsertOptions options = null) : base(dataAccess, name, DataAccessMethod.Insert, options ?? new DataInsertOptions())
	{
		this.Data = data ?? throw new ArgumentNullException(nameof(data));
		this.Schema = schema;
		this.IsMultiple = isMultiple;
		this.Entity = dataAccess.GetEntity(name);
	}
	#endregion

	#region 公共属性
	/// <summary>获取数据访问对应的实体元数据。</summary>
	public Metadata.IDataEntity Entity { get; }

	/// <summary>获取数据访问实体支持的驱动。</summary>
	public string Driver => this.Entity.Driver;

	/// <summary>获取一个值，指示是否为批量新增操作。</summary>
	public bool IsMultiple { get; }

	/// <summary>获取或设置插入操作的受影响记录数。</summary>
	public int Count { get; set; }

	/// <summary>获取或设置插入操作的数据。</summary>
	public object Data { get; set; }

	/// <summary>获取或设置插入操作的数据模式（即插入的数据形状结构）。</summary>
	public ISchema Schema { get; set; }

	/// <summary>获取写入操作的选项对象。</summary>
	IDataMutateOptions IDataMutateContextBase.Options => this.Options;

	/// <inheritdoc cref="IDataMutateContextBase.Returning"/>
	public Returning Returning { get; } = new([]);

	/// <summary>获取插入数据的元素类型。</summary>
	public virtual Type ModelType
	{
		get
		{
			var data = this.Data;

			if(data == null)
				return null;

			if(this.IsMultiple && (data is IEnumerable || Collections.Enumerable.IsAsyncEnumerable(data)))
				return Collections.Enumerable.IsAsyncEnumerable(data, out var elementType) ? elementType : Common.TypeExtension.GetElementType(data.GetType());

			return data.GetType();
		}
	}

	/// <summary>获取或设置当前新增操作的验证器。</summary>
	public IDataValidator Validator { get; init; }
	#endregion
}

public abstract class DataUpdateContextBase : DataAccessContextBase<IDataUpdateOptions>, IDataMutateContextBase
{
	#region 构造函数
	protected DataUpdateContextBase(IDataAccess dataAccess, string name, object data, ICondition criteria, ISchema schema, IDataUpdateOptions options = null) : base(dataAccess, name, DataAccessMethod.Update, options ?? new DataUpdateOptions())
	{
		this.Data = data ?? throw new ArgumentNullException(nameof(data));
		this.Criteria = criteria;
		this.Schema = schema;
		this.Entity = dataAccess.GetEntity(name);
	}
	#endregion

	#region 公共属性
	/// <summary>获取数据访问对应的实体元数据。</summary>
	public Metadata.IDataEntity Entity { get; }

	/// <summary>获取数据访问实体支持的驱动。</summary>
	public string Driver => this.Entity.Driver;

	/// <summary>获取或设置更新操作的受影响记录数。</summary>
	public int Count { get; set; }

	/// <summary>获取或设置更新操作的数据。</summary>
	public object Data { get; set; }

	/// <summary>获取或设置更新操作的条件。</summary>
	public ICondition Criteria { get; set; }

	/// <summary>获取或设置更新操作的数据模式（即更新的数据形状结构）。</summary>
	public ISchema Schema { get; set; }

	/// <summary>获取写入操作的选项对象。</summary>
	IDataMutateOptions IDataMutateContextBase.Options => this.Options;

	/// <inheritdoc cref="IDataMutateContextBase.Returning"/>
	public Returning Returning { get; } = new([]);

	/// <summary>获取更新数据的元素类型。</summary>
	public virtual Type ModelType => this.Data?.GetType();

	/// <summary>获取或设置当前更新操作的验证器。</summary>
	public IDataValidator Validator { get; init; }
	#endregion

	#region 公共方法
	public ValueTask<ICondition> ValidateAsync(CancellationToken cancellation = default) => this.ValidateAsync(null, cancellation);

	public ValueTask<ICondition> ValidateAsync(ICondition criteria, CancellationToken cancellation = default)
	{
		var validator = this.Options.ValidatorSuppressed ? null : this.Validator;

		return validator == null ?
			ValueTask.FromResult(criteria ?? this.Criteria) :
			validator.ValidateAsync(this, criteria ?? this.Criteria, cancellation);
	}
	#endregion
}

public abstract class DataUpsertContextBase : DataAccessContextBase<IDataUpsertOptions>, IDataMutateContextBase
{
	#region 构造函数
	protected DataUpsertContextBase(IDataAccess dataAccess, string name, bool isMultiple, object data, ISchema schema, IDataUpsertOptions options = null) : base(dataAccess, name, DataAccessMethod.Upsert, options ?? new DataUpsertOptions())
	{
		this.Data = data ?? throw new ArgumentNullException(nameof(data));
		this.Schema = schema;
		this.IsMultiple = isMultiple;
		this.Entity = dataAccess.GetEntity(name);
	}
	#endregion

	#region 公共属性
	/// <summary>获取数据访问对应的实体元数据。</summary>
	public Metadata.IDataEntity Entity { get; }

	/// <summary>获取数据访问实体支持的驱动。</summary>
	public string Driver => this.Entity.Driver;

	/// <summary>获取一个值，指示是否为批量写操作。</summary>
	public bool IsMultiple { get; }

	/// <summary>获取或设置操作的受影响记录数。</summary>
	public int Count { get; set; }

	/// <summary>获取或设置操作的数据。</summary>
	public object Data { get; set; }

	/// <summary>获取或设置操作的数据模式（即更新或新增的数据形状结构）。</summary>
	public ISchema Schema { get; set; }

	/// <summary>获取写入操作的选项对象。</summary>
	IDataMutateOptions IDataMutateContextBase.Options => this.Options;

	/// <inheritdoc cref="IDataMutateContextBase.Returning"/>
	public Returning Returning { get; } = new([]);

	/// <summary>获取操作数据的元素类型。</summary>
	public virtual Type ModelType
	{
		get
		{
			var data = this.Data;

			if(data == null)
				return null;

			if(this.IsMultiple && (data is IEnumerable || Collections.Enumerable.IsAsyncEnumerable(data)))
				return Collections.Enumerable.IsAsyncEnumerable(data, out var elementType) ? elementType : Common.TypeExtension.GetElementType(data.GetType());

			return data.GetType();
		}
	}

	/// <summary>获取或设置当前写入操作的验证器。</summary>
	public IDataValidator Validator { get; init; }
	#endregion
}

internal static class DataContextUtility
{
	#region 静态方法
	public static Metadata.IDataEntity GetEntity(this IDataAccess accessor, string name)
	{
		if(accessor.Mapping.Entities.TryGetValue(name, out var entity))
			return entity;

		throw new DataException(string.Format(Properties.Resources.DataEntity_NotFound_Message, name));
	}

	public static Metadata.IDataCommand GetCommand(this IDataAccess accessor, string name)
	{
		if(accessor.Mapping.Commands.TryGetValue(name, out var command))
			return command;

		throw new DataException(string.Format(Properties.Resources.DataCommand_NotFound_Message, name));
	}
	#endregion
}
