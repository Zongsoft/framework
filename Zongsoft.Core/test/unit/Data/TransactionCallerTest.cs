using System;
using System.Reflection;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.Extensions.DependencyInjection;

using Zongsoft.Components;
using Zongsoft.Data.Transactions;
using Zongsoft.Security.Privileges;

namespace Zongsoft.Data.Tests;

public class TransactionCallerTest
{
	[Theory]
	[InlineData("service-base", false)]
	[InlineData("service-base", true)]
	[InlineData("roles", false)]
	[InlineData("roles", true)]
	[InlineData("users", false)]
	[InlineData("users", true)]
	public async Task BatchOperation_EnumerationFails_PreservesOperationAndRollbackErrors(string target, bool rollbackFails)
	{
		using var services = new ServiceCollection().BuildServiceProvider();
		var accessor = DispatchProxy.Create<IDataAccessor, UnusedAccessor>();
		var service = new ServiceProbe(services);
		var operationFailure = new InvalidOperationException();
		var rollbackFailure = new ApplicationException();
		var enlistment = new EnlistmentProbe(rollbackFails ? rollbackFailure : null);
		var previous = Transaction.Current;
		Transaction transaction = null;

		var failure = await Record.ExceptionAsync(async () =>
		{
			var items = Enumerate();

			switch(target)
			{
				case "service-base":
					await service.UpdateManyAsync("key", items);
					break;
				case "roles":
					await new RoleServiceProbe(accessor).DeleteAsync(items);
					break;
				case "users":
					await new UserServiceProbe(accessor).DeleteAsync(items);
					break;
				default:
					throw new ArgumentOutOfRangeException(nameof(target));
			}
		});

		if(rollbackFails)
		{
			var aggregate = Assert.IsType<AggregateException>(failure);
			Assert.Collection(aggregate.InnerExceptions,
				error => Assert.Same(operationFailure, error),
				error => Assert.Same(rollbackFailure, error));
			Assert.Equal(TransactionStatus.Undetermined, transaction.Context.Status);
		}
		else
		{
			Assert.Same(operationFailure, failure);
			Assert.Equal(TransactionStatus.Aborted, transaction.Context.Status);
		}

		Assert.Same(previous, Transaction.Current);
		Assert.Equal(1, enlistment.Calls);
		Assert.Equal(TransactionStatus.Aborted, enlistment.Phase);

		IEnumerable<Identifier> Enumerate()
		{
			transaction = Assert.IsType<Transaction>(Transaction.Current);
			Assert.True(transaction.Context.Enlist(enlistment));

			//输入集合的枚举失败发生在事务范围内，无需访问真实数据库。
			if(operationFailure != null)
				throw operationFailure;

			yield break;
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task UpdateManyPreservesOperationAndInputCleanupFailures(bool asynchronous)
	{
		using var services = new ServiceCollection().BuildServiceProvider();
		using var cancellation = new CancellationTokenSource();
		var operation = new AggregateException(new ApplicationException());
		var cleanup = new InvalidOperationException();
		var service = new ServiceProbe(services, operation);
		var previous = Transaction.Current;
		Transaction transaction = null;
		var disposals = 0;

		var error = await Assert.ThrowsAsync<AggregateException>(() => asynchronous ?
			service.UpdateManyAsync("key", ReadAsync(), cancellation.Token).AsTask() :
			service.UpdateManyAsync("key", Read(), cancellation.Token).AsTask());

		Assert.Equal(new Exception[] { operation, cleanup }, error.InnerExceptions);
		Assert.Equal(1, disposals);
		Assert.Equal(TransactionStatus.Aborted, transaction.Context.Status);
		Assert.Same(previous, Transaction.Current);

		IEnumerable<object> Read()
		{
			transaction = Assert.IsType<Transaction>(Transaction.Current);

			try { yield return new object(); }
			finally
			{
				disposals++;
				throw cleanup;
			}
		}

		async IAsyncEnumerable<object> ReadAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token = default)
		{
			Assert.Equal(cancellation.Token, token);
			transaction = Assert.IsType<Transaction>(Transaction.Current);

			try { yield return new object(); }
			finally
			{
				await Task.Yield();
				disposals++;
				throw cleanup;
			}
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task UpdateManyPreservesCancellationRepeatedByInputDisposal(bool asynchronous)
	{
		using var services = new ServiceCollection().BuildServiceProvider();
		var cancellation = new OperationCanceledException(new CancellationToken(true));
		var service = new ServiceProbe(services, cancellation);
		var disposals = 0;
		Transaction transaction = null;

		var update = asynchronous ?
			service.UpdateManyAsync("key", ReadAsync(), CancellationToken.None).AsTask() :
			service.UpdateManyAsync("key", Read(), CancellationToken.None).AsTask();

		Assert.Same(cancellation, await Assert.ThrowsAnyAsync<OperationCanceledException>(() => update));
		Assert.True(update.IsCanceled);
		Assert.Equal(1, disposals);
		Assert.Equal(TransactionStatus.Aborted, transaction.Context.Status);

		IEnumerable<object> Read()
		{
			transaction = Transaction.Current;

			try { yield return new object(); }
			finally
			{
				disposals++;
				throw cancellation;
			}
		}

		async IAsyncEnumerable<object> ReadAsync()
		{
			transaction = Transaction.Current;

			try { yield return new object(); }
			finally
			{
				await Task.Yield();
				disposals++;
				throw cancellation;
			}
		}
	}

	public class UnusedAccessor : DispatchProxy
	{
		protected override object Invoke(MethodInfo targetMethod, object[] args) => throw new NotSupportedException();
	}

	private sealed class ServiceProbe(IServiceProvider services, Exception failure = null) : DataServiceBase<object>("Items", services)
	{
		protected override void OnModel(string key, IDataDictionary<object> dictionary, IDataMutateOptions options)
		{
			if(failure != null)
				throw failure;

			base.OnModel(key, dictionary, options);
		}
	}
	private sealed class RoleServiceProbe(IDataAccessor accessor) : RoleServiceBase<IRole>
	{
		protected override IDataAccessor Accessor => accessor;
	}

	private sealed class UserServiceProbe(IDataAccessor accessor) : UserServiceBase<IUser>
	{
		protected override IDataAccessor Accessor => accessor;
	}

	private sealed class EnlistmentProbe(Exception failure) : IEnlistment
	{
		public int Calls { get; private set; }
		public TransactionStatus Phase { get; private set; }

		public ValueTask<EnlistmentResult> CommitAsync() => this.FinishAsync(TransactionStatus.Committed);
		public ValueTask<EnlistmentResult> RollbackAsync() => this.FinishAsync(TransactionStatus.Aborted);

		private async ValueTask<EnlistmentResult> FinishAsync(TransactionStatus status)
		{
			this.Calls++;
			this.Phase = status;
			await Task.Yield();

			if(failure != null)
				throw failure;

			return new(status);
		}
	}
}
