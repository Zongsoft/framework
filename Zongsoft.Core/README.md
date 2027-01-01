# Zongsoft Core

![License](https://img.shields.io/github/license/Zongsoft/framework)
![NuGet Version](https://img.shields.io/nuget/v/Zongsoft.Core)
![NuGet Downloads](https://img.shields.io/nuget/dt/Zongsoft.Core)
![GitHub Stars](https://img.shields.io/github/stars/Zongsoft/framework?style=social)

[English](README.md) | [简体中文](README.zh-Hans.md)

-----

## Overview

_**Z**ongsoft.**C**ore_ is the foundation package of the [_**Z**ongsoft Framework_](https://github.com/Zongsoft/framework). It provides the shared abstractions, base types, utility APIs, and infrastructure building blocks used by the rest of the _**Z**ongsoft_ ecosystem.

The current project targets `net10.0` and `net11.0`, uses the root namespace `Zongsoft`, and is packaged as the `Zongsoft.Core` NuGet package. It integrates with the `Microsoft.Extensions.*` stack for dependency injection, configuration, options, hosting abstractions, object pooling, and memory caching.

## Installation

```powershell
dotnet add package Zongsoft.Core
```

## What's Included

The package is intentionally broad: it is the common layer that higher-level _**Z**ongsoft_ packages build on. The main areas are:

- **Common utilities** _(`Zongsoft.Common`)_
  > Conversion helpers, random generation, sequences, predicates, timers, bit vectors, string/type/URI extensions, timestamps, locking helpers, and validation contracts. Variable sources include the [`IVariables` contract](docs/variables.md#variable-contract), the case-insensitive in-memory `Variables` dictionary, [live dictionary views through `Variables.Wrap()` / `ToVariables()`](docs/variables.md#dictionary-variable-views), and [live environment variables through `Variables.Environments()`](docs/variables.md#environment-variable-views).
  >
  > [`TypeAlias`](src/Common/TypeAlias.cs) joins nested types with `+`. Each level lists only its own generic arguments. `typeof(Dictionary<string, int>.KeyCollection).GetAlias()` returns `Dictionary<String, Int32>+KeyCollection`. Array ranks follow C# order, from outermost to innermost. `Int32[][,]` is a vector of two-dimensional arrays. `Int32[,][]` is a two-dimensional array of vectors. `Int32[]` represents a zero-based vector. `Int32[*]` represents the rank-one array type returned by `typeof(int).MakeArrayType(1)`. The alias does not store an instance’s lower bound. Keep assembly names in aliases you pass to `TypeAlias.Parse()`, as in `List<Uri@System.Private.Uri>`.
  >
  > [DecimalUtility.TryParseExact](src/Common/DecimalUtility.cs) parses decimal numbers using invariant culture. It accepts scientific notation and returns false with a zero result when the input is invalid, overflows or would lose significant digits.
- **Quantities** _(`Zongsoft.Quantities`)_
  > Look up units and currencies, convert quantities, parse amounts and calculate totals from unit prices. [Quantities, money and unit prices](docs/quantities.md)
- **Collections** _(`Zongsoft.Collections`)_
  > Hierarchical nodes, category trees, parameter bags, synchronized collections, queues, object pools, and collection/dictionary extensions.
  > [`NamedCollection<T>`](src/Collections/NamedCollection.cs) and [`ReadOnlyNamedCollection<T>`](src/Collections/ReadOnlyNamedCollection.cs) support lookup by position and by name. Names are case-insensitive by default. The read-only collection captures membership and order at construction and retains references to the original objects.
- **Components** _(`Zongsoft.Components`)_
  > Command infrastructure, command-line parsing, [command option variables and switches](docs/variables.md#command-option-variables), event exchange, feature pipelines, retry/fallback/breaker/throttle/timeout features, state machines, workers, supervisors, handlers, executors, filters, converters, and identifiers.
- **Configuration** _(`Zongsoft.Configuration`)_
  > [Settings and connection settings](docs/settings.md), configuration binding and recognition, [XML configuration providers and processing instructions](docs/xml-configuration.md), [database configuration](docs/settings.md#database-configuration), [Profile/INI parsing, directive extensions and variable views](docs/profiles.md), and options integration with `Microsoft.Extensions.Options`.
- **Data abstractions** _(`Zongsoft.Data`)_
  > Query criteria, conditions, ranges, paging, sorting, operands, model descriptors, data access/service contracts, operation options and events, metadata models, archiving contracts, and transaction primitives.
  > `DataType.Get(typeof(byte[]))` returns `DataType.Binary`, matching `DataType.Get("byte[]")`. Use `byte[][]` for an array of binary values or declare `tinyint[]` explicitly for an array of numeric bytes.
  >
  > Use [`IDataExplorer`](src/Data/IDataExplorer.cs) to browse mapped objects and find a driver-specific [`IDataProber`](src/Data/IDataProber.cs). Import `Zongsoft.Data.Exploring` to call `ToTablature()` on a model descriptor or entity and `ToProcedure()` on a command. `Procedure.Mutability` describes how the operation may modify data. A `null` value means unknown. `DataCommandMutability.None` means read-only.
  >
  > After registering the properties, call `entity.SetKey("Store", "Id")` to define the entire key in order. Call `entity.SetKey()` to clear it. Scalar properties of entities and models expose a read-only `IsPrimaryKey`. Once an entity belongs to a mapping, its properties cannot be transferred to another entity.
  >
  > Declare the key on a model with `[Model(Key = [nameof(Store), nameof(Id)])]`. Use logical property names. The attribute makes the key members non-nullable and sortable. Assigning scalar properties from `model.Properties` directly to `model.Key` sets only the key and its order. Assign `null` or an empty array to clear it. `ToEntity()`, `ToTablature()` and the JSON array of key names preserve that order.
  >
  > `ToTablature()` matches inherited members by name, ignoring case. The nearest declaration wins, and the key references the effective fields in declaration order. For a model association such as `Store:Owner`, provide the target property type or a resolvable direct navigation. An unresolved target raises `InvalidOperationException`. Call `prober.ProbeAsync(mutability, script, cancellation)` for a parameterless script with known mutability.
- **Services** _(`Zongsoft.Services`)_
  > Application context and modules, service registration/discovery helpers, dependency metadata, modular services, service accessors, and distributed-lock abstractions.
- **Caching** _(`Zongsoft.Caching`)_
  > In-memory cache wrappers, eviction/change events, cache scanner, distributed-cache contract, and the `Spooler<T>` batching helper.
  >
  > Concurrent misses for the same key can run a `GetOrCreate` or `GetOrCreateAsync` factory more than once. Key hashing and equality checks must be stable and fast and must not modify the cache.
  >
  > `Remove(key, out value)` rechecks the value by reference before removal. If the key is missing or the reference differs, it returns `false` and sets the output to `null`. The same reference or two `null` values match. Removal is not atomic with expiration or compaction. Success does not grant exclusive ownership of the returned value for disposal.
  >
  > Custom `IChangeToken` implementations should read state, register callbacks and unregister them promptly without throwing or reentering the cache to modify it. Synchronous change notifications are supported. Registration failures do not guarantee rollback. Unregistration errors are traced and cleanup continues for other entries.
  >
  > `MemoryCache.Dispose()` detaches `Limited` and `Evicted` handlers and cleans up change registrations without waiting for notifications already in progress. You can still unsubscribe after disposal. New subscriptions throw `ObjectDisposedException`. Calling `Dispose()` on `MemoryCache.Shared` has no effect.
- **Communication and messaging** _(`Zongsoft.Communication`, `Zongsoft.Messaging`)_
  > [Network address and protocol values](docs/networking.md), channel, listener, sender, receiver, requester/responder, transmitter, packetizer, notifier, message queue, producer/consumer, poller, and queue option abstractions.
- **Diagnostics and telemetry** _(`Zongsoft.Diagnostics`)_
  > Logging contracts, console/text/XML loggers and formatters, diagnostic configuration, telemetry meters, metric descriptors, and exporter launcher contracts.
- **IO and hardware** _(`Zongsoft.IO`)_
  > Virtual file-system contracts and local implementation, path parsing, [Searcher local wildcard search](docs/searcher.md), MIME helpers, compression helpers, binary/text reader extensions, and hardware profile models.
- **Security** _(`Zongsoft.Security`)_
  > Claims helpers, credentials, certificates, secret/signature contracts, password utilities, authentication/authorization flows, users, roles, privileges, and privilege evaluators.
- **Serialization** _(`Zongsoft.Serialization`)_
  > Serializer contracts, JSON serializer helpers, serialization options, naming conventions, member attributes, and System.Text.Json converters.
- **Expressions** _(`Zongsoft.Expressions`)_
  > Lexer/tokenizer infrastructure, expression evaluator contracts, and syntax exceptions.
- **Text and templates** _(`Zongsoft.Text`, `Zongsoft.Text.Templating`)_
  > Regular-text processing, template contracts, and [text template evaluation, member navigation, formatting and diagnostics](docs/expressions.md).
- **Reflection** _(`Zongsoft.Reflection`)_
  > High-performance reflection helpers and member-expression parsing/evaluation.
- **Runtime helpers** _(`Zongsoft.Resources`, `Zongsoft.Scheduling`, `Zongsoft.Versioning`, `Zongsoft.Terminals`)_
  > Resource lookup, trigger abstractions, semantic version parsing, and terminal/console command execution.

## Asynchronous scopes

Use [`Zongsoft.Common.Scoper`](src/Common/Scoper.cs) to track a logical flow of execution. Keep one instance per resource you need to check independently. This callback allows independent callers to run concurrently and rejects reentry on the same call chain.

```csharp
private readonly Zongsoft.Common.Scoper _scoper = new();

public async ValueTask InvokeAsync(Func<ValueTask> callback)
{
	if(_scoper.IsEntered)
		throw new InvalidOperationException();

	using var scope = _scoper.Enter();
	await callback();
}
```

Entries can nest and flow with the execution context. Use `using` to dispose them in reverse order. In long-running loops, exit each scope before entering the next one. Disposing an entry revokes just that entry, including in child tasks that captured it. Use `Scoper.Enter(first, second)` to enter several scopes together. Scopes provide no mutual exclusion and do not cancel running tasks.

## Shared asynchronous results

[`Zongsoft.Common.Completion<T>`](src/Common/Completion.cs) wraps an existing task. Callers can await the same result repeatedly or cancel a single wait. Here `operation` is a `Task<int>` and `owner` is the `Scoper` entered by the code responsible for completing it.

```csharp
var completion = new Zongsoft.Common.Completion<int>(operation, owner);
var value = await completion.WaitAsync(cancellation).ConfigureAwait(false);
var sameValue = await completion;
```

You can supply zero or more scopes. While the task is pending, starting a wait inside any of them fails with `InvalidOperationException` even if the supplied token is already canceled. Once the task finishes, its result, failure or cancellation takes precedence. Always initialize the value before use. `default(Completion<T>)` is invalid.

Scope checks run when you call `WaitAsync`, `GetAwaiter` or `ConfigureAwait`. A task or awaiter acquired earlier skips further checks. Avoid waiting on it inside a callback responsible for producing its result. To use a shared Boolean result as a delivery condition, see [`Feature.Defer`](docs/event-dispatching.md).

## Database Value Conversion

Import `System.Data` and `Zongsoft.Data` to use `DbType.ConvertValue(value)`. Both `null` and `DBNull.Value` produce `DBNull.Value`.

```csharp
var timestamp = new DateTimeOffset(2024, 2, 29, 23, 30, 0, TimeSpan.FromHours(-8));
var date = (DateOnly)DbType.Date.ConvertValue(timestamp);
var time = (TimeOnly)DbType.Time.ConvertValue(timestamp);
var missing = DbType.Date.ConvertValue(null);
```

For a `DateTimeOffset`, the date and time are taken at the original offset. The example returns `2024-02-29` and `23:30:00`. `DbType.Time` accepts a `TimeSpan` from zero up to, but excluding, 24 hours. Converting a UTC `DateTime` to `DbType.DateTimeOffset` produces a zero offset.

## Temporal Ranges

`Zongsoft.Data.Range<T>` supports `DateTime`, `DateOnly` and `DateTimeOffset` endpoints, single values and unbounded ranges. Text uses `minimum~maximum`, with an empty endpoint or a standalone `?` or `*` for an unbounded endpoint and one optional matching pair of surrounding parentheses. Both endpoints are inclusive. Reversed endpoints are exchanged automatically.

```csharp
var dates = Zongsoft.Data.Range<DateOnly>.Parse("2026-11-01~2026-11-30");
var today = Zongsoft.Data.Range.Timing.Today<DateOnly>();
var year = Zongsoft.Data.Range.Timing.Year<DateTimeOffset>(2026);
var day = Zongsoft.Data.Range.Timing.Day(DateTimeOffset.Now);
var recent = Zongsoft.Data.Range<DateTimeOffset>.Parse("last(3d)");
```

Generic `Range.Timing` methods support these three types. Existing entry points without a type argument return `Range<DateTime>`. `Day(DateOnly)` returns a single-date range. `Day(DateTimeOffset)` uses the supplied date and preserves its offset. `Day<DateTimeOffset>(DateTime)` respects the argument's `Kind`, producing zero-offset endpoints for UTC input.

All three types support `today`, `tomorrow`, `yesterday`, `thisweek`, `lastweek`, `thismonth`, `lastmonth`, `thisyear`, `lastyear`, `year(2026)`, `month(2026,11)`, `day(2026,11,18)`, `ago(3d)` and `last(3d)`. Names are case-insensitive. Parameterless expressions allow omitted parentheses. Relative units are `y/Y` for years, `M` for months, `d/D` for days, `h/H` for hours, `m` for minutes and `s/S` for seconds. `ago` produces a range without a lower bound. `last` ends at the current time. With a zero count, `last` starts at the beginning of the current year, month, day, hour or minute. Zero seconds selects the current time.

Expressions and generic calendar factories use the machine's local calendar. `DateOnly` takes the date component of each calculated endpoint. `DateTimeOffset` uses the local offset applicable to each endpoint. Explicit date-time text preserves its supplied offsets. Weeks start on Monday and end on Sunday at `23:59:59`. Day, month and year ranges end at `23:59:59.999` on their final date. Text conversion and `ToString()` use the current culture.

`TryParse` returns `false` and a default range for invalid expressions, incorrect argument counts or units, invalid dates and numeric overflow. Generic temporal factories throw `NotSupportedException` for other value types.

## Parsing Query Settings

`Range<T>`, `Mixture<T>`, `Paging` and `Sorting` implement `ISpanParsable<TSelf>`, which includes `IParsable<TSelf>`. Each provides public string and `ReadOnlySpan<char>` overloads of `Parse` and `TryParse`. Interface methods ignore their `IFormatProvider` argument and retain current-culture value conversion.

`Range<T>` and `Mixture<T>` constrain their element type with `where T : struct`. Range ordering uses `Comparer<T>.Default`, supporting enums and value types that implement `IComparable<T>` or nongeneric `IComparable`. Operations requiring an unavailable ordering throw `ArgumentException`, and range `TryParse` returns `false`. Selections use default value equality and allow structs that provide value equality alone. Range condition builders and Range/Mixture Web binders follow the same element requirements.

`Mixture<T>` supports single values, selections and ranges for numeric types, enums, `DateTime`, `DateTimeOffset` and `DateOnly`. Top-level commas separate selected values. Commas inside temporal expression parentheses separate function arguments. `A~C` selects an inclusive range ordered by the underlying enum values. `A,B,D,F` selects individual values. Empty list entries are skipped. Any invalid nonempty entry makes the entire parse fail.

```csharp
var dates = Zongsoft.Data.Mixture<DateOnly>.Parse("month(2026,11)".AsSpan());
var days = Zongsoft.Data.Mixture<DayOfWeek>.Parse("Monday,Wednesday,Friday");
var paging = Zongsoft.Data.Paging.Parse("2|50");
var sorting = Zongsoft.Data.Sorting.Parse("-CreatedTime".AsSpan());
```

The framework JSON serializer uses the same string parsing rules for `Mixture<T>` and accepts JSON arrays for selections. `Mixture<T>` and nullable `Mixture<T>?` properties on `CriteriaBase` automatically produce equality, `IN`, `BETWEEN` or one-sided range conditions.

`Paging` accepts a page index, `index|size`, `limit@offset`, `index/count(total)`, `*` and `Disabled`. Result text requires a positive page count and a calculated page size within the `int` range. Null or empty text produces `Paging.Disabled`. `Sorting` accepts a name for ascending order, an optional `+` prefix, and `-` or `~` prefixes for descending order.

`Range<T>.Parse` and `Sorting.Parse` throw `ArgumentNullException` for null or empty text. `Mixture<T>.Parse` throws `ArgumentNullException` for null text and `FormatException` for empty or invalid text. The corresponding `TryParse` methods return `false` with a default result for these inputs.

## Compression

`Zongsoft.IO.Compression.Compressor` supports Brotli (also `br`), GZip, ZLib, and Deflate. Names are case-insensitive and ignore surrounding whitespace. Array operations and compression to a stream default to Brotli when the name is omitted, null, or empty. The default compression level is `CompressionLevel.Optimal`.

`Compressor.Options` accepts `algorithm:threshold` with the threshold in bytes. The default value, blank text, and `none` disable compression. A zero threshold allows any nonempty input. Parsing checks syntax only. Use `IsSupported(name)` for arrays and streams or `IsSupported(name, blocked: true)` for block operations. For messaging, `MessageEnqueueOptions.Compression` takes a `MessageCompression` value with the same text format.

```csharp
var options = Compressor.Options.Parse("br:4096");

if(options.CanCompress(data.Length) && Compressor.IsSupported(options.Name, blocked: true))
{
	var status = Compressor.Compress(options.Name, data, buffer, out int written);

	if(status == OperationStatus.Done)
		output.Write(buffer.AsSpan(0, written));
}
```

Here `data` and `buffer` are non-overlapping byte arrays. The block overloads with `out written` support only Brotli and reject `NoCompression` when encoding. Decoding requires one complete unit and rejects trailing bytes and concatenated units. Use the output prefix only on `OperationStatus.Done` and check `written` against the expected original length if known. All other statuses set `written` to zero.

Stream operations return the bytes written and leave caller-owned streams open. On success, seekable destinations return to their starting position and retain any untouched suffix. Non-seekable destinations only advance. `Decompress(name, source, destination, maximumLength)` requires an explicit algorithm, separate streams, and a nonnegative output limit. Exceeding the limit throws `InvalidDataException` and leaves any previous writes in place. Bound the input stream before decoding because the decoder may read ahead.

## Password Hashing

[`Password`](src/Security/Password.cs) uses PBKDF2 with SHA256 by default. Its `Factor` ranges from `0` to `255` and defaults to `10`. Zero disables additional iterations by performing PBKDF2 once; positive factors map to `Factor × 65,535` iterations. The default factor `10` means 655,350 iterations; factor `127` means 8,322,945 iterations. Execution time depends on the hardware, hash algorithm, and load.

The text format is `algorithm#factor:nonce|value`; `#factor` may be omitted when the factor is zero. Password digests must use the iteration rules above.

`Password` implements `ISpanParsable<Password>` and `IParsable<Password>`, with public `Parse` and `TryParse` overloads for strings and character spans. The text format is culture-independent and the interface's format provider is ignored. Null or empty input represents an empty password. Invalid text returns `false` and an empty result from `TryParse`; `Parse` throws `FormatException` instead.

User password services expose `Passworder.SetAsync` to set or clear a password and `VerifyAsync(identifier, password)` to check a specified user. `AuthenticateAsync(namespace, identity, password)` authenticates an account and returns its canonical user identifier on success and an empty identifier for a password mismatch; missing or disabled accounts throw `AuthenticationException` with the corresponding reason code. Verification by user identifier returns `false` for a missing user.

A null or empty stored password accepts only null or empty-string input for sign-in and old-password verification. Nonempty input, including whitespace-only strings, fails. Users can supply an empty old password to set a new one. Missing or disabled accounts and malformed stored passwords still fail verification. Use `Zongsoft.Common.Randomizer.GenerateSecret` for random plaintext secrets.

## Scheduling

Plugins mount `ISchedulable` instances at `/Workbench/Scheduler/Schedulables`. `Scheduler` owns this collection, whose type is `Scheduler.SchedulableCollection`. Once the workbench is built, use `Scheduler.Schedulables` to enumerate tasks or look them up by stable name, ignoring case. Each task exposes its scheduling settings through `ISchedulable.Settings`.

`Scheduler.GetScheduler(options)` resolves the single registered `IScheduler<TOptions>` instance that accepts the supplied options, including contracts registered for a base class or interface. It throws `InvalidOperationException` if no scheduler matches or distinct instances match. Use the returned scheduler to submit the job.

`ScheduleAsync` returns an `IJobTicket` for an accepted job. `ticket.Identifier` identifies the job within the issuing scheduler. `ticket.GetJobAsync()` reads its current snapshot and returns `null` after cleanup. A recurring ticket continues to identify the registration across individual executions. Use `scheduler.Jobs.GetAsync(identifier)` for a lookup or `scheduler.Jobs.GetAsync(status, page)` to filter and page through jobs. Pass `page` by name to page through jobs without a status filter. For a one-off job, `GetNextOccurrence()` returns `null`. `JobResult.Failure` exposes failure details as `Zongsoft.Diagnostics.Failure`. A missing result or metric means the provider has no value to report.

The six values of `JobStatus` are `Unknown`, `Pending`, `Running`, `Succeed`, `Failed`, and `Deleted`. `Pending` covers waiting for a trigger, a worker, or a retry. `Deleted` applies while the provider retains the deleted job record.

## Service Registration

Use `ServiceCollectionExtension.Register` to register services from an assembly. Public types annotated with `[Service]` participate in automatic registration; implement `IServiceRegistration` when an application needs custom registrations. Registration failures propagate to the caller.

## Event Dispatch

Each event has one descriptor: use `EventDescriptor<TArgument>` for a single argument contract or non-generic `EventDescriptor` to declare multiple contracts. Single and collection handlers can share a plugin path, and local and remote delivery preserve the declared type. Use `RaiseAsync` to raise events and await their handlers. Bound event handlers must return an awaitable result. `EventExchanger` supports transaction-aware delivery, and applications can add conditions through `IFeatureProvider` or configure policies through `EventDispatcher.Pipeline`. See [event dispatch and ambient features](docs/event-dispatching.md).

## Data service write events

Explicitly register `DataServiceBase<TModel>.EventFilterBase` to reuse event data preparation and single/collection callbacks for insert, update, delete, upsert, and import. Business modules retain event declarations and publication; reads are excluded. See [data service write events](docs/data-service-events.md) for usage, Returning requirements, and input lifetime.

## Condition expressions

In Core 9.0.0 (in development), parse a filter once with `Zongsoft.Data.Condition.Expression` and bind a separate set of values for each query.

```csharp
var expression = Condition.Expression.Parse(
	"StoreId IN @Stores AND Amount BETWEEN (@Min~@Max)",
	ConditionBehaviors.IgnoreNullOrEmpty);

var criteria = expression.Bind(new Zongsoft.Collections.Parameters
{
	["Stores"] = new[] { 1, 3 },
	["Min"] = 100M,
	["Max"] = null,
});

var text = criteria.ToString("X");
var restored = Condition.Expression.Parse(text).Bind();
```

This produces `StoreId IN [1, 3] AND Amount >= 100M`. Parameter names are case insensitive. Supply every parameter even when ignoring null values. Missing parameters and incompatible values raise `DataArgumentException`. If all terms are omitted, `Bind()` returns `null`. Enforce mandatory access restrictions independently.

- `Parse` defaults to `ConditionBehaviors.None`. Pass a common behavior or a delegate that selects one per `Term`. Inspect `Terms` for fields, parameters and source spans. For diagnostics, call `ToString()` on `Term`, `Field` or `Parameter` to see a term summary, a full field path or a parameter reference. On failure, use the `Error.Offset`, `Length` and `Code` returned by `TryParse`.
- `IgnoreNull` skips null and `DBNull`. `IgnoreEmpty` skips blank strings and empty collections. Bind `IN` to a collection or supply individual values in `[@A, @B]`. If filtering removes every element, the term is omitted. Literal constants and parameters inside calculations and functions retain their values.
- With `IgnoreNull` disabled and `@Value` null, both `@Value = Approved` and `Approved = @Value` bind to `Approved = null`. The same rule applies to `!=`. Direct parameters on either side of `<`, `<=`, `>` or `>=` must have non-null values.
- `!Enabled` is logical NOT. `~Flags` is the bitwise complement. When upgrading to Core 9.0.0, change any C# use of `~Operand` for logical NOT to `!Operand`. In `BETWEEN (100~500)`, `~` separates the bounds. The X format writes `==` as `=` and `*=` as `LIKE`.
- `Operand.Count()` and `Operand.Count("*")` both count rows and format as `#COUNT(*)`. `Operand.Count("Details.*")` formats as `#COUNT(Details.*)`. Use `#COUNT(Details.* WHERE Canceled = false)` to filter related rows. `HasWildcard` is `true` for these row counts and `false` for aggregates over a field. Only row counts accept `*` in an aggregate. Backticks cannot turn it into a field name in an aggregate. Row counts ignore `DISTINCT`, so `#COUNT(DISTINCT Details.*)` formats as `#COUNT(Details.*)` after binding. A distinct count requires a field, as in `#COUNT(DISTINCT Id)`.
- Standalone aggregates and grouped projections use `DataAggregate`. A `null` or empty name and `*` count parent rows. `Details.*` counts directly related rows. All these forms set `HasWildcard` to `true`, require `Count` and ignore `distinct`. Specify a field to count distinct values, as in `DataAggregate.Count("Details.ProductId", true)`.
- `AND` binds more tightly than `OR`. Use `AND(Id = 17)` or `OR(Id = 17)` to preserve a single-item group. `LIKE` uses the supplied pattern. Escape special field names with backticks. Numeric suffixes such as `U`, `UL`, `L`, `F`, `D` and `M` and aliases such as `Date'2026-06-30'` specify the type of a literal.
- The framework JSON serializer writes `ICondition`, `Condition` and `ConditionCollection` as bound X-format strings. An empty root collection becomes JSON `null`. Unbound parameters, JSON objects and arrays are rejected on read. Keep the original template text for rebinding.

## Condition lookup

`Criteria.Transform` resolves each path segment against property names and aliases on the criteria model. Conditions on the same nested model accumulate. Non-strict mode skips unknown paths and keeps the remaining conditions. Strict mode throws a `DataArgumentException` for an unknown condition field. Its `Name` preserves the requested field path. Zongsoft.Web maps this exception to HTTP 400.

Criteria properties can use `Mixture<T>?` to receive a single value, an array or a range. Supported values include comparable numeric, date and enum types. Use `Range<T>?` for price, quantity and amount filters, with either boundary left empty for a one-sided range. An enum name list such as `Pending,Failed` produces an `IN` condition, and a single enum value produces an equality condition.

`Match` and `Find` locate the first condition with a matching field name, ignoring case and following depth-first collection order. `Matches` and `FindAll` include every matching condition, including nested collections. These methods search the condition tree; they do not evaluate its logic or infer a single field value. Matching an `IN` condition preserves its operator and collection value, and an `OR` branch remains searchable.

The `ConditionExtension` overloads accept `maxDepth`. Depth starts at zero and increases only when a nested collection changes the `AND`/`OR` combination; nesting the same combination does not increase depth. A positive limit excludes that depth and deeper levels, so `FindAll("Id", 1)` stays within the root combination. Zero and negative limits search all depths. `Matches` also accepts `maxCount`, which limits matches across the entire tree; zero and negative values mean unlimited.

Use `criteria.TryGetValue("Id", out object value)` or `criteria.TryGetValue<int>("Id", out var id)` when a consumer needs a definite equality constant. Only standalone conditions and AND chains qualify; OR branches, IN lists, ranges and expressions do not supply values. Constant operands are unwrapped. Repeated equality constants must agree under `Object.Equals`; conflicting constants return false, without guessing database conversions or collation. Strings and byte arrays remain single values. The generic overload converts only after determining the constant; null succeeds for reference and nullable types, but fails for non-nullable value types. These methods neither query the database nor change the condition tree.

```csharp
var criteria = Condition.Equal("TenantId", 17U) & Condition.In("BuildingId", new uint[] { 101, 102 });
criteria.TryGetValue<uint>("TenantId", out var tenantId); // true: 17
criteria.TryGetValue<uint>("BuildingId", out var buildingId); // false: multiple values
```

## Asynchronous data operations

In Core 9.0.0 (in development), `IDataAccessor.Mapping` exposes the mapping selected for the accessor. Create `new Mapping("Orders")` to register entities and commands directly. Each registered entity’s properties belong to its mapping. Import `Zongsoft.Data.Metadata` and call `property.GetTarget()` to resolve the final entity of a navigation property. Use `Mapping.Default` for the current environment’s unnamed mapping. `Mapping.Get("Orders")` returns `null` for an unknown name. See [Data mapping files](../Zongsoft.Data/README.md#mapping) for mapping and connection group selection.

`IDataAccessorProvider.GetAccessor(name)` returns a shared `IDataAccessor`. Data services and operation contexts expose their accessor through the `Accessor` property.

IDataAccessor and IDataService expose asynchronous database methods. Scalar and write operations return ValueTask; queries return IAsyncEnumerable<T>, with cancellation tokens last. Consume queries with await foreach; leaving enumeration early still releases reader resources. Use await using for accessors you own, and leave shared accessors to their owner.

When executing a named command, pass `new DataExecuteOptions { Strict = true }` to bind parameters by their declared names, directions, and types. `IDataExecuteOptions.Strict` defaults to `false` and is independent of the custom entries in `Parameters`.

`InsertManyAsync`, `UpsertManyAsync`, `UpdateManyAsync(key, items, ...)` on subservices, and `ImportAsync` on data accessors accept both in-memory collections and `IAsyncEnumerable<T>`. Event handlers accept a cancellation token and return ValueTask. Await database and network work inside handlers.

Use `UpdateAsync` to update rows that match a condition. On a subservice, `UpdateManyAsync` applies the parent key to each item, calls `UpdateAsync` for each item in one transaction, and disposes the input enumerator before committing. If reading or updating fails and disposal also fails, an `AggregateException` preserves the operation failure first and the disposal failure second. If rollback also fails, the outer aggregate contains that group and the rollback failure.

UpdateAsync uses TryGetValue to copy definite primary-key equality constants into the model. IN, range, inequality, expression, conflicting equality, and OR conditions do not supply a single key value. Both public and protected update entry points follow this rule. DeleteAsync passes the complete validated criteria to the data accessor without extracting a single key.

The Getted event for a single-record query exposes an already obtained Result snapshot; reading it never queries again. IPageable.Paginated completes before the first record is yielded, allowing pagination response metadata to be set in time. Template export awaits GetModelAsync to obtain its model.

State machines use `await using` and `await machine.RunAsync(state, description, cancellation)`. Wait for each run before starting the next or disposing the machine; disposal waits for state persistence and transaction completion.

`DataDictionary.GetDictionariesAsync<T>(items, cancellation)` converts an in-memory collection to an asynchronous sequence of data dictionaries. For asynchronous input, use `GetDictionariesAsync<T, TSource>(items, cancellation)`. To prepare each item, pass a `Func<IDataDictionary<T>, CancellationToken, ValueTask>` callback before the token. Enumeration awaits each callback in input order, skips null items, and does not buffer the entire collection.

### Command interceptors

Register an [`IDataInterceptor`](src/Data/IDataInterceptor.cs) with `accessor.Interceptors.Add(interceptor)`. Implement only the callbacks you need. Adding the same instance to the same collection again returns `false`. Call `Remove(interceptor)` to unregister the instance without disposing it.

Requests sharing the accessor can invoke the interceptor concurrently. Use `DataInterceptionContext.Context` to correlate commands from the same operation and `Parameters` to share state between callbacks for one command. See [registration and callback order](../Zongsoft.Data/README.md#command-interceptors).

## Data Validation and Result Processing

`ModelValidator` implements `IModelValidator` and provides independent synchronous and asynchronous model validation through `ModelValidator.Default`, without requiring a service-validator base class or an additional validation library. Models use `System.ComponentModel.DataAnnotations` attributes such as `Required` and `Range`, or implement `IValidatableObject`.

`ModelValidatorContext` holds the declared model type, original data, selected `Members`, and an optional `DataService`. `Members` is a case-insensitive set of names. It starts empty, which skips member rules; type attributes and model validation interfaces still run in stage order.

```csharp
public class Product
{
	[System.ComponentModel.DataAnnotations.Required]
	public string Name { get; set; }

	[System.ComponentModel.DataAnnotations.Range(1, 1000)]
	public int Quantity { get; set; }
}
```

```csharp
// Validate member rules for Quantity only; Name is not selected.
var context = new ModelValidatorContext(typeof(Product), new { Quantity = 3 })
{
	Members = { nameof(Product.Quantity) },
};
await ModelValidator.Default.ValidateAsync(context);

// Full member validation explicitly selects all descriptor members.
context.Members.UnionWith(Model.GetDescriptor<Product>().Properties.Select(property => property.Name));
```

`TryValidate(context, results)` and `TryValidateAsync(context, results, cancellation)` return validity and append standard `ValidationResult` entries to an optional collection. Overloads without a collection return validity only. `Validate` and `ValidateAsync` throw a standard `ValidationException` on failure, preserving the result and relevant original value. Business exceptions and cancellation propagate.

Use `new ModelValidatorContext(modelType, data)` for independent validation, `new ModelValidatorContext(modelType, data, serviceProvider)` for service resolution, or `new ModelValidatorContext(modelType, data, dataService)` to associate a data service. When explicitly passing a null third argument, use `serviceProvider: null` or `dataService: null` to select the overload.

- Validation runs member attributes, type attributes, then the model interface. A failed stage prevents later stages; the member stage can report failures for multiple members.
- Members follow `ModelDescriptor`: public writable fields and readable/writable properties are included; read-only and `ModelProperty(Ignored = true)` members are excluded. `JsonIgnore` and `SerializationMember(Ignored = true)` do not suppress data validation.
- `Members` only selects members supported by the descriptor; unknown or ignored names do not enable additional rules. Selected but missing members still undergo annotation validation using current or constructor-default values. Explicit `null` remains distinct from an omitted value. `Data.Contains(name)` checks presence using change tracking for `IModel`, key presence for dictionaries, and public members for ordinary objects.
- `ModelValidatorContext.GetContext(validationContext)` retrieves the current context. `Members.Contains(name)` checks selection, `Data.Contains(name)` checks data presence, and `States` supplies additional information. Optional `DataService` provides the current service and its `Accessor`, `Principal`, and `ServiceProvider`. Standard `ValidationContext.GetService()` uses `DataService.ServiceProvider` when available, otherwise the explicitly supplied `IServiceProvider`. The model interface runs once; its errors are not filtered by the member set.
- Dictionaries and anonymous objects are materialized using the declared type, populating only descriptor members selected by `Members`. Other properties retain constructor defaults; an empty set populates no members. The original dictionary is unchanged. An existing instance of the target model type is validated directly. Abstract classes and interfaces use dynamic models; ordinary classes need a parameterless constructor. Closed generic models are supported. The default validator does not query a database or recursively traverse nested objects.
- Synchronous entry points call synchronous rules without blocking on asynchronous rules. On .NET 11, asynchronous entry points support `AsyncValidationAttribute` and `IAsyncValidatableObject`, preferring the asynchronous model interface without also calling its synchronous counterpart. .NET 10 executes synchronous rules.
- Service validators can inherit `DataServiceValidatorBase` and override the protected `OnValidateAsync` overloads to adjust criteria or prepare ownership, tenant, and audit fields. The public `ValidateAsync` entry points are non-virtual. After the data hook completes, the base class validates inserts, updates, and upserts without requiring a call to the base hook. The base class assigns the current `DataService` and fills `Members` using the prepared Schema: inserts and upserts select all descriptor members in scope, while updates select only those present in the current data. Model failures become `DataArgumentException`. Generic validators can retain their interface forwarding methods.
- `IModelValidator`, `ModelValidator`, and `DataServiceValidatorBase` support `TryValidateAsync(context, cancellation)` without a result collection; the cancellation token is optional. Use `TryValidateAsync(context, results, cancellation)` to collect failures. A false result must append at least one failure when the collection is non-null. `DataServiceValidatorBase` delegates to `ModelValidator.Default` unless another implementation is supplied to its constructor. Its independent model-validation methods do not invoke business preparation hooks.
- An object implementing both `IDataServiceValidator` and `IModelValidator` must validate the model within the write scope after business preparation in its insert, update, and upsert validation entry points. Web can defer model validation for standard write actions to such services; implementing only `IDataServiceValidator` does not imply model validation.
- Service validation handles the supplied model data. It does not interpret database expressions, predict access-layer generated values, or turn mapping constraints into annotations. Business code explicitly handles rules requiring existing or related records. Asynchronous queries belong in asynchronous validation or service hooks; synchronous model validation must not block on them. Individual and batch writes use the service validation entry point; direct `IDataAccessor` calls and `ImportAsync` bypass it. Access-layer `ValidatorSuppressed` does not control service validation.

Implement `IDataValidator.ValidateAsync` for query conditions and `OnImportAsync`, `OnInsertAsync`, and `OnUpdateAsync` for field values. Field validation returns `DataValidatorResult`: `default` leaves the value unchanged; `HasValue = true` supplies a replacement, including `null`. Use `IDataValueBinder.BindAsync` when the replacement depends on the record being bound.

`Pageable.FilterAsync` and `MapAsync` accept asynchronous callbacks over `IAsyncEnumerable<T>`. They process items when enumerated, preserve paging information, and pass the enumeration cancellation token to the callback. A filter returns `Pageable.FilterResult<T>`: `Accepted = true` emits `Data`, including a replacement or `null`; `default` discards the item.

`IDataMutateContextBase.Returning` is owned by one delete, insert, update, or upsert operation. Filters add required columns before execution and read the current operation's rows after success. It is independent of `Options.Returning`: it does not replace that object, extend its columns, or expose additional fields through its rows. The engine combines the SQL projection and distributes separate results. Unsupported required kinds fail; driver limitations still apply. Keep both requests unchanged during execution. Import does not support Returning; service imports participate in the existing service-filter pipeline through their access context.

`Returning.Columns.TryGetValue(name, kind, out column)` looks up a column by case-insensitive name and `ReturningKind`. The overload without `kind`, or a null `kind`, uses the collection's fixed kind, falling back to `Older` when none is fixed. An empty name, incompatible kind, or missing column returns `false` with a default `column`.

`Returning.Rows.Populate(record)` reads the current `IDataRecord` and appends a row; it does not advance or dispose the reader. `Rows.AddRange(rows)` appends the contents of another row collection.

Rows resolve values by case-insensitive name and `ReturningKind`. Later changes to `Columns` do not change existing rows' name mappings. `Row[int]` and `Values` retain the positions of that row's values. `TryGetValue` returns `false` for missing columns and `true` with a `null` value for database nulls. Collections do not support concurrent mutation.

`row.ToDictionary(kind)` and `row.ToDictionary<T>(kind)` convert one row to `IDataDictionary` or `IDataDictionary<T>`. Explicitly select `ReturningKind.Older` or `ReturningKind.Newer`. Field names are case-insensitive and omit the `@Older` / `@Newer` suffix. Only available fields are included; nulls are preserved and missing fields are not filled with model defaults. Each conversion creates an independent dictionary container without deep-copying field values. Call `AsModel()` when a model is needed. `HasChanges` denotes field presence, not a comparison between old and new values.

`returning.Rows.ToDictionaries<T>(kind)` converts rows lazily; its non-generic overload returns non-generic dictionaries. It does not access the database, modify rows, or clear results. A row without available fields of the selected kind produces an empty dictionary; an empty collection produces an empty sequence. Each enumeration creates fresh dictionaries. Materialize once with `ToArray()` for a stable batch event argument. An undefined kind or a kind conflicting with a row's fixed kind throws `ArgumentOutOfRangeException`; collection conversion errors occur during enumeration.

```csharp
var deleted = options.Returning.Rows
	.ToDictionaries<Building>(ReturningKind.Older)
	.ToArray();
```

Here `options` belongs to a completed delete operation and `Building` is the caller's model. Operations append returned rows; when reusing options, capture the initial row count and select only rows added by the current operation.

## Transactions

Use `await using` with `Zongsoft.Data.Transaction`. Nested scopes share the root isolation level and database session. A root can enlist at most one session and cannot span data sources.

```csharp
await using var transaction = new Transaction();
transaction.OnRollbacked(() => DeleteFileAsync(path, CancellationToken.None));
await SavePostAsync(path, cancellation);
await transaction.CommitAsync(cancellation);
```

Here the file has already been written and closed. `DeleteFileAsync` returns a `ValueTask`. Delete the new file only on confirmed rollback. If the outcome is unknown, check the stored record through an independent session first.

- Await `CommitAsync` or `RollbackAsync`. Both return `Task`. Finish child scopes, dispose enumerators and return shared leases first. An open child blocks its parent and an active session blocks its root. An explicit attempt throws `InvalidOperationException` and can be retried after release.
- Commit checks cancellation before accepting the decision. Acceptance immediately restores the parent in the calling flow. Rejection keeps the current scope. Repeating a decision does not repeat the database operation. Avoid concurrent completion requests.
- A child commit ends its own scope. Rolling back or disposing an unfinished child sets `IsRollbackOnly` on the root. A subsequent root commit rolls back and reports failure. A caught business exception alone does not change the outcome.
- Disposal invalidates descendants and rolls back an unfinished scope. Await an explicit rollback to observe failure. If a cause is supplied, a failed rollback preserves both errors.

Read the root's `Context.Status` for `Active`, `Committed`, `Aborted` or `Undetermined`. `IsCompletionRequested` means a decision was accepted, `IsCompleted` includes notification completion and `IsEnlisted` records whether a database session joined.

Any active scope can register root callbacks returning `ValueTask`. Confirmed commits run `OnCommitted` in registration order. Confirmed rollbacks run `OnRollbacked` in reverse order. Then `OnCompleted(status => ...)` runs in registration order, including when the outcome is unknown. Notifications run outside the original transaction and can access data, start a transaction or raise events. Cleanup and callback errors are logged separately and leave confirmed outcomes intact.

## Application Lifetime

`ApplicationContext` participates in the host's awaited startup and shutdown phases. `Exit()` and `Exit(exitCode)` request host shutdown; they do not terminate the process. `DisposeAsync()` waits for owned worker cleanup before releasing context resources. Application builders expose `BuildAsync()` so initialization failure can await asynchronous disposal. Container-resolved initializers and borrowed service-provider views retain their original owner.

## Terminal Input

`ITerminal.Input` uses `TextReader`, accepting `StreamReader` and `StringReader` directly. `Terminal.Console.Input` provides shared line input with process lifetime: only one caller can wait, and cancellation preserves the read and its result for a subsequent call. Executors do not dispose input. Injected readers follow their own cancellation and ownership contracts. See [Terminal input](docs/terminal-input.md).

`ITerminalExecutor` runs its command loop through three `RunAsync` overloads and returns the exit code when the loop ends. Callers must await the task.

`ITerminal.Abort()` synchronously notifies interruption and returns whether it was handled; it does not stop the executor or process. Hosts own process-signal policy. Core registers no global console signal handlers.

## Logging

Synchronous methods such as `Error(...)`, `Log(...)`, and `Flush()` invoke loggers immediately and return without waiting for asynchronous work. `Logging` does not buffer records or track outstanding operations. Logger failures are observed but are not propagated to synchronous callers; each logger owns its buffering, completion, and failure reporting.

Use awaited asynchronous methods when completion or error propagation is required. `FlushAsync()` delegates to the registered loggers and does not wait for earlier unawaited logging calls. Before releasing loggers, stop producing records, await owned asynchronous logging operations, and await `FlushAsync()`. A logger's processing completion does not necessarily mean persistence.

## Periodic Work

`Common.Timer` executes its constructor callback serially and accepts a `TimeProvider`. `Start()` schedules periodic execution. Startup, stopping, and disposal accept no cancellation tokens. `Stop()` requests internal cancellation without waiting for callbacks or cleanup; `StopAsync()` waits for shutdown. `Dispose()` permanently closes the timer without waiting, while `DisposeAsync()` awaits cleanup even after synchronous disposal. Callers must avoid using business operations after disposal or awaiting completion from within the same run. `Failed` reports run failures, and `Stopped` reports that the callback and resource cleanup have ended. Asynchronous stopping and disposal wait for notifications to return and propagate run and notification failures. See [Asynchronous periodic timers](docs/timers.md).

[`Spooler<T>`](docs/spoolers.md) serializes batch callbacks triggered by a period, a full-buffer write, or an explicit flush. It supports consuming enumeration and inheritance. `PutAsync` admits data; `FlushAsync` waits for an active flush and processes remaining data once. Disposal is asynchronous: `DisposeAsync` stops admission and waits for active flushes and cleanup without draining the buffer. Periodic errors raise `Failed` and propagate from asynchronous disposal; the buffer does not write logs.

Both constructors accept an optional `TimeProvider`. The `Zongsoft.Caching.Spooler` meter exposes admission, queue, flush duration, full-buffer wait, and failure metrics for application-selected export. `FileLogger` supports only asynchronous disposal and releases its resources after active file writes finish.

## Communication Lifetimes

Await `StartAsync`, `StopAsync`, `PauseAsync` and `ResumeAsync` on workers. `Enabled` controls whether startup is allowed; changing it does not stop an active worker. Check `CanPauseAndContinue` before requesting pause or resume. A successfully stopped worker can start again; a disposed worker cannot.

Use `await using` or await `DisposeAsync` for owned workers, listeners, queues, pollers and distributed locks. Container-owned services are released by their container. Await channel closure through `CloseAsync`; a closed channel cannot be reopened. Lifecycle callbacks must not wait for their own shutdown or disposal.

Read request responses with `await foreach` over `IRequestToken.GetResponsesAsync`. Await message confirmation through `Message.AcknowledgeAsync`; a completed handler does not automatically imply confirmation.

Worker commands accept `--timeout` to limit waiting. The default is five seconds, non-positive values use five seconds, and the maximum is thirty seconds. A timeout raises `TimeoutException` while the worker operation continues.

The Windows `shell` command waits for process exit and redirected output. Its timeout defaults to one second; non-positive values use thirty seconds. A timeout returns `-1`, and caller cancellation propagates. Neither terminates the launched process.

## Repository Layout

```text
Zongsoft.Core/
  src/               Main library source code.
  test/unit/         xUnit unit tests.
  test/integration/  Separate terminal input and process integration tests.
  samples/           Console samples for MemoryCache, Spooler, Superviser, and EventExchanger.
  benchmark/         BenchmarkDotNet benchmarks for reflection, data model helpers, and Spooler batching.
```

## Build and Test

```powershell
dotnet restore Zongsoft.Core.slnx
dotnet build Zongsoft.Core.slnx -c Release
dotnet test test/unit/Zongsoft.Core.Tests.csproj -c Release
```

The repository also includes a Cake script:

```powershell
dotnet cake build.cake --target=test --compilation=Release
```

The main solution and the default Cake target run only `test/unit`. Run [integration tests](test/integration/README.md) explicitly:

```powershell
dotnet test test/integration/Zongsoft.Core.Tests.slnx -c Release -p:GeneratePackageOnBuild=false
# Or: dotnet cake build.cake --target=integration-test --compilation=Release
```

## Samples

The `samples` directory contains small console applications that exercise real APIs from this package:

- `memorycache`
  > `MemoryCache`, expiration scanning, limit handling, and terminal output.
- `spooler`
  > `Spooler<T>` batching under high write volume.
- [Collector supervision](samples/superviser/README.md)
  > Use `Superviser<T>` and `Supervisable<T>` to monitor collectors in one process. Try independent heartbeats, inactivity detection, error limits and cancellation by key. The sample can reconnect and register a collector again after failure or inactivity.
- `eventexchanger`
  > `EventExchanger` channels and application context integration.

## License

Zongsoft.Core is released under the [MIT](https://github.com/Zongsoft/framework/blob/main/LICENSE) license.

## Identifiers

Typed identifiers support logical names, CLR types, composite keys, business codes, display metadata and registered shorthand. String/span parsing, JSON and TypeConverter share one protocol. See [Identifiers](docs/identifiers.md).
