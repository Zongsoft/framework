using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace Zongsoft.Data;

internal static class Global
{
	public static bool IsTestingEnabled
	{
		get
		{
			var value = Environment.GetEnvironmentVariable("ZONGSOFT_DATA_TESTS");
			return System.Diagnostics.Debugger.IsAttached || value == "1" ||
				string.Equals(value, "yes", StringComparison.OrdinalIgnoreCase) ||
				string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
		}
	}

	public static ValueTask<T[]> ToArrayAsync<T>(IAsyncEnumerable<T> source, CancellationToken cancellation = default) =>
		AsyncEnumerable.ToArrayAsync(source, cancellation);
}
