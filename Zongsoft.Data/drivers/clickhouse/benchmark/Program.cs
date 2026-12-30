using System;
using System.Data;
using System.Diagnostics;
using System.Linq;

using BenchmarkDotNet.Running;

namespace Zongsoft.Data.ClickHouse.Benchmarks;

internal static class Program
{
	public static int Main(string[] args)
	{
		if(args is ["--first", var strategy])
			return FirstRead(strategy);

		if(args is ["--alternate"])
		{
			AlternatingReads.Run();
			return 0;
		}

		var results = BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args).ToArray();
		return results.Length > 0 && results.All(result => !result.HasCriticalValidationErrors &&
			result.Reports.All(report => report.Success)) ? 0 : 1;
	}

	private static int FirstRead(string strategy)
	{
		var getter = strategy switch
		{
			nameof(GetterStrategies.PerCall) => GetterStrategies.PerCall,
			nameof(GetterStrategies.CachedMode) => GetterStrategies.CachedMode,
			nameof(GetterStrategies.CachedDelegate) => GetterStrategies.CachedDelegate,
			_ => throw new ArgumentException(null, nameof(strategy)),
		};

		using var table = new DataTable();
		table.Columns.Add("Id", typeof(object));
		table.Rows.Add(12345);
		using var reader = table.CreateDataReader();

		if(!reader.Read() || getter.GetValue<int>(reader, 0) != 12345)
			return 1;

		// 预热共享路径后，每个进程只测一次新的可空目标类型。
		_ = Stopwatch.GetTimestamp();
		var allocated = GC.GetAllocatedBytesForCurrentThread();
		var start = Stopwatch.GetTimestamp();
		var result = getter.GetValue<int?>(reader, 0);
		var end = Stopwatch.GetTimestamp();
		var bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
		Console.WriteLine(FormattableString.Invariant($"{Environment.Version},{strategy},{Stopwatch.GetElapsedTime(start, end).TotalMicroseconds},{bytes}"));
		return result == 12345 ? 0 : 1;
	}
}
