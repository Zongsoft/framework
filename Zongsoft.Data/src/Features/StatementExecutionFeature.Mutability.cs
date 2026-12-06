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
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Common.Expressions;

namespace Zongsoft.Data.Features;

public sealed partial class StatementExecutionFeature
{
	internal sealed class Mutability : IStatementExecutionFeature
	{
		public static readonly Mutability Delete = new(DataAccessMethod.Delete);
		public static readonly Mutability Update = new(DataAccessMethod.Update);
		public static readonly Mutability Upsert = new(DataAccessMethod.Upsert);

		private readonly DataAccessMethod _method;
		private Mutability(DataAccessMethod method) => _method = method;

		public ValueTask OnExecutingAsync(IDataAccessContext context, IReadOnlyList<IStatementBase> statements, CancellationToken cancellation = default)
		{
			foreach(var statement in statements)
			{
				IEnumerable<TableIdentifier> targets = statement switch
				{
					DeleteStatement deletion => deletion.Tables,
					UpdateStatement updation => updation.Tables,
					IMutateStatement mutation => [mutation.Table],
					_ => [],
				};

				foreach(var target in targets)
				{
					cancellation.ThrowIfCancellationRequested();
					if(target.Entity.Immutable)
						throw new DataException(string.Format(Properties.Resources.DataEntity_Immutable_Message, target.Entity.Name, _method));
				}
			}

			return ValueTask.CompletedTask;
		}

		public ValueTask OnExecutedAsync(IDataAccessContext context, IReadOnlyList<IStatementBase> statements, CancellationToken cancellation = default) => ValueTask.CompletedTask;
	}
}
