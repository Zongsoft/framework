# ClickHouse 字段读取基准

[English](README.md) | [简体中文](README.zh-Hans.md)

使用安装了 .NET 10、11 运行时和相应 SDK 的工作站。在本目录执行以下 PowerShell 命令，从工作区源码生成独立的 Release 产物。构建参数只用于本次基准，保留各项目正常的包引用配置。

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

关闭调试器，在相同的机器和负载下分别运行两个目标框架。BenchmarkDotNet 0.15.8 使用进程内模式，避免 .NET 11 的运行时识别限制。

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

- `PerCall` 逐次判断类型，`CachedMode` 调用当前 ClickHouse 驱动，按泛型类型缓存读取模式。`CachedDelegate` 按泛型类型缓存读取委托。启动时校验三者的读取结果。
- 输入为同一行内存 `DataTableReader`。除 `BoxOnRead` 在读取时装箱外，数值列使用已装箱对象。`Count` 将 `UInt64` 转成 `Int64`。`Report` 每次做八次读取，包括同一列读成 `int` 和 `int?`、计数、空值、字符串、数组、金额和布尔值，并合计校验值。其余场景每次读取一个字段。测量不包含网络、SQL 执行和模型创建。
- `--alternate` 按六种排列轮换三种实现，预热 18 轮，采样 30 轮，输出每次操作的纳秒数和当前线程分配的托管字节数。该复测包含调用基准方法的委托开销，宜比较同组相对耗时。
- `--first` 在新进程中先读 `int`，再测首次读取 `int?` 的微秒数及当前线程的托管分配，包含该泛型路径的即时编译和初始化。重复采样时每次重新启动进程。
