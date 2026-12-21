using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;

using Zongsoft.Web;
using Zongsoft.Data;
using Zongsoft.Data.Transactions;

namespace Zongsoft.Plugins.Web.Tests;

public class TransactionTest
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task BulkDeleteCompletesOneTransaction(bool fail)
	{
		using var body = new MemoryStream("a,b"u8.ToArray());
		var context = new DefaultHttpContext();
		context.Request.ContentType = "text/plain";
		context.Request.Body = body;

		var controller = new DeleteController(fail)
		{
			ControllerContext = new ControllerContext { HttpContext = context },
		};

		var cancellation = TestContext.Current.CancellationToken;
		if(fail)
			await Assert.ThrowsAsync<InvalidOperationException>(() => controller.DeleteAsync(null, cancellation).AsTask());
		else
		{
			var result = await controller.DeleteAsync(null, cancellation);
			Assert.Equal("2", Assert.IsType<ContentResult>(result).Content);
		}

		Assert.Equal(["a", "b"], controller.Keys);
		Assert.Equal(fail ? TransactionStatus.Aborted : TransactionStatus.Committed, controller.Context.Completion.Status);
		Assert.Null(Transaction.Current);
	}

	private sealed class DeleteController(bool fail) : ServiceController<object, IDataService<object>>
	{
		public List<string> Keys { get; } = [];
		public TransactionContext Context { get; private set; }
		protected override bool CanDelete => true;

		protected override ValueTask<int> OnDeleteAsync(string key, IEnumerable<KeyValuePair<string, object>> parameters, CancellationToken cancellation = default)
		{
			this.Context ??= Transaction.Current.Context;
			Assert.Same(this.Context, Transaction.Current.Context);
			Assert.False(this.Context.IsCompletionRequested);
			this.Keys.Add(key);

			if(fail && this.Keys.Count == 2)
				throw new InvalidOperationException();

			return ValueTask.FromResult(1);
		}
	}
}
