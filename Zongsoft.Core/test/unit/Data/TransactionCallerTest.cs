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
	[InlineData("data-access", false)]
	[InlineData("data-access", true)]
	[InlineData("data-service", false)]
	[InlineData("data-service", true)]
	[InlineData("service-base", false)]
	[InlineData("service-base", true)]
	[InlineData("roles", false)]
	[InlineData("roles", true)]
	[InlineData("users", false)]
	[InlineData("users", true)]
	public async Task BatchOperation_EnumerationFails_PreservesOperationAndRollbackErrors(string target, bool rollbackFails)
	{
		using var services = new ServiceCollection().BuildServiceProvider();
		var accessor = DispatchProxy.Create<IDataAccess, UnusedAccessor>();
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
				case "data-access":
					await DataAccessExtension.UpdateManyAsync(accessor, "Items", items);
					break;
				case "data-service":
					await DataServiceExtension.UpdateManyAsync(service, items);
					break;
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
		Assert.Equal(EnlistmentPhase.Rollback, enlistment.Phase);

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
	[InlineData("data-access", false)]
	[InlineData("data-access", true)]
	[InlineData("data-service", false)]
	[InlineData("data-service", true)]
	[InlineData("service-base", false)]
	[InlineData("service-base", true)]
	public async Task UpdateManyPreservesOperationAndInputCleanupFailures(string target, bool asynchronous)
	{
		using var services = new ServiceCollection().BuildServiceProvider();
		using var cancellation = new CancellationTokenSource();
		var operation = new AggregateException(new ApplicationException());
		var cleanup = new InvalidOperationException();
		var accessor = DispatchProxy.Create<IDataAccess, UnusedAccessor>();
		((UnusedAccessor)accessor).Failure = operation;
		var service = new ServiceProbe(services, operation);
		var previous = Transaction.Current;
		Transaction transaction = null;
		var disposals = 0;

		var error = await Assert.ThrowsAsync<AggregateException>(() => target switch
		{
			"data-access" => asynchronous ?
				accessor.UpdateManyAsync("Items", ReadAsync(), cancellation.Token).AsTask() :
				accessor.UpdateManyAsync("Items", Read(), cancellation.Token).AsTask(),
			"data-service" => asynchronous ?
				DataServiceExtension.UpdateManyAsync(service, ReadAsync(), cancellation.Token).AsTask() :
				DataServiceExtension.UpdateManyAsync(service, Read(), cancellation.Token).AsTask(),
			"service-base" => asynchronous ?
				service.UpdateManyAsync("key", ReadAsync(), cancellation.Token).AsTask() :
				service.UpdateManyAsync("key", Read(), cancellation.Token).AsTask(),
			_ => throw new ArgumentOutOfRangeException(nameof(target)),
		});

		Assert.Equal(new Exception[] { operation, cleanup }, error.InnerExceptions);
		Assert.Equal(1, disposals);
		Assert.Equal(TransactionStatus.Aborted, transaction.Context.Status);
		Assert.Same(error, transaction.Context.Completion.Exception);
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
		var accessor = DispatchProxy.Create<IDataAccess, UnusedAccessor>();
		var cancellation = new OperationCanceledException(new CancellationToken(true));
		((UnusedAccessor)accessor).Failure = cancellation;
		var disposals = 0;
		Transaction transaction = null;

		var update = asynchronous ?
			accessor.UpdateManyAsync("Items", ReadAsync(), CancellationToken.None).AsTask() :
			accessor.UpdateManyAsync("Items", Read(), CancellationToken.None).AsTask();

		Assert.Same(cancellation, await Assert.ThrowsAnyAsync<OperationCanceledException>(() => update));
		Assert.True(update.IsCanceled);
		Assert.Equal(1, disposals);
		Assert.Equal(TransactionStatus.Aborted, transaction.Context.Status);
		Assert.Same(cancellation, transaction.Context.Completion.Exception);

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
		public Exception Failure { get; set; }
		protected override object Invoke(MethodInfo targetMethod, object[] args) => throw this.Failure ?? new NotSupportedException();
	}

	private sealed class ServiceProbe(IServiceProvider services, Exception failure = null) : DataServiceBase<object>("Items", services)
	{
		protected override ValueTask AuthorizeAsync(DataServiceMethod method, IDataOptions options, CancellationToken cancellation) =>
			failure == null ? base.AuthorizeAsync(method, options, cancellation) : ValueTask.FromException(failure);

		protected override void OnModel(string key, IDataDictionary<object> dictionary, IDataMutateOptions options)
		{
			if(failure != null)
				throw failure;

			base.OnModel(key, dictionary, options);
		}
	}
	private sealed class RoleServiceProbe(IDataAccess accessor) : RoleServiceBase<IRole>
	{
		protected override IDataAccess Accessor => accessor;
	}

	private sealed class UserServiceProbe(IDataAccess accessor) : UserServiceBase<IUser>
	{
		protected override IDataAccess Accessor => accessor;
	}

	private sealed class EnlistmentProbe(Exception failure) : IEnlistment
	{
		public int Calls { get; private set; }
		public EnlistmentPhase Phase { get; private set; }

		public async ValueTask<EnlistmentResult> OnEnlistAsync(EnlistmentContext context, CancellationToken cancellation = default)
		{
			this.Calls++;
			this.Phase = context.Phase;
			Assert.False(cancellation.CanBeCanceled);
			await Task.Yield();

			if(failure != null)
				throw failure;

			return new(context.Phase, null);
		}
	}
}
