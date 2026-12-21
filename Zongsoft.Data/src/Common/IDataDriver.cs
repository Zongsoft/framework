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
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

namespace Zongsoft.Data.Common;

/// <summary>表示数据驱动器的接口。</summary>
public interface IDataDriver
{
	#region 属性定义
	/// <summary>获取数据驱动程序的名称。</summary>
	string Name { get; }

	/// <summary>获取支持的功能特性集。</summary>
	FeatureCollection Features { get; }

	/// <summary>获取数据语句执行器。</summary>
	IDataExecutor Executor { get; }

	/// <summary>获取数据导入器。</summary>
	IDataImporter Importer { get; }

	/// <summary>获取数据记录读取器。</summary>
	IDataRecordGetter Getter { get; }

	/// <summary>获取数据参数设置器。</summary>
	IDataParameterSetter Setter { get; }

	/// <summary>获取数据语句绑定器。</summary>
	Expressions.IStatementBinder Binder { get; }

	/// <summary>获取数据语句构建器。</summary>
	Expressions.IStatementBuilder Builder { get; }

	/// <summary>获取数据语句插槽评估器。</summary>
	Expressions.IStatementSlotEvaluator Slotter { get; }
	#endregion

	#region 方法定义
	/// <summary>当发生一个错误的通知方法。</summary>
	/// <param name="context">发生异常的数据访问上下文。事务提交时没有单一操作上下文，此时为空。</param>
	/// <param name="exception">发生的异常对象。</param>
	/// <param name="cancellation">指定的异步取消标记。</param>
	/// <returns>返回转换后的异常，返回空可忽略操作异常。提交失败不能忽略，只接受以内层异常保留原错误的 <see cref="DataAccessException"/>。</returns>
	ValueTask<Exception> OnErrorAsync(IDataAccessContext context, Exception exception, CancellationToken cancellation = default);

	/// <summary>创建一个数据命令对象。</summary>
	/// <returns>返回创建的数据命令对象。</returns>
	DbCommand CreateCommand();

	/// <summary>创建一个数据命令对象。</summary>
	/// <param name="text">指定的命令文本。</param>
	/// <param name="commandType">指定的命令类型。</param>
	/// <returns>返回创建的数据命令对象。</returns>
	DbCommand CreateCommand(string text, CommandType commandType = CommandType.Text);

	/// <summary>创建一个数据命令对象。</summary>
	/// <param name="context">指定的数据访问上下文。</param>
	/// <param name="statement">指定的数据操作语句。</param>
	/// <returns>返回创建的数据命令对象。</returns>
	DbCommand CreateCommand(IDataAccessContextBase context, Expressions.IStatementBase statement);

	/// <summary>创建一个数据连接对象。</summary>
	/// <param name="connectionString">指定的连接字符串。</param>
	/// <returns>返回创建的数据连接对象，该连接对象的连接字符串为<paramref name="connectionString"/>参数值。</returns>
	DbConnection CreateConnection(string connectionString = null);

	/// <summary>创建一个数据连接构建器。</summary>
	/// <param name="connectionString">指定的连接字符串。</param>
	/// <returns>返回创建的数据连接构建器。</returns>
	DbConnectionStringBuilder CreateConnectionBuilder(string connectionString = null);
	#endregion
}
