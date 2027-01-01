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

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Collections;

namespace Zongsoft.Data;

public static partial class DataAccessorExtension
{
	#region 递增方法
	public static ValueTask<long> IncreaseAsync<T>(this IDataAccessor accessor, string member, ICondition criteria, CancellationToken cancellation) => IncreaseAsync<T>(accessor, member, criteria, 1, null, cancellation);
	public static ValueTask<long> IncreaseAsync<T>(this IDataAccessor accessor, string member, ICondition criteria, DataUpdateOptions options = null, CancellationToken cancellation = default) => IncreaseAsync<T>(accessor, member, criteria, 1, options, cancellation);

	public static ValueTask<long> IncreaseAsync<T>(this IDataAccessor accessor, string member, ICondition criteria, int interval, CancellationToken cancellation) => IncreaseAsync<T>(accessor, member, criteria, interval, null, cancellation);
	public static ValueTask<long> IncreaseAsync<T>(this IDataAccessor accessor, string member, ICondition criteria, int interval, DataUpdateOptions options = null, CancellationToken cancellation = default) => IncreaseAsync(accessor, Model.Naming.Get<T>(), member, criteria, interval, options, cancellation);

	public static ValueTask<long> IncreaseAsync(this IDataAccessor accessor, string name, string member, ICondition criteria, CancellationToken cancellation) => IncreaseAsync(accessor, name, member, criteria, 1, null, cancellation);
	public static ValueTask<long> IncreaseAsync(this IDataAccessor accessor, string name, string member, ICondition criteria, DataUpdateOptions options = null, CancellationToken cancellation = default) => IncreaseAsync(accessor, name, member, criteria, 1, options, cancellation);

	public static ValueTask<long> IncreaseAsync(this IDataAccessor accessor, string name, string member, ICondition criteria, int interval, CancellationToken cancellation) => IncreaseAsync(accessor, name, member, criteria, interval, null, cancellation);
	public static async ValueTask<long> IncreaseAsync(this IDataAccessor accessor, string name, string member, ICondition criteria, int interval, DataUpdateOptions options = null, CancellationToken cancellation = default)
	{
		if(options == null)
			options = DataUpdateOptions.Return(ReturningKind.Newer, member);
		else
			options.Returning.Columns.Append(member, ReturningKind.Newer);

		var field = (interval > 0 ? Operand.Field(member) + interval : Operand.Field(member) - (-interval));

		if(await accessor.UpdateAsync(name, new Dictionary<string, object>([new KeyValuePair<string, object>(member, field)]), criteria, options, cancellation) > 0)
		{
			if(options.HasReturning(out var returning) && returning.Rows.Count > 0)
				return returning.Rows[0].TryGetValue(member, ReturningKind.Newer, out var value) ? Zongsoft.Common.Convert.ConvertValue<long>(value) : 0L;
			else
				return await accessor.SelectAsync<long>(name, criteria, member, cancellation).FirstOrDefault(cancellation);
		}

		return 0L;
	}
	#endregion

	#region 递减方法
	public static ValueTask<long> DecreaseAsync<T>(this IDataAccessor accessor, string member, ICondition criteria, CancellationToken cancellation) => IncreaseAsync<T>(accessor, member, criteria, -1, null, cancellation);
	public static ValueTask<long> DecreaseAsync<T>(this IDataAccessor accessor, string member, ICondition criteria, DataUpdateOptions options = null, CancellationToken cancellation = default) => IncreaseAsync<T>(accessor, member, criteria, -1, options, cancellation);

	public static ValueTask<long> DecreaseAsync<T>(this IDataAccessor accessor, string member, ICondition criteria, int interval, CancellationToken cancellation) => IncreaseAsync<T>(accessor, member, criteria, -interval, null, cancellation);
	public static ValueTask<long> DecreaseAsync<T>(this IDataAccessor accessor, string member, ICondition criteria, int interval, DataUpdateOptions options = null, CancellationToken cancellation = default) => IncreaseAsync<T>(accessor, member, criteria, -interval, options, cancellation);

	public static ValueTask<long> DecreaseAsync(this IDataAccessor accessor, string name, string member, ICondition criteria, CancellationToken cancellation) => IncreaseAsync(accessor, name, member, criteria, -1, null, cancellation);
	public static ValueTask<long> DecreaseAsync(this IDataAccessor accessor, string name, string member, ICondition criteria, DataUpdateOptions options = null, CancellationToken cancellation = default) => IncreaseAsync(accessor, name, member, criteria, -1, options, cancellation);

	public static ValueTask<long> DecreaseAsync(this IDataAccessor accessor, string name, string member, ICondition criteria, int interval, CancellationToken cancellation) => IncreaseAsync(accessor, name, member, criteria, -interval, null, cancellation);
	public static ValueTask<long> DecreaseAsync(this IDataAccessor accessor, string name, string member, ICondition criteria, int interval, DataUpdateOptions options = null, CancellationToken cancellation = default) => IncreaseAsync(accessor, name, member, criteria, -interval, options, cancellation);
	#endregion
}
