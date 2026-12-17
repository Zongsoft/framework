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
using System.Collections;
using System.Collections.Generic;

using Zongsoft.Data.Common;

namespace Zongsoft.Data;

/// <summary>表示数据访问上下文的接口。</summary>
public interface IDataAccessContext : IDataAccessContextBase
{
	#region 公共属性
	/// <summary>获取当前上下文对应的数据源。</summary>
	IDataSource Source { get; }

	/// <summary>获取数据提供程序。</summary>
	IDataProvider Provider { get; }

	/// <summary>获取当前上下文关联的数据会话。</summary>
	DataSession Session { get; }
	#endregion
}

/// <summary>表示数据写入操作上下文的接口。</summary>
public interface IDataMutateContext : IDataAccessContext, IDataMutateContextBase { }

public class DataExistContext : DataExistContextBase, IDataAccessContext, Common.Expressions.IAliasable
{
	#region 构造函数
	public DataExistContext(DataAccess dataAccess, string name, ICondition criteria, IDataExistsOptions options = null) : base(dataAccess, name, criteria, options)
	{
		this.Aliaser = new Common.Expressions.Aliaser();
		this.Provider = dataAccess.Provider;
		this.Session = DataAccessContextUtility.GetSession(this);
		this.Validator = DataEnvironment.Validators.GetValidator(this);
	}
	#endregion

	#region 公共属性
	public Common.Expressions.Aliaser Aliaser { get; }
	public IDataSource Source => this.Session.Source;
	public IDataProvider Provider { get; }
	public DataSession Session { get; }
	#endregion

	#region 重写方法
	public override TFeature GetFeature<TFeature>()
	{
		if(typeof(TFeature).IsAssignableTo(typeof(IDataRecordGetter)))
			return (TFeature)this.Source.Driver.Getter;
		if(typeof(TFeature).IsAssignableTo(typeof(IDataParameterSetter)))
			return (TFeature)this.Source.Driver.Setter;

		return default;
	}
	#endregion
}

public class DataExecuteContext : DataExecuteContextBase, IDataAccessContext, Common.Expressions.IAliasable
{
	#region 构造函数
	/// <summary>创建命令执行上下文。严格绑定时只枚举一次输入序列，以便使用同一组参数回填输出。</summary>
	/// <param name="dataAccess">执行命令的数据访问器。</param>
	/// <param name="name">命令的限定名称。</param>
	/// <param name="isScalar">指示命令是否返回标量。</param>
	/// <param name="resultType">命令的结果类型。</param>
	/// <param name="parameters">调用方提供的命令参数。</param>
	/// <param name="options">执行选项，省略时使用默认选项。</param>
	public DataExecuteContext(DataAccess dataAccess, string name, bool isScalar, Type resultType, IEnumerable<Parameter> parameters, IDataExecuteOptions options = null) :
		base(dataAccess, name, isScalar, resultType, options?.Strict == true ? parameters?.ToArray() : parameters, options)
	{
		this.Aliaser = new Common.Expressions.Aliaser();
		this.Provider = dataAccess.Provider;
		this.Session = DataAccessContextUtility.GetSession(this);
	}
	#endregion

	#region 公共属性
	public Common.Expressions.Aliaser Aliaser { get; }
	public IDataSource Source => this.Session.Source;
	public IDataProvider Provider { get; }
	public DataSession Session { get; }
	#endregion

	#region 重写方法
	public override TFeature GetFeature<TFeature>()
	{
		if(typeof(TFeature).IsAssignableTo(typeof(IDataRecordGetter)))
			return (TFeature)this.Source.Driver.Getter;
		if(typeof(TFeature).IsAssignableTo(typeof(IDataParameterSetter)))
			return (TFeature)this.Source.Driver.Setter;

		return default;
	}
	#endregion
}

public class DataAggregateContext : DataAggregateContextBase, IDataAccessContext, Common.Expressions.IAliasable
{
	#region 构造函数
	public DataAggregateContext(DataAccess dataAccess, string name, DataAggregate aggregate, ICondition criteria, IDataAggregateOptions options = null) : base(dataAccess, name, aggregate, criteria, options)
	{
		this.Aliaser = new Common.Expressions.Aliaser();
		this.Provider = dataAccess.Provider;
		this.Session = DataAccessContextUtility.GetSession(this);
		this.Validator = DataEnvironment.Validators.GetValidator(this);
	}
	#endregion

	#region 公共属性
	public Common.Expressions.Aliaser Aliaser { get; }
	public IDataSource Source => this.Session.Source;
	public IDataProvider Provider { get; }
	public DataSession Session { get; }
	#endregion

