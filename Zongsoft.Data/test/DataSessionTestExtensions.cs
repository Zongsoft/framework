using System.Threading;
using System.Threading.Tasks;
using System.Runtime.CompilerServices;

using Zongsoft.Data.Common;

namespace Zongsoft.Data;

internal static class DataSessionTestExtensions
{
	internal static DataSession GetSession(this Transaction transaction)
	{
		Assert.True(GetSessions(null).TryGetValue(transaction.Context.Root, out var slot));
		return Assert.IsType<DataSession>(slot.Value);
	}

	[UnsafeAccessor(UnsafeAccessorKind.StaticField, Name = "_sessions")]
	private static extern ref ConditionalWeakTable<TransactionContext, StrongBox<DataSession>> GetSessions(DataSession session);

	// 驱动测试直接借用会话连接，验证原生命令与事务的交互，不向驱动程序集开放引擎内部成员。
	internal static ValueTask<DataSession.ConnectionLease> AcquireLeaseAsync(this DataSession session, bool transactionSuppressed = false, CancellationToken cancellation = default) =>
		AcquireAsync(session, null, transactionSuppressed, cancellation);

	[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "AcquireLeaseAsync")]
	private static extern ValueTask<DataSession.ConnectionLease> AcquireAsync(DataSession session, IDataAccessContext owner, bool transactionSuppressed, CancellationToken cancellation);
}
