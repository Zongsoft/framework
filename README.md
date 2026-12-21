# Zongsoft Framework

[![Contributor Covenant](https://img.shields.io/badge/Contributor%20Covenant-2.1-4baaaa.svg)](CODE_OF_CONDUCT.md)

[English](README.md) |
[简体中文](README.zh-Hans.md)

-----

Zongsoft is an open source framework for pluggable applications on .NET 10 and .NET 11.
The ecosystem of pluggable applications is a big strength of _**Z**ongsoft_, help us [build it](CONTRIBUTING.md)!

> 💡 After cloning this project's source code, you need to use the `git submodule update` command to update the [submodules](.gitmodules).

> - When upgrading to Core 8.8.0, rebuild callers against the [transaction contract](Zongsoft.Core/README.md#transactions) and check the matching [data engine and driver versions](Zongsoft.Data/README.md) and [Web host dependencies](Zongsoft.Plugins.Web/README.md).
> - 🛠️ Contributors can use the [code analysis checks](#code-analysis) to verify coding style and build diagnostics.
> - 📦 Maintainers should read the [NuGet publishing guide](PUBLISHING.md) before releasing packages.

Building from source requires the .NET 11 SDK.

The repository-wide build scripts `cake.ps1` and `cake.sh` require the globally installed Cake tool. If it is not installed, run `dotnet tool install --global Cake.Tool` first. The scripts use the installed global version.

## Where to Start

A typical Zongsoft application consists of a host, business plugins and capability plugins. The host owns startup and lifecycle; business modules compile against Core or shared contracts; deployment manifests and configuration compose implementations for databases, caching, messaging and expressions.

| Your task | Starting point |
| --- | --- |
| Understand application/module containers, named providers and injection | [Core guide](Zongsoft.Core/README.md) |
| Create a host, deploy capabilities and write a decoupled consumer plugin | [Plugin runtime guide](Zongsoft.Plugins/README.md) |
| Deploy a controller as a plugin and verify HTTP requests | [Complete Web plugin example](Zongsoft.Plugins.Web/README.md) |
| Configure model mappings and database drivers | [Data engine](Zongsoft.Data/README.md) |
| Select message drivers, subscriptions and reliable storage | [Message drivers](messaging/) and [Core messaging contracts](Zongsoft.Core/src/Messaging/) |
| Change framework implementations or collaborate with AI | [AGENTS.md](AGENTS.md) and [skill routing](SKILL.md) |

💡 `dotnet add package` supplies compile-time references; it does not deploy plugins. Applications normally obtain shared interfaces through `ApplicationContext.Current.Services`, an application-defined `Module.Current.Services` and agreed configuration, without constructing each third-party implementation in business modules.

🚨 Plugins execute with host privileges, not in a sandbox. Deployment manifests can overwrite files, while databases, cloud services, brokers and model calls can have side effects. Verify in isolation before connecting real workloads.

## Projects

- [_**Z**ongsoft.**C**ore_](Zongsoft.Core) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Core)](https://nuget.org/packages/Zongsoft.Core)
	> Includes shared _interfaces_, _classes_, _enumerations_, etc., providing the necessary core functionality for the _**Z**ongsoft_ development framework.
- [_**Z**ongsoft.**D**ata_](Zongsoft.Data) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Data)](https://nuget.org/packages/Zongsoft.Data)
	> An _**ORM**_ data engine that provides **G**raph**QL**-like functionality, with [_drivers_](Zongsoft.Data/drivers/) including:
	> - [_mssql_](Zongsoft.Data/drivers/mssql/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Data.MsSql)](https://nuget.org/packages/Zongsoft.Data.MsSql)
	> _**M**icrosoft **SQL** **S**erver_ Driver
	> - [_mysql_](Zongsoft.Data/drivers/mysql/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Data.MySql)](https://nuget.org/packages/Zongsoft.Data.MySql)
	> _**M**y**SQL**_/_**M**aria**DB**_ Driver
	> - [_sqlite_](Zongsoft.Data/drivers/sqlite/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Data.SQLite)](https://nuget.org/packages/Zongsoft.Data.SQLite)
	> _**SQL**ite_ Driver
	> - [_duckdb_](Zongsoft.Data/drivers/duckdb/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Data.DuckDB)](https://nuget.org/packages/Zongsoft.Data.DuckDB)
	> _**D**uckDB_ Driver
	> - [_postgres_](Zongsoft.Data/drivers/postgres/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Data.PostgreSql)](https://nuget.org/packages/Zongsoft.Data.PostgreSql)
	> _**P**ostgre**SQL**_ Driver
	> - [_influxdb_](Zongsoft.Data/drivers/influx/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Data.Influx)](https://nuget.org/packages/Zongsoft.Data.Influx)
	> _**I**nflux**DB**_ Driver
	> - [_tdengine_](Zongsoft.Data/drivers/tdengine/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Data.TDengine)](https://nuget.org/packages/Zongsoft.Data.TDengine)
	> _**TD**engine_ Driver
	> - [_clickhouse_](Zongsoft.Data/drivers/clickhouse/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Data.ClickHouse)](https://nuget.org/packages/Zongsoft.Data.ClickHouse)
	> _**C**lick**H**ouse_ Driver
- [_**Z**ongsoft.**C**ommands_](Zongsoft.Commands) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Commands)](https://nuget.org/packages/Zongsoft.Commands)
	> Provides some commonly used commands, enabling the application layer to execute specific functions via the command line.
- [_**Z**ongsoft.**D**iagnostics_](Zongsoft.Diagnostics) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Diagnostics)](https://nuget.org/packages/Zongsoft.Diagnostics)
	> Provides common OpenTelemetry configuration, Console/OTLP export and protocol processing without an ASP.NET Core dependency.
	> - [Zongsoft.Diagnostics.Web](Zongsoft.Diagnostics.Web): Prometheus/Kestrel scraping for Web hosts only; daemon and terminal export metrics through a Collector.
- [_**Z**ongsoft.**H**ardwares_](Zongsoft.Hardwares) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Hardwares)](https://nuget.org/packages/Zongsoft.Hardwares)
	> Provides cross-platform functionality for retrieving hardware information.
- [_**Z**ongsoft.**I**ntelligences_](Zongsoft.Intelligences) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Intelligences)](https://nuget.org/packages/Zongsoft.Intelligences)
	> Provides a suite of AI functionalities including **L**arge **L**anguage **M**odels, **A**gents, and **R**etrieval **A**ugmented **G**eneration，implemented as plugins based on libraries such as [**M**icrosoft.**E**xtensions.**AI**](https://www.nuget.org/packages/Microsoft.Extensions.AI) and [**M**icrosoft.**A**gents.**AI**](https://www.nuget.org/packages/Microsoft.Agents.AI).
- [_**Z**ongsoft.**N**et_](Zongsoft.Net) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Net)](https://nuget.org/packages/Zongsoft.Net)
	> Provides support for high-performance network communication based on new technologies such as [_**P**ipelines_](https://learn.microsoft.com/zh-cn/dotnet/standard/io/pipelines) and [_**B**uffers_](https://learn.microsoft.com/zh-cn/dotnet/standard/io/buffers).
- [_**Z**ongsoft.**P**lugins_](Zongsoft.Plugins) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Plugins)](https://nuget.org/packages/Zongsoft.Plugins)
	> Provides essential features for plugin application development.
- [_**Z**ongsoft.**P**lugins.**W**eb_](Zongsoft.Plugins.Web) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Plugins.Web)](https://nuget.org/packages/Zongsoft.Plugins.Web)
	> Provides plugin support for the **W**eb applications.
- [_**Z**ongsoft.**R**eporting_](Zongsoft.Reporting) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Reporting)](https://nuget.org/packages/Zongsoft.Reporting)
	> Provides report application development capabilities.
- [_**Z**ongsoft.**S**ecurity_](Zongsoft.Security) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Security)](https://nuget.org/packages/Zongsoft.Security)
	> Provides security-related capabilities, including _authentication_, _authorization_, _password_, _certificates_, etc.
- [_**Z**ongsoft.**W**eb_](Zongsoft.Web) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Web)](https://nuget.org/packages/Zongsoft.Web)
	> Provides general capabilities for the **W**eb application development.
	- [open-api](Zongsoft.Web/openapi/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Web.OpenApi)](https://nuget.org/packages/Zongsoft.Web.OpenApi)
		> Provides a pluggable extension for the _**O**pen-**API**_ specification.
	- [grpc](Zongsoft.Web/grpc/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Web.Grpc)](https://nuget.org/packages/Zongsoft.Web.Grpc)
		> Provides a pluggable extension for _gRPC_ on the _ASP.NET_ server side.

- [_messaging_](messaging/)
	- [_kafka_](messaging/kafka/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Messaging.Kafka)](https://nuget.org/packages/Zongsoft.Messaging.Kafka)
		> Provides plugin support for the _**K**afka_ message queues.
	- [_rabbit_](messaging/rabbit/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Messaging.RabbitMQ)](https://nuget.org/packages/Zongsoft.Messaging.RabbitMQ)
		> Provides plugin support for the _**R**abbitMQ_ message queues.
	- [_mqtt_](messaging/mqtt/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Messaging.Mqtt)](https://nuget.org/packages/Zongsoft.Messaging.Mqtt)
		> Provides plugin support for the _**M**qtt_ message queues.
	- [_zero_](messaging/zero/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Messaging.ZeroMQ)](https://nuget.org/packages/Zongsoft.Messaging.ZeroMQ)
		> Provides plugin support for the _**Z**eroMQ_ message queues.

- [_upgrading_](upgrading/)
	- [_deployer_](upgrading/deployer/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Upgrading.Deployer)](https://nuget.org/packages/Zongsoft.Upgrading.Deployer)
		> A local deployer for automatic upgrading, published as a standalone _**N**ative **AOT**_ application.
	- [_upgrader_](upgrading/upgrader/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Upgrading.Upgrader)](https://nuget.org/packages/Zongsoft.Upgrading.Upgrader)
		> An upgrader plugin library for automatic upgrading, providing update detection, downloading, and deployment support for host applications.
	- [_web_](upgrading/web/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Upgrading.Web)](https://nuget.org/packages/Zongsoft.Upgrading.Web)
		> A _**W**eb_ server-side plugin library for automatic upgrading, providing release package publishing and download service support.
	- [_tool_](upgrading/tool/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Tools.Upgrader)](https://nuget.org/packages/Zongsoft.Tools.Upgrader)
		> An automatic upgrade packaging tool, providing the **pack**, **checksum**, and **publish** subcommands.

- [_externals_](externals/)
	- [_aliyun_](externals/aliyun/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Externals.Aliyun)](https://nuget.org/packages/Zongsoft.Externals.Aliyun)
		> Provides plugin support for _**A**libaba Cloud_-related services, implemented based on _**A**libaba Cloud_ _**REST**ful API_ interfaces.
	- [_amazon_](externals/amazon/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Externals.Amazon)](https://nuget.org/packages/Zongsoft.Externals.Amazon)
		> Provides plugin support for _**A**mazon **W**eb **S**ervices_ related services, based on the plugin framework of the open-source [AWS-SDK](https://github.com/aws/aws-sdk-net) project.
	- [_closedxml_](externals/closedxml/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Externals.ClosedXml)](https://nuget.org/packages/Zongsoft.Externals.ClosedXml)
		> Provides functions such as spreadsheet _(**E**xcel)_ generation, extract, import, export, and template rendering, based on the [**C**losed**X**ml](https://github.com/ClosedXML) open source project's plugin architecture.
	- [_hangfire_](externals/hangfire/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Externals.Hangfire)](https://nuget.org/packages/Zongsoft.Externals.Hangfire)
		> Provides time-based task scheduling functionality based on the [**H**angfire](https://www.hangfire.io) open source project's plugin architecture.
	- [_redis_](externals/redis/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Externals.Redis)](https://nuget.org/packages/Zongsoft.Externals.Redis)
		> Provides features such as distributed caching, distributed locks, and sequence number generation, based on the plugin architecture of the [**S**tack**E**xchange.**R**edis](https://github.com/StackExchange/StackExchange.Redis) open-source project.
	- [_polly_](externals/polly/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Externals.Polly)](https://nuget.org/packages/Zongsoft.Externals.Polly)
		> Provides transient fault resilience handling features such as _**T**imeout_, _**R**etry_, _**F**allback_, _**C**ircuit **B**reaker_, and _**R**ate **L**imiter_, based on the plugin architecture of the [**P**olly](https://www.pollydocs.org) open source project.
	- [_opc_](externals/opc/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Externals.Opc)](https://nuget.org/packages/Zongsoft.Externals.Opc)
		> Provides OPC IoT protocol connection, read&write, subscription, and other functions based on the [**OPC** **F**oundation](https://github.com/OPCFoundation/UA-.NETStandard) open source projects.
	- [_lua_](externals/lua/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Externals.Lua)](https://nuget.org/packages/Zongsoft.Externals.Lua)
		> Provides [**L**ua](https://lua.org) expression parsing and calculation, script execution, and other functions based on the [**NL**ua](https://github.com/nlua/nlua) open source project's plugin architecture.
	- [_python_](externals/python/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Externals.Python)](https://nuget.org/packages/Zongsoft.Externals.Python)
		> Provides [**P**ython](https://python.org) expression parsing and calculation, script execution, and other functions based on the [**I**ron**P**ython](https://ironpython.net) open source project's plugin architecture.
	- [_scriban_](externals/scriban/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Externals.Scriban)](https://nuget.org/packages/Zongsoft.Externals.Scriban)
		> Provides [**S**criban](https://github.com/lunet-io/scriban) expression parsing and _calculation_, text template _rendering_, and other functions based on the [**S**criban](https://github.com/scriban/scriban) open source project's plugin architecture.
	- [_wechat_](externals/wechat/) [![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Externals.Wechat)](https://nuget.org/packages/Zongsoft.Externals.Wechat)
		> Provides [_WeChat_](https://weixin.qq.com) authentication, [_WeChat **P**ay_](https://pay.weixin.qq.com), [_WeChat **M**edia **P**latform_](https://mp.weixin.qq.com), and other related functions, implemented based on the _WeChat **REST**ful API_ interface.

<a id="code-analysis"></a>

## Code Analysis

Framework uses the [`Zongsoft.CodeAnalysis` NuGet package](https://github.com/Zongsoft/Guidelines/blob/main/analysis/README.md). [`Directory.Build.props`](Directory.Build.props) adds a development-only reference to C# projects, and [`Directory.Packages.props`](Directory.Packages.props) controls the version. Analyzer sources, tests, build settings and C# rules are maintained only in [guidelines](https://github.com/Zongsoft/Guidelines/tree/main/analysis) and update with the package. The root [`.editorconfig`](.editorconfig) retains editor settings and existing VB preferences. See the [coding guidelines](https://github.com/Zongsoft/Guidelines/blob/main/zongsoft.csharp.guidelines.md) and [coverage guide](https://github.com/Zongsoft/Guidelines/blob/main/README.md#code-analysis) for the complete rules and limitations.

[Check commands](#check-commands) · [EditorConfig synchronization](#editorconfig-synchronization) · [Restore and upgrade](#restore-and-upgrade)

### Check commands

After restoring the target project, run these checks from the repository root. This example checks Core; replace the project and file paths for your change:

```powershell
dotnet build ./Zongsoft.Core/src/Zongsoft.Core.csproj --no-restore -p:GeneratePackageOnBuild=false
dotnet format whitespace ./Zongsoft.Core/src/Zongsoft.Core.csproj --no-restore --verify-no-changes --include ./Zongsoft.Core/src/Components/Handler.cs
dotnet format style ./Zongsoft.Core/src/Zongsoft.Core.csproj --no-restore --verify-no-changes --diagnostics IDE0049
```

These commands do not rewrite source files. `--include` paths are relative to the working directory. C# builds run in strict mode by default and treat configured style violations as errors. ZS0005 replaces IDE0005 and permits ordinary `using System;`; unused-import checks still require XML documentation generation; `CS4014` and `CA2012` remain errors. `IDE0049` does not run during builds, so the editor or the separate `dotnet format style` check is needed. Use `dotnet restore` for the target project before the first check.

`Directory.Build.props` sets `ZongsoftCodeStyleStrict=true` for local, CI, and NuGet publishing builds. This checks the entire project and any project references actually built, not just changed lines. Builds follow the project's configured target frameworks; formatting checks do not replace compilation and analysis for each target. CI checks the strict build; run the separate IDE0049 command when reviewing style changes.

> 💡 `dotnet format whitespace` compares formatted text directly and does not apply diagnostic suppressors. It may still report permitted directive indentation or compact try/catch/finally blocks; loaded-analyzer build diagnostics govern these exceptions. Keep `--verify-no-changes` for verification. Limit intentional formatting fixes to changed files and inspect the diff. Do not run unrestricted repository-wide formatting, import organization or public API renaming.

Using aliases, production global imports, dependency grouping and import length ordering, Chinese region labels, field qualification by visibility, and design contracts still require review. Standard import organizers use alphabetical ordering and cannot implement the guideline's length ordering.

C# rules update with the package; do not duplicate them in the root EditorConfig. Git checks out C# files with CRLF to match EditorConfig; new text files default to CRLF, with LF for shell scripts. Preserve existing encodings and BOMs; existing LF files need a local EditorConfig override to prevent editor-driven line-ending conversion.

### EditorConfig synchronization

`Directory.Build.props` sets the synchronization destination to the framework root:

```xml
<ZongsoftGuidelinesSynchronization>$(MSBuildThisFileDirectory)</ZongsoftGuidelinesSynchronization>
```

With `Zongsoft.CodeAnalysis` **0.2.0 or later**, actual builds automatically synchronize the root `.editorconfig` from the package template. Files with matching sizes and modification times are skipped, and subdirectory overrides are preserved. No manual synchronization or check command is needed; review and commit changes.

VS fast up-to-date checking remains enabled. If VS skips a project, use Rebuild or Clean followed by Build. Standalone clean, restore and design-time builds do not synchronize. Restore a package version that includes this synchronization implementation. See the [synchronization guide](https://github.com/Zongsoft/Guidelines/blob/main/analysis/README.md#editorconfig-synchronization).

### Restore and upgrade

Ensure the required version has been published to a configured NuGet source, then restore the project normally. The package automatically loads the analyzer, build settings and global C# rules. No copied sources, manual props imports or submodule are required. `PrivateAssets="all"` prevents the framework's business packages from imposing this analyzer on downstream consumers; business systems reference it explicitly.

Before the first publication, validate a local package:

```powershell
dotnet pack ../guidelines/analysis/analyzers/src/Zongsoft.CodeAnalysis.Analyzers.csproj -c Release
dotnet restore ./Zongsoft.Core/src/Zongsoft.Core.csproj --source ../guidelines/analysis --source 'https://api.nuget.org/v3/index.json'
dotnet build ./Zongsoft.Core/src/Zongsoft.Core.csproj --no-restore -p:GeneratePackageOnBuild=false
```

The local source is only for pre-publication validation and is not added to repository configuration. An unpublished version cannot be restored from public feeds in a fresh checkout or CI. Once published to an accessible feed, normal development does not require an adjacent guidelines directory.

For upgrades, change, validate and publish the package in guidelines, then update its version in `Directory.Packages.props`, restore and build. Roll back by selecting an earlier package version. Synchronize the package's `.editorconfig` template when basic editor settings change.

The packaged Global AnalyzerConfig controls C# diagnostics. Matching local EditorConfig settings take precedence, so retain only intentional project overrides. Both repositories now have identical root EditorConfig files without duplicated C# rules. See [Microsoft's configuration documentation](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/configuration-files) for precedence and package distribution.

<a name="contribution"></a>
## Contributing

Please do not submit a **Q**uestion and **D**iscussion in the **I**ssues of the project. **I**ssues are used to report bugs and features. If you wish to participate in the contribution, you are welcome to submit a code merge request([PullRequest](https://github.com/Zongsoft/framework/pulls)) or an [issue](https://github.com/Zongsoft/framework/issues).

For new features, be sure to create a functional feedback([Issue](https://github.com/Zongsoft/framework/issues)) to describe your recommendations in detail so that we can fully discuss them, which will also allow us to better coordinate our work to prevent duplication of development and help you adjust recommendations or requirements to make it successfully accepted into the project.

You are welcome to write articles for our open source projects to promote, if you need to forward your **A**rticles, **B**logs, **V**ideos, etc. on the official website([http://zongsoft.com/blog](http://zongsoft.com/blog)), you can contact us by [**email**](mailto:zongsoft@qq.com).

> If you're new to posting issues, we ask that you read ["How To Ask Questions The Smart Way"](http://www.catb.org/~esr/faqs/smart-questions.html), ["How to Ask a Question in Open Source Community"](https://github.com/seajs/seajs/issues/545) and ["How to Report Bugs Effectively"](http://www.chiark.greenend.org.uk/~sgtatham/bugs.html) prior to posting. Well written bug reports help us help you!

<a name="sponsor"></a>
## Sponsorship

We look forward to your support and sponsorship. You can provide us with the necessary financial support in the following ways:

1. Follow the _**Z**ongsoft_ WeChat public account and reward our articles;
2. Follow the [_**Z**ongsoft_](https://github.com/Zongsoft) Organization and make a donation to us;
3. If your organization requires on-site technical support and coaching, or if you need some new features, instant bug fixes, etc., please contact us by [email](mailto:zongsoft@qq.com).

[![Zongsoft's WeChat](https://raw.githubusercontent.com/Zongsoft/guidelines/main/zongsoft-qrcode%28wechat%29.png)](http://weixin.qq.com/r/zy-g_GnEWTQmrS2b93rd)

<a name="license"></a>
## License

Licensed under the [MIT](LICENSE) license.

Third-party source files and assets retain their own copyright and license notices.