	#region 重写方法
	public override TFeature GetFeature<TFeature>()
	{
		if(typeof(TFeature).IsAssignableTo(typeof(IDataRecordGetter)))
			return (TFeature)this.Source.Driver.Getter;
		if(typeof(TFeature).IsAssignableTo(typeof(IDataParameterSetter)))
			return (TFeature)this.Source.Driver.Setter;

		return default;
	}
	#endregion
}

public class DataImportContext : DataImportContextBase, IDataAccessContext
{
	#region 构造函数
	public DataImportContext(DataAccess dataAccess, string name, object data, IEnumerable<string> members, IDataImportOptions options = null) : base(dataAccess, name, data, members, options)
	{
		this.Provider = dataAccess.Provider;
		this.Session = DataAccessContextUtility.GetSession(this);
	}
	#endregion

	#region 公共属性
	public IDataSource Source => this.Session.Source;
	public IDataProvider Provider { get; }
	public DataSession Session { get; }
	#endregion

	#region 重写方法
	public override TFeature GetFeature<TFeature>()
	{
		if(typeof(TFeature).IsAssignableTo(typeof(IDataRecordGetter)))
			return (TFeature)this.Source.Driver.Getter;
		if(typeof(TFeature).IsAssignableTo(typeof(IDataParameterSetter)))
			return (TFeature)this.Source.Driver.Setter;

		return default;
	}
	#endregion
}

public class DataDeleteContext : DataDeleteContextBase, IDataMutateContext, Common.Expressions.IAliasable
{
	#region 构造函数
	public DataDeleteContext(DataAccess dataAccess, string name, ICondition criteria, ISchema schema, IDataDeleteOptions options = null) : base(dataAccess, name, criteria, schema, options)
	{
		this.Aliaser = new Common.Expressions.Aliaser();
		this.Provider = dataAccess.Provider;
		this.Session = DataAccessContextUtility.GetSession(this);
		this.Validator = DataEnvironment.Validators.GetValidator(this);
	}
	#endregion

	#region 公共属性
	public Common.Expressions.Aliaser Aliaser { get; }
	public IDataSource Source => this.Session.Source;
	public IDataProvider Provider { get; }
	public new Schema Schema => (Schema)base.Schema;
	public DataSession Session { get; }
	#endregion

	#region 重写方法
	public override TFeature GetFeature<TFeature>()
	{
		if(typeof(TFeature).IsAssignableTo(typeof(IDataRecordGetter)))
			return (TFeature)this.Source.Driver.Getter;
		if(typeof(TFeature).IsAssignableTo(typeof(IDataParameterSetter)))
			return (TFeature)this.Source.Driver.Setter;

		return default;
	}
	#endregion
}

public class DataInsertContext : DataInsertContextBase, IDataMutateContext, Common.Expressions.IAliasable
{
	#region 构造函数
	public DataInsertContext(DataAccess dataAccess, string name, bool isMultiple, object data, ISchema schema, IDataInsertOptions options = null) : base(dataAccess, name, isMultiple, data, schema, options)
	{
		this.Aliaser = new Common.Expressions.Aliaser();
		this.Provider = dataAccess.Provider;
		this.Session = DataAccessContextUtility.GetSession(this);
		this.Validator = DataEnvironment.Validators.GetValidator(this);
	}
	#endregion

	#region 公共属性
	public Common.Expressions.Aliaser Aliaser { get; }
	public IDataSource Source => this.Session.Source;
	public IDataProvider Provider { get; }
	public new Schema Schema => (Schema)base.Schema;
	public DataSession Session { get; }
	#endregion

	#region 重写方法
	public override TFeature GetFeature<TFeature>()
	{
		if(typeof(TFeature).IsAssignableTo(typeof(IDataRecordGetter)))
			return (TFeature)this.Source.Driver.Getter;
		if(typeof(TFeature).IsAssignableTo(typeof(IDataParameterSetter)))
			return (TFeature)this.Source.Driver.Setter;

		return default;
	}
	#endregion
}

public class DataUpdateContext : DataUpdateContextBase, IDataMutateContext, Common.Expressions.IAliasable
{
	#region 构造函数
	public DataUpdateContext(DataAccess dataAccess, string name, object data, ICondition criteria, ISchema schema, IDataUpdateOptions options = null) : base(dataAccess, name, data, criteria, schema, options)
	{
		this.Aliaser = new Common.Expressions.Aliaser();
		this.Provider = dataAccess.Provider;
		this.Session = DataAccessContextUtility.GetSession(this);
		this.Validator = DataEnvironment.Validators.GetValidator(this);
	}
	#endregion

