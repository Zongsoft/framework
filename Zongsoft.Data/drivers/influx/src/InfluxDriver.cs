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
using System.Threading;
using System.Data.Common;
using System.Threading.Tasks;

using Zongsoft.Data.Common;
using Zongsoft.Data.Features;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Influx;

public class InfluxDriver : DataDriverBase
{
	#region 公共常量
	/// <summary>驱动程序的标识：Influx。</summary>
	public const string NAME = "Influx";
	#endregion

	#region 单例字段
	public static readonly InfluxDriver Instance = new();
	#endregion

	#region 私有构造
	private InfluxDriver()
	{
		this.Features.Set<IProberFeature>(new InfluxProberFeature());
		this.Features.Set<ITransactionFeature>(new TransactionFeature(suppressed: true));
	}
	#endregion

	#region 公共属性
	public override string Name => NAME;
	public override IStatementBuilder Builder => InfluxStatementBuilder.Default;
	#endregion

	#region 公共方法
	public override ValueTask<Exception> OnErrorAsync(IDataAccessContext context, Exception exception, CancellationToken cancellation = default)
	{
		return new ValueTask<Exception>(exception);
	}

	public override DbCommand CreateCommand() => new Common.InfluxCommand();
	public override DbCommand CreateCommand(string text, CommandType commandType = CommandType.Text) => new Common.InfluxCommand()
	{
		CommandText = text,
		CommandType = commandType,
	};

	/// <summary>根据指定的语句创建命令，插入命令保留构造数据点所需的字段和值。</summary>
	/// <param name="context">当前数据访问上下文。</param>
	/// <param name="statement">待执行的数据语句。</param>
	/// <returns>返回生成的 InfluxDB 命令。</returns>
	public override DbCommand CreateCommand(IDataAccessContextBase context, IStatementBase statement)
	{
		var command = (Common.InfluxCommand)base.CreateCommand(context, statement);
		command.Insertion = statement as InsertStatement;
		return command;
	}

	public override DbConnection CreateConnection(string connectionString = null) =>
		new Common.InfluxConnection(Configuration.InfluxConnectionSettingsDriver.Instance.GetSettings(connectionString).GetOptions().ConnectionString);
	public override DbConnectionStringBuilder CreateConnectionBuilder(string connectionString = null) =>
		Configuration.InfluxConnectionSettingsDriver.Instance.GetSettings(connectionString).GetOptions();
	#endregion

	#region 保护方法
	protected override IDataImporter CreateImporter() => new InfluxImporter();
	protected override ExpressionVisitorBase CreateVisitor() => new InfluxExpressionVisitor();
	protected override IStatementSlotEvaluator CreateSlotter() => InfluxStatementSlotEvaluator.Instance;
	#endregion
}
