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
using System.Data.Common;
using System.Collections.Generic;

namespace Zongsoft.Data;

/// <summary>关联一次命令执行的拦截回调。命令、读取器及其连接和事务由数据引擎管理。</summary>
public abstract class DataInterceptionContext
{
	#region 成员字段
	private Collections.Parameters _parameters;
	#endregion

	#region 构造函数
	/// <summary>为本次命令创建拦截上下文，按全局、访问器的顺序取得拦截器快照。</summary>
	/// <param name="context">命令所属的数据访问操作。</param>
	/// <param name="driver">执行命令的驱动名称。</param>
	/// <param name="command">由引擎管理的命令。</param>
	/// <param name="interceptors">全局拦截器集合。</param>
	protected DataInterceptionContext(IDataAccessContextBase context, string driver, DbCommand command, DataInterceptorCollection interceptors)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(command);
		ArgumentNullException.ThrowIfNull(interceptors);

		this.Context = context;
		this.Driver = driver;
		this.Command = command;
		this.Interceptors = DataInterceptorCollection.Combine(interceptors, context.DataAccess.Interceptors);
	}
	#endregion

	#region 公共属性
	/// <summary>获取所属的数据访问操作，同一操作的多个命令共享该实例。</summary>
	public IDataAccessContextBase Context { get; }

	/// <summary>获取实际执行命令的驱动名。</summary>
	public string Driver { get; }

	/// <summary>获取当前命令。仅在执行前修改，并保持读写特性、绑定关系和结果结构。</summary>
	public DbCommand Command { get; }

	/// <summary>获取结果集回调期间的读取器，其他阶段为空。</summary>
	public DbDataReader Reader { get; protected set; }

	/// <summary>获取错误通知所报告的异常。</summary>
	public Exception Exception { get; protected set; }

	/// <summary>获取当前阶段的统计快照。</summary>
	public abstract DataInterceptionStatistics Statistics { get; }

	/// <summary>获取本命令各阶段共享的自定义参数集。</summary>
	public Collections.Parameters Parameters => _parameters ??= new();
	#endregion

	#region 保护属性
	/// <summary>获取本次命令使用的拦截器快照，按实例引用去重。</summary>
	protected IReadOnlyList<IDataInterceptor> Interceptors { get; }
	#endregion

	#region 公共方法
	/// <summary>在 <see cref="IDataInterceptor.OnExecutingAsync"/> 中登记同步回调，按登记顺序检查交给驱动的最终命令及输入值。回调不得再修改命令。</summary>
	/// <param name="callback">命令就绪后执行的回调。</param>
	/// <exception cref="ArgumentNullException"><paramref name="callback"/> 为空。</exception>
	/// <exception cref="InvalidOperationException">已离开执行前的登记阶段。</exception>
	public abstract void OnReady(Action<DataInterceptionContext> callback);
	#endregion
}
