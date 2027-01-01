using System;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Data.Metadata;

namespace Zongsoft.Data.Tests;

internal static class ImportFailure
{
	public static async Task VerifyAsync(DataAccessor accessor, DataType type, bool failRead, bool direct)
	{
		var entity = new DataEntity(null, $"Import{Guid.NewGuid():N}") { Alias = "Log" };
		entity.Properties.Simplex(nameof(Row.UserId), type, false);
		accessor.Mapping.Entities.Add(entity);

		try
		{
			var input = new Input(failRead);
			using var context = new DataImportContext(accessor, entity.Name, input, [nameof(Row.UserId)]);
			await using var session = context.Session;
			var cancellation = TestContext.Current.CancellationToken;
			var error = await Assert.ThrowsAsync<AggregateException>(() => direct ?
				context.Source.Driver.Importer.ImportAsync(context, cancellation).AsTask() :
				context.Provider.ImportAsync(context, cancellation).AsTask());

			Assert.Equal(2, error.InnerExceptions.Count);
			Assert.Same(input.Failure, error.InnerExceptions[0]);
			Assert.Same(input.Cleanup, error.InnerExceptions[1]);
			Assert.Equal(1, input.Disposals);
			Assert.Equal(0, context.Count);
		}
		finally { accessor.Mapping.Entities.Remove(entity.QualifiedName); }
	}

	// 测试数据源在创建连接时抛出 NotSupportedException，借用失败时不得先消费输入。
	public static async Task VerifyIndependentLeaseAsync(DataAccessor accessor, bool direct)
	{
		var entity = new DataEntity(null, $"Import{Guid.NewGuid():N}");
		entity.Properties.Simplex(nameof(Row.UserId), DataType.Int32, false);
		accessor.Mapping.Entities.Add(entity);

		try
		{
			await using var root = new Transaction();
			Assert.Throws<NotSupportedException>(() => new DataImportContext(accessor, entity.Name, Rows(), [nameof(Row.UserId)]));
			Assert.False(root.Context.IsEnlisted);

			using var context = new DataImportContext(accessor, entity.Name, Rows(), [nameof(Row.UserId)], DataImportOptions.SuppressTransaction().Build());
			await using var session = context.Session;
			Assert.False(session.InTransaction);
			Assert.False(root.Context.IsEnlisted);
			var cancellation = TestContext.Current.CancellationToken;
			await Assert.ThrowsAsync<NotSupportedException>(() => direct ?
				context.Source.Driver.Importer.ImportAsync(context, cancellation).AsTask() :
				context.Provider.ImportAsync(context, cancellation).AsTask());

			Assert.False(root.Context.IsCompletionRequested);
			Assert.Equal(0, context.Count);
			await root.RollbackAsync();

			async IAsyncEnumerable<Row> Rows()
			{
				await root.RollbackAsync();
				yield break;
			}
		}
		finally { accessor.Mapping.Entities.Remove(entity.QualifiedName); }
	}

	private sealed class Row(Exception failure)
	{
		public int UserId { get => throw failure; set { } }
	}

	private sealed class Input(bool failRead) : IAsyncEnumerable<Row>, IAsyncEnumerator<Row>
	{
		private int _index;

		public Exception Failure { get; } = new ApplicationException();
		public Exception Cleanup { get; } = new InvalidOperationException();
		public int Disposals { get; private set; }
		public Row Current => new(this.Failure);
		public IAsyncEnumerator<Row> GetAsyncEnumerator(CancellationToken cancellationToken = default) => this;

		public ValueTask<bool> MoveNextAsync() => failRead ? ValueTask.FromException<bool>(this.Failure) : ValueTask.FromResult(++_index == 1);

		public ValueTask DisposeAsync()
		{
			this.Disposals++;
			return ValueTask.FromException(this.Cleanup);
		}
	}
}