	#region 公共属性
	public Common.Expressions.Aliaser Aliaser { get; }
	public IDataSource Source => this.Session.Source;
	public IDataProvider Provider { get; }
	public new Schema Schema => (Schema)base.Schema;
	public DataSession Session { get; }
	#endregion

	#region 重写方法
	public override TFeature GetFeature<TFeature>()
	{
		if(typeof(TFeature).IsAssignableTo(typeof(IDataRecordGetter)))
			return (TFeature)this.Source.Driver.Getter;
		if(typeof(TFeature).IsAssignableTo(typeof(IDataParameterSetter)))
			return (TFeature)this.Source.Driver.Setter;

		return default;
	}
	#endregion
}

public class DataUpsertContext : DataUpsertContextBase, IDataMutateContext, Common.Expressions.IAliasable
{
	#region 构造函数
	public DataUpsertContext(DataAccess dataAccess, string name, bool isMultiple, object data, ISchema schema, IDataUpsertOptions options = null) : base(dataAccess, name, isMultiple, data, schema, options)
	{
		this.Aliaser = new Common.Expressions.Aliaser();
		this.Provider = dataAccess.Provider;
		this.Session = DataAccessContextUtility.GetSession(this);
		this.Validator = DataEnvironment.Validators.GetValidator(this);
	}
	#endregion

	#region 公共属性
	public Common.Expressions.Aliaser Aliaser { get; }
	public IDataSource Source => this.Session.Source;
	public IDataProvider Provider { get; }
	public new Schema Schema => (Schema)base.Schema;
	public DataSession Session { get; }
	#endregion

	#region 重写方法
	public override TFeature GetFeature<TFeature>()
	{
		if(typeof(TFeature).IsAssignableTo(typeof(IDataRecordGetter)))
			return (TFeature)this.Source.Driver.Getter;
		if(typeof(TFeature).IsAssignableTo(typeof(IDataParameterSetter)))
			return (TFeature)this.Source.Driver.Setter;

		return default;
	}
	#endregion
}

public class DataSelectContext : DataSelectContextBase, IDataAccessContext, Common.Expressions.IAliasable
{
	#region 构造函数
	public DataSelectContext(DataAccess dataAccess, string name, Type entityType, Grouping grouping, ICondition criteria, ISchema schema, Paging paging, Sorting[] sortings, IDataSelectOptions options = null) : base(dataAccess, name, entityType, grouping, criteria, schema, paging, sortings, options)
	{
		this.Aliaser = new Common.Expressions.Aliaser();
		this.Provider = dataAccess.Provider;
		this.Session = DataAccessContextUtility.GetSession(this);
		this.Validator = DataEnvironment.Validators.GetValidator(this);
	}
	#endregion

	#region 公共属性
	public Common.Expressions.Aliaser Aliaser { get; }
	public IDataSource Source => this.Session.Source;
	public IDataProvider Provider { get; }
	public new Schema Schema => (Schema)base.Schema;
	public DataSession Session { get; }
	#endregion

	#region 重写方法
	public override TFeature GetFeature<TFeature>()
	{
		if(typeof(TFeature).IsAssignableTo(typeof(IDataRecordGetter)))
			return (TFeature)this.Source.Driver.Getter;
		if(typeof(TFeature).IsAssignableTo(typeof(IDataParameterSetter)))
			return (TFeature)this.Source.Driver.Setter;

		return default;
	}
	#endregion
}

internal static class DataAccessContextUtility
{
	#region 公共方法
	/// <summary>为当前操作取得会话。活动事务中的所有操作必须与首次选定的数据源兼容。</summary>
	/// <param name="context">当前数据访问上下文。</param>
	/// <returns>返回新建的会话或根事务已登记的会话。</returns>
	/// <exception cref="DataException">当前操作无法使用事务已选定的数据源。</exception>
	public static DataSession GetSession(IDataAccessContext context)
	{
		const string KEY = "Zongsoft.Data:DataSession";
		var multiplexer = context.Provider.Multiplexer;
		var ambient = TransactionContext.Current?.Root;

		if(ambient == null || ambient.Status != Transactions.TransactionStatus.Active)
			return new DataSession(multiplexer.GetSource(context));

		//构造会话时即登记事务回调，必须避免并发工厂重复登记。
		lock(ambient.Parameters)
		{
			if(ambient.Parameters[KEY] is not DataSession session)
			{
				session = new DataSession(multiplexer.GetSource(context), ambient);
				ambient.Parameters[KEY] = session;
				return session;
			}

			if(!DataProvider.CanUse(multiplexer, context, session.Source))
				throw new DataException(Properties.Resources.DataProvider_SourceNotMatched_Message);

			return session;
		}
	}
	#endregion
}
