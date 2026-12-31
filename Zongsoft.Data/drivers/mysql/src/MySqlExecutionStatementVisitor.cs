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
		if(statement.Command.Type == Metadata.DataCommandType.Text)
		{
			bool? positional = null;
			foreach(var parameter in statement.Command.Parameters)
			{
				var current = (string.IsNullOrEmpty(parameter.Alias) ? parameter.Name : parameter.Alias) == "?";
				if(positional.HasValue && positional.Value != current)
					throw new ArgumentException(Properties.Resources.ExecutionStatement_MixedParameters_Message, parameter.Name);

				positional = current;
			}
		}

		base.OnVisit(context, statement);
	}
	#endregion
}
