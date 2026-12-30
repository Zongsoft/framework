using System;
using System.Diagnostics;

namespace Zongsoft.Data.ClickHouse.Benchmarks;

internal static class AlternatingReads
{
	public static void Run()
	{
		var fields = new FieldReaderBenchmarks();
		fields.Setup();

		try
		{
			Console.WriteLine("Runtime,Case,Iteration,Strategy,Operations,Nanoseconds,Bytes");
			Measure("Int32", fields.Int32_PerCall, fields.Int32_CachedMode, fields.Int32_CachedDelegate);
			Measure("BoxOnRead", fields.BoxOnRead_PerCall, fields.BoxOnRead_CachedMode, fields.BoxOnRead_CachedDelegate);
			Measure("Count", fields.Count_PerCall, fields.Count_CachedMode, fields.Count_CachedDelegate);
			Measure("Nullable", fields.Nullable_PerCall, fields.Nullable_CachedMode, fields.Nullable_CachedDelegate);
			Measure("Null", fields.Null_PerCall, fields.Null_CachedMode, fields.Null_CachedDelegate);
			Measure("String", fields.String_PerCall, fields.String_CachedMode, fields.String_CachedDelegate);
			Measure("Array", fields.Array_PerCall, fields.Array_CachedMode, fields.Array_CachedDelegate);
			Measure("Report", fields.Report_PerCall, fields.Report_CachedMode, fields.Report_CachedDelegate, 32768);
		}
		finally
		{
			fields.Cleanup();
		}
	}

	private static void Measure<T>(string name, Func<T> perCall, Func<T> cachedMode, Func<T> cachedDelegate, int count = 262144)
	{
		const int WARMUP = 18;
		const int SAMPLES = 30;
		Func<T>[] readers = [perCall, cachedMode, cachedDelegate];
		string[] strategies = [nameof(GetterStrategies.PerCall), nameof(GetterStrategies.CachedMode), nameof(GetterStrategies.CachedDelegate)];
		var results = new (long Ticks, long Bytes)[SAMPLES, readers.Length];

		// 每六轮覆盖三种实现的全部执行顺序。记录数据后再统一输出。
		for(int iteration = 0; iteration < WARMUP + SAMPLES; iteration++)
		{
			for(int position = 0; position < readers.Length; position++)
			{
				int index = (iteration + (iteration % 2 == 0 ? position : -position) + 3) % 3;
				var read = readers[index];
				T last = default;
				long before = GC.GetAllocatedBytesForCurrentThread();
				long start = Stopwatch.GetTimestamp();

				for(int i = 0; i < count; i++)
					last = read();

				long ticks = Stopwatch.GetTimestamp() - start;
				long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
				GC.KeepAlive(last);

				if(iteration >= WARMUP)
					results[iteration - WARMUP, index] = (ticks, allocated);
			}
		}

		for(int i = 0; i < SAMPLES; i++)
		{
			for(int j = 0; j < readers.Length; j++)
			{
				var (ticks, bytes) = results[i, j];
				var ns = ticks * 1e9 / Stopwatch.Frequency / count;
				Console.WriteLine(FormattableString.Invariant($"{Environment.Version},{name},{i},{strategies[j]},{count},{ns:F4},{(double)bytes / count:F4}"));
			}
		}
	}
}
