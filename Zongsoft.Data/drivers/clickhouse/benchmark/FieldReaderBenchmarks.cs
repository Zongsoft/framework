using System;
using System.Data;

using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;

using Zongsoft.Data.Common;

namespace Zongsoft.Data.ClickHouse.Benchmarks;

[MemoryDiagnoser]
[CategoriesColumn]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[MedianColumn]
public class FieldReaderBenchmarks
{
	#region 测试数据
	private readonly IDataRecordGetter _perCall = GetterStrategies.PerCall;
	private readonly IDataRecordGetter _cachedMode = GetterStrategies.CachedMode;
	private readonly IDataRecordGetter _cachedDelegate = GetterStrategies.CachedDelegate;
	private readonly DataTable _table = new();
	private IDataRecord _record;

	[GlobalSetup]
	public void Setup()
	{
		// object 列复用已装箱的值，Int32 列在 GetValue 时重新装箱。
		_table.Columns.Add("Id", typeof(object));
		_table.Columns.Add("TypedId", typeof(int));
		_table.Columns.Add("Count", typeof(object));
		_table.Columns.Add("Missing", typeof(object));
		_table.Columns.Add("City", typeof(string));
		_table.Columns.Add("Tags", typeof(string[]));
		_table.Columns.Add("Revenue", typeof(object));
		_table.Columns.Add("Active", typeof(object));
		_table.Rows.Add(12345, 12345, 123456UL, DBNull.Value, "LA", new[] { "A", "B" }, 987.25m, true);

		var reader = _table.CreateDataReader();
		_record = reader;
		if(!reader.Read())
			throw new InvalidOperationException();

		foreach(var getter in new[] { _perCall, _cachedMode, _cachedDelegate })
		{
			if(getter.GetValue<int>(_record, 0) != 12345 || getter.GetValue<int>(_record, 1) != 12345 ||
				getter.GetValue<long>(_record, 2) != 123456 || getter.GetValue<int?>(_record, 0) != 12345 ||
				getter.GetValue<int?>(_record, 3) != null || getter.GetValue<string>(_record, 4) != "LA" ||
				getter.GetValue<string[]>(_record, 5) is not ["A", "B"] || this.ReadReport(getter) != 149138)
				throw new InvalidOperationException(getter.GetType().Name);
		}
	}

	[GlobalCleanup]
	public void Cleanup()
	{
		((IDisposable)_record).Dispose();
		_table.Dispose();
	}

	private long ReadReport(IDataRecordGetter getter) =>
		getter.GetValue<int>(_record, 0) +
		getter.GetValue<int?>(_record, 0).GetValueOrDefault() +
		getter.GetValue<long>(_record, 2) +
		getter.GetValue<int?>(_record, 3).GetValueOrDefault() +
		getter.GetValue<string>(_record, 4).Length +
		getter.GetValue<string[]>(_record, 5).Length +
		(long)getter.GetValue<decimal>(_record, 6) +
		(getter.GetValue<bool>(_record, 7) ? 1 : 0);
	#endregion

	#region 字段读取
	[Benchmark(Baseline = true), BenchmarkCategory("Int32")]
	public int Int32_PerCall() => _perCall.GetValue<int>(_record, 0);

	[Benchmark, BenchmarkCategory("Int32")]
	public int Int32_CachedMode() => _cachedMode.GetValue<int>(_record, 0);

	[Benchmark, BenchmarkCategory("Int32")]
	public int Int32_CachedDelegate() => _cachedDelegate.GetValue<int>(_record, 0);

	[Benchmark(Baseline = true), BenchmarkCategory("BoxOnRead")]
	public int BoxOnRead_PerCall() => _perCall.GetValue<int>(_record, 1);

	[Benchmark, BenchmarkCategory("BoxOnRead")]
	public int BoxOnRead_CachedMode() => _cachedMode.GetValue<int>(_record, 1);

	[Benchmark, BenchmarkCategory("BoxOnRead")]
	public int BoxOnRead_CachedDelegate() => _cachedDelegate.GetValue<int>(_record, 1);

	[Benchmark(Baseline = true), BenchmarkCategory("Count")]
	public long Count_PerCall() => _perCall.GetValue<long>(_record, 2);

	[Benchmark, BenchmarkCategory("Count")]
	public long Count_CachedMode() => _cachedMode.GetValue<long>(_record, 2);

	[Benchmark, BenchmarkCategory("Count")]
	public long Count_CachedDelegate() => _cachedDelegate.GetValue<long>(_record, 2);

	[Benchmark(Baseline = true), BenchmarkCategory("Nullable")]
	public int? Nullable_PerCall() => _perCall.GetValue<int?>(_record, 0);

	[Benchmark, BenchmarkCategory("Nullable")]
	public int? Nullable_CachedMode() => _cachedMode.GetValue<int?>(_record, 0);

	[Benchmark, BenchmarkCategory("Nullable")]
	public int? Nullable_CachedDelegate() => _cachedDelegate.GetValue<int?>(_record, 0);

	[Benchmark(Baseline = true), BenchmarkCategory("Null")]
	public int? Null_PerCall() => _perCall.GetValue<int?>(_record, 3);

	[Benchmark, BenchmarkCategory("Null")]
	public int? Null_CachedMode() => _cachedMode.GetValue<int?>(_record, 3);

	[Benchmark, BenchmarkCategory("Null")]
	public int? Null_CachedDelegate() => _cachedDelegate.GetValue<int?>(_record, 3);

	[Benchmark(Baseline = true), BenchmarkCategory("String")]
	public string String_PerCall() => _perCall.GetValue<string>(_record, 4);

	[Benchmark, BenchmarkCategory("String")]
	public string String_CachedMode() => _cachedMode.GetValue<string>(_record, 4);

	[Benchmark, BenchmarkCategory("String")]
	public string String_CachedDelegate() => _cachedDelegate.GetValue<string>(_record, 4);

	[Benchmark(Baseline = true), BenchmarkCategory("Array")]
	public string[] Array_PerCall() => _perCall.GetValue<string[]>(_record, 5);

	[Benchmark, BenchmarkCategory("Array")]
	public string[] Array_CachedMode() => _cachedMode.GetValue<string[]>(_record, 5);

	[Benchmark, BenchmarkCategory("Array")]
	public string[] Array_CachedDelegate() => _cachedDelegate.GetValue<string[]>(_record, 5);
	#endregion

	#region 混合报表行
	[Benchmark(Baseline = true), BenchmarkCategory("Report")]
	public long Report_PerCall() => this.ReadReport(_perCall);

	[Benchmark, BenchmarkCategory("Report")]
	public long Report_CachedMode() => this.ReadReport(_cachedMode);

	[Benchmark, BenchmarkCategory("Report")]
	public long Report_CachedDelegate() => this.ReadReport(_cachedDelegate);
	#endregion
}
