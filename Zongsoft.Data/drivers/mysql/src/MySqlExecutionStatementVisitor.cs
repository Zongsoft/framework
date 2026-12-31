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

using Zongsoft.Data.Common;
using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.MySql;

public class MySqlExecutionStatementVisitor : ExecutionStatementVisitor
{
	#region 单例字段
	public static readonly MySqlExecutionStatementVisitor Instance = new();
	#endregion

	#region 构造函数
	private MySqlExecutionStatementVisitor() { }
	#endregion

	#region 重写方法
	protected override void OnVisit(ExpressionVisitorContext context, ExecutionStatement statement)
	{
		if(statement.Command.Type == Metadata.DataCommandType.Procedure)
		{
			base.OnVisit(context, statement);
			return;
		}

		var script = statement.Command.Scriptor.GetScript(context.Dialect.Name);
		MySqlProberFeature.ValidateParameters(script);
		context.Output.AppendLine(script);
	}
	#endregion
}
