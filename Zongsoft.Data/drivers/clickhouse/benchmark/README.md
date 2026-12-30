# ClickHouse field reader benchmarks

[English](README.md) | [简体中文](README.zh-Hans.md)

Install the SDK and runtimes for .NET 10 and 11. Run these PowerShell commands in this directory to build isolated Release binaries from the workspace. The local reference settings apply only to these builds.

```powershell
$out = Join-Path $PWD 'artifacts/build'
$targets = Join-Path $PWD 'LocalReferences.targets'
$projects = @(
	'../../../../Zongsoft.Core/src/Zongsoft.Core.csproj',
	'../../../src/Zongsoft.Data.csproj',
	'Zongsoft.Data.ClickHouse.Benchmarks.csproj'
)
foreach($project in $projects) {
	dotnet build $project -c Release --artifacts-path $out "-p:DirectoryBuildTargetsPath=$targets" -p:GeneratePackageOnBuild=false
	if($LASTEXITCODE) { throw $project }
}
```

Run both frameworks on the same machine under comparable load without a debugger. Use the in-process toolchain with BenchmarkDotNet 0.15.8 because its default runtime detection fails on .NET 11.

```powershell
foreach($tfm in 'net10.0','net11.0') {
	$exe = "$out/bin/Zongsoft.Data.ClickHouse.Benchmarks/release_$tfm/Zongsoft.Data.ClickHouse.Benchmarks.dll"
	dotnet $exe --inProcess --filter '*' --warmupCount 8 --iterationCount 12 --iterationTime 100 --artifacts "artifacts/$tfm"
	dotnet $exe --alternate
	foreach($strategy in 'PerCall','CachedMode','CachedDelegate') {
		dotnet $exe --first $strategy
	}
}
```

- `PerCall` inspects the target type on every read. `CachedMode` uses the current ClickHouse driver, which caches the read mode per generic type. `CachedDelegate` caches a read delegate per generic type. Setup validates results for all three.
- A `DataTableReader` supplies one in-memory row. Numeric inputs are preboxed except in `BoxOnRead`, which boxes an integer during the read. `Count` converts a `UInt64` to an `Int64`. `Report` reads eight fields and computes a checksum. It reads one column as both `int` and `int?`, then reads a count, a null, a string, an array, a decimal and a Boolean. Other cases read one field per operation. The measurements exclude network I/O, SQL execution and model construction.
- `--alternate` rotates through all six orders, warms up for 18 rounds and samples 30 rounds. Output shows nanoseconds and managed bytes allocated on the current thread per operation. Compare strategies within the same group because each call includes a delegate to the benchmark method.
- `--first` primes the shared path with an `int` and measures the first `int?` read in microseconds and managed bytes allocated on the current thread. It includes JIT and initialization costs for the new generic path. Start a fresh process for each sample.
