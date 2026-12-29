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

namespace Zongsoft.Data;

public class DataAccessErrorEventArgs : DataAccessEventArgs<IDataAccessContextBase>
{
	#region 成员字段
	private Exception _exception;
	#endregion

	#region 构造函数
	public DataAccessErrorEventArgs(IDataAccessContextBase context, Exception exception) : base(context)
	{
		this.Exception = exception;
	}
	#endregion

	#region 公共属性
	public Exception Exception
	{
		get => _exception;
		set
		{
			_exception = value;

			if(value is DataConstraintException constraint && this.Context.DataAccess?.Mapping is { } mapping)
				constraint.Data[typeof(Mapping)] = mapping;

			if(value == null)
				this.ExceptionHandled = true;
		}
	}

	public bool ExceptionHandled { get; set; }
	#endregion
}
