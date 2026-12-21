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
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Zongsoft.Data.Transactions;

namespace Zongsoft.Data;

partial class TransactionContext
{
	private ValueTask ReportAsync(TransactionCompletion result, bool implicitRollback) => SuppressAsync(async () =>
	{
		try
		{
			var failures = result.Failures.Where(failure => implicitRollback || !failure.IsPrimary).ToArray();

			if(failures.Length == 0)
				return;

			var error = failures.Length == 1 ? failures[0].Exception : new AggregateException(failures.Select(failure => failure.Exception));
			var message = string.Format(Properties.Resources.Transaction_Failures_Message, result.Identifier, result.Status, failures.Length);
			var data = new
			{
				result.Identifier,
				RootIdentifier = this.Root.Identifier,
				result.RequestedPhase,
				result.EffectivePhase,
				result.Status,
				IsImplicit = implicitRollback,
				result.IsRollbackOnly,
				Participants = result.Enlistments.Select(item => new { item.Source, item.Phase, item.Status }).ToArray(),
				Failures = failures.Select(item => new { item.Kind, item.Source, item.Index }).ToArray(),
			};

			await Diagnostics.Logging.GetLogging("Zongsoft.Data.Transactions").ErrorAsync(message, error, data, CancellationToken.None).ConfigureAwait(false);
		}
		catch(Exception exception)
		{
			// 部分日志器可能已经写入，不重试分发，也不能递归调用 Logging。
			try { System.Diagnostics.Trace.TraceError("Transaction {0}: {1}", result.Identifier, exception.GetType().FullName); }
			catch { }
		}
	});
}
