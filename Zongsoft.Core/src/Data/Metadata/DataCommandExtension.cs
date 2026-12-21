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
using System.Collections.Generic;

namespace Zongsoft.Data.Metadata;

public static class DataCommandExtension
{
	#region 公共方法
	public static DataCommand Add(this DataCommandCollection commands, string qualifiedName, DataCommandType type = DataCommandType.Text) => Add(commands, qualifiedName, DataCommandMutability.None, type);
	public static DataCommand Add(this DataCommandCollection commands, string qualifiedName, DataCommandMutability mutability, DataCommandType type = DataCommandType.Text)
	{
		ArgumentNullException.ThrowIfNull(commands);
		(var name, var @namespace) = DataUtility.Qualify(qualifiedName);
		var command = new DataCommand(@namespace, name, mutability)
		{
			Type = type,
		};
		commands.Add(command);
		return command;
	}

	public static DataCommand Add(this DataCommandCollection commands, string qualifiedName, string alias, DataCommandType type = DataCommandType.Procedure) => Add(commands, qualifiedName, alias, DataCommandMutability.None, type);
	public static DataCommand Add(this DataCommandCollection commands, string qualifiedName, string alias, DataCommandMutability mutability, DataCommandType type = DataCommandType.Procedure)
	{
		ArgumentNullException.ThrowIfNull(commands);
		(var name, var @namespace) = DataUtility.Qualify(qualifiedName);
		var command = new DataCommand(@namespace, name, mutability, alias)
		{
			Type = type,
		};
		commands.Add(command);
		return command;
	}

	public static IDataCommand Script(this IDataCommand command, string driver, string script, params IEnumerable<IDataCommandParameter> parameters)
	{
		ArgumentNullException.ThrowIfNull(command);
		command.Scriptor?.SetScript(driver, script);
		ForEachParameter(command, parameters, static (target, parameter, _) => target.Parameters.Add(parameter));
		return command;
	}

	public static IDataCommand Parameter(this IDataCommand command, string name, DataType type, ParameterDirection direction = ParameterDirection.Input) => Parameter(command, name, type, 0, null, direction);
	public static IDataCommand Parameter(this IDataCommand command, string name, DataType type, object value, ParameterDirection direction = ParameterDirection.Input) => Parameter(command, name, type, 0, value, direction);
	public static IDataCommand Parameter(this IDataCommand command, string name, DataType type, int length, ParameterDirection direction = ParameterDirection.Input) => Parameter(command, name, type, length, null, direction);
	public static IDataCommand Parameter(this IDataCommand command, string name, DataType type, int length, object value, ParameterDirection direction = ParameterDirection.Input)
	{
		ArgumentNullException.ThrowIfNull(command);
		command.Parameters.Add(new DataCommandParameter(name, type, length, value, direction));
		return command;
	}
	#endregion

	#region 内部方法
	// 登记与核对均只遍历一次声明。自定义枚举器释放失败时仍保留先前的读取或处理异常。
	internal static int ForEachParameter(IDataCommand command, IEnumerable<IDataCommandParameter> parameters, Action<IDataCommand, IDataCommandParameter, int> action)
	{
		if(parameters == null)
			return 0;

		if(parameters is IDataCommandParameter[] array)
		{
			for(int i = 0; i < array.Length; i++)
				action(command, Require(array[i]), i);

			return array.Length;
		}

		var index = 0;
		var iterator = parameters.GetEnumerator();

		try
		{
			while(iterator.MoveNext())
				action(command, Require(iterator.Current), index++);
		}
		catch(Exception failure)
		{
			try
			{
				iterator.Dispose();
			}
			catch(Exception cleanup) when(!ReferenceEquals(failure, cleanup))
			{
				throw new AggregateException(failure, cleanup);
			}

			throw;
		}

		iterator.Dispose();
		return index;

		static IDataCommandParameter Require(IDataCommandParameter parameter) => parameter ?? throw new ArgumentException(null, nameof(parameters));
	}
	#endregion
}
