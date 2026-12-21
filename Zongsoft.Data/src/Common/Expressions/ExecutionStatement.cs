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
using System.Collections.Generic;

namespace Zongsoft.Data.Common.Expressions;

public class ExecutionStatement(Metadata.IDataCommand command) : StatementBase
{
	public Metadata.IDataCommand Command { get; } = command;
	public bool IsProcedure => this.Command.Type == Metadata.DataCommandType.Procedure;

	// 构建器可以在添加声明参数前预置自己的参数。
	internal int ParameterOffset { get; set; }

	// 一次性参数序列在绑定后不能再次枚举，回填时需使用原始对象。
	internal ICollection<Parameter> Outputs { get; set; }

	internal string GetParameterName(string name)
	{
		if(!this.Command.Parameters.TryGetValue(name, out var parameter))
			return null;

		name = string.IsNullOrEmpty(parameter.Alias) ? parameter.Name : parameter.Alias;

		if(name != ParameterExpression.ANONYMOUS)
			return name;

		// 匿名占位符在加入语句时命名，按声明顺序取实际名称。
		var index = this.ParameterOffset + this.Command.Parameters.IndexOf(parameter);
		return (uint)index < (uint)this.Parameters.Count ? this.Parameters[index].Name : null;
	}
}
