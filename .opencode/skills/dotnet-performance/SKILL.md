---
name: dotnet-performance
description: "Use when asked to \"benchmark\" a hot path, investigate a \"slow endpoint\", or \"reduce allocations\" in ArggonStores; requires measurement first with BenchmarkDotNet, counters, traces, or gcdumps before any optimization claim."
---

# .NET performance — ArggonStores

No profile, no optimization. No before/after numbers, no speedup claim.
Today there is no benchmark project in the solution (measured:
`rg BenchmarkDotNet` over csproj/props exits 1) and no allocation baseline
exists, so the first performance change on any path is the measurement.

## Measurement-first protocol

1. **Reproduce**: name the workload (POS checkout lines, marketplace search, pricing/tax calc), the input size, and the environment (Linux container, SDK 11.0.101 user-local, hardware). A "slow endpoint" without a workload shape is not reproducible yet.
2. **Budget before changing**: write the target next to the measurement — mean latency, allocated bytes/op, Gen0 collections/op. Budgets are per-path decisions recorded with the change, not global folklore.
3. **Baseline**: run the current code through the harness below and keep the full table/artifact.
4. **Profile to the limiter**: CPU? allocations/GC? DB round-trips? lock contention? For endpoints, trace the EF query to execution first (count operations, check `Queryable` vs `Enumerable` binding) — a slow DB dominates most C# micro-optimizations.
5. **Change one lever**, re-run the identical harness, report the delta as a distribution, not a single run.
6. **Keep the harness**: a before/after claim without a rerunnable benchmark, counter capture, or trace artifact is unverified and must be labelled as such.

## BenchmarkDotNet methodology

- Jobs pin how a benchmark runs: `Dry` for smoke checks only, `ShortRun`/`LongRun` for publishable numbers (upstream `Job.ShortRun`/`LongRun` presets). Never publish a one-off `Stopwatch` timing from a developer laptop.
- A benchmark result is a **distribution**: report Mean, StdDev, and confidence intervals (`StatisticColumn.Mean`, `StatisticColumn` family), input sizes, and iteration counts. Best-of-N single values hide variance under concurrent POS load.
- Add `[MemoryDiagnoser]` **explicitly** — it is cross-platform and built-in but **not enabled by default**; without it there are no Allocated/Gen0 columns and allocation regressions pass unnoticed. Prove it ran: the output table must show Allocated/Gen0.
- Pin runtime moniker and job characteristics so nightly/CI runs are comparable across machines.
- Diagnoser limits on Linux: JIT Stats, ETW, and Hardware Counter diagnosers are Windows-only (`BenchmarkDotNet.Diagnostics.Windows`) — do not promise them on the Linux/Docker hosts. `EventPipeProfiler` and `MemoryDiagnoser` are the cross-platform options; PerfView/Visual Studio profiler workflows are non-applicable here.

## Live-process diagnostics on Linux (in this order)

1. `dotnet-counters monitor` — first-level check: CPU, exception rate, GC/heap counters published via `EventCounter`/`Meter`. Suspicious counters justify deeper capture; normal counters redirect the investigation.
2. `dotnet-trace collect --process-id <PID> --providers Microsoft-Windows-DotNETRuntime` — the default CPU/event profiler on Unix (the provider name is historic; EventPipe is cross-platform). Escalate to PerfCollect only when `dotnet-trace` cannot handle the case.
3. `dotnet-gcdump collect` — heap object counts/roots when a leak is suspected, instead of restarting containers blindly. Compare before/after gcdumps, do not eyeball one.
4. `dotnet-monitor` HTTP API/triggers for always-on collection (for example a dump on sustained high CPU) where production hosts allow it.
5. Note: the pinned `dotnet/diagnostics` instruction files are stale pointers to learn.microsoft.com; command shapes above are the workflow, the learn pages are the current reference.

## Allocation reduction — only after a profile shows allocations matter

- `ArrayPool<T>.Shared`: rent with `Rent(minimumLength)`, return **exactly once** with `Return(array, clearArray)` in a `finally` (clear when the buffer held sensitive data). Never return a rented array twice or leak it on an exception path.
- `MemoryPool<T>.Shared`: prefer `Rent` returning a disposable `IMemoryOwner<T>` for streaming/bulk paths; dispose the owner on every path.
- `Span<T>`/`ReadOnlySpan<T>` for parsers (barcodes, SKUs, JSON payloads): pass spans instead of substrings/copies. `Span` is a `ref struct` — it cannot be stored in fields or captured into state machines; store `Memory<T>` there instead.
- `stackalloc`: only small, bounded sizes independent of input length. Unbounded `stackalloc` sized from user input is a stack-overflow defect; above a small bound, rent from `ArrayPool` instead. Re-measure; stackalloc inside loops accumulates per iteration.
- `FrozenDictionary`/`FrozenSet`: build once at startup for read-mostly static maps (tax rates, payment-method tables, category maps, SKU/feature allowlists) and share the frozen instance. Never freeze per-request or for mutable per-tenant data.
- `SearchValues`: build **one static instance** per repeated search set (delimiters, validation alphabets, token separators) and reuse it; do not rescan with `IndexOfAny` per call.
- JSON source generation: one sealed shared `JsonSerializerOptions` per contract plus a `JsonSerializerContext` for checkout/order DTOs. Compatibility trap: a generated context silently falls back when options carry custom converters/encoder (`Converters.Count == 0` required) — verify the context is actually used.
- `[GeneratedRegex]`: partial methods on a `partial` class instead of `new Regex` on hot paths (barcode/email/SKU validation). Casing behavior is compile-time for generated regexes vs runtime for `Regex` — pin the TFM before relying on `IgnoreCase`.
- Types/collections: `sealed` for classes not designed for inheritance, `readonly struct` for small by-value types (`Memory<T>`, `ValueTask`), `readonly` fields for injected `TimeProvider`/options. These are hygiene, not measured wins — do not claim a speedup for them without numbers.

## Async rules

- `TimeProvider`: inject it for expiry, reservation, session, and debounce logic; production registers `TimeProvider.System` (`ServiceCollectionExtensions.cs:152` `TryAddSingleton`, Web `Program.cs:111`); tests fake it with `Microsoft.Extensions.TimeProvider.Testing` 11.1.0 (measured in `Directory.Packages.props`). New seams in production code are opt-in per change — do not sweep-replace `DateTime.Now`/`DateTime.UtcNow` call sites without measuring/counting them first (grep, paste the count).
- `ValueTask`: return it only for usually-synchronous hot paths (cache/repository lookups). Await it **once, immediately**; never cache it, store it, await it twice, or hand it to multiple consumers — extract `AsTask()` when caching/multicasting is needed. (The many `ValueTask DisposeAsync` implementations in Blazor are the `IAsyncDisposable` framework pattern, not a performance claim.)
- `IAsyncEnumerable<T>` with a `CancellationToken` for streaming (catalog/order history) so disconnected clients stop server work.
- `ConfigureAwait`: library code (Domain/Application/Infrastructure/Shared) uses `ConfigureAwait(false)` / `ConfigureAwaitOptions.None`. ASP.NET Core app code has no `SynchronizationContext`, so the same default applies. Blazor UI code that must resume on the dispatcher uses `ContinueOnCapturedContext` / `ConfigureAwait(true)` explicitly. Trap: `ConfigureAwaitOptions.SuppressThrowing` is `Task`-only, not `Task<T>` — do not copy it onto generic awaits.

## GC and observability settings

- Server GC is a distinct runtime mode from workstation GC. Validate the **effective** GC configuration of the deployed Linux/Docker API host (runtimeconfig/env) under concurrent POS load before tuning anything; do not assume workstation-GC tuning transfers, and do not change GC settings without a counters/trace capture before and after.
- Emit `Activity` spans around checkout/payment/marketplace operations where POS-to-API correlation matters; centralize `Meter` creation through `IMeterFactory` (cached by name/version/tags, disposed with the factory) for order rates, latency, and payment failures instead of scattering counters per handler. Legacy `EventCounter.WriteMetric` is acceptable for queue-depth/sync-lag gauges. Baseline files cite no central Activity/Meter evidence today (S57 gap) — grep before asserting any existing instrumentation.
- EF lever order for a slow endpoint: no-tracking projections, bounded lists, batch instead of per-item queries, explicit split/single query, set-based `ExecuteUpdate` for atomic stock increments — each with query counts, before C# allocation work. DbContext pooling only when a tenant-safe factory (tenant injected per rental, never in `OnConfiguring`) is measured faster on POS-shaped queries; it is orthogonal to Npgsql connection pooling.

## When NOT to optimize

- [ ] No baseline measurement, or the "slowness" is a single anecdotal run.
- [ ] The hot spot is cold code (startup-only, admin-only, error paths) — keep it readable.
- [ ] The limiter is the database/network and the change shaves C# allocations.
- [ ] The change breaks an API, adds a cache invalidation surface, or trades correctness (money/stock) for microseconds.
- [ ] Numbers come from a different OS, container, or input size than production (Windows-only diagnosers, laptop-only runs).
- [ ] The optimization needs a new dependency or pattern (pooling, compiled models/queries) whose benefit is unmeasured on this hardware — compiled models only when startup is measurably slow; dynamic optional-filter queries cannot be precompiled at all.

## Reporting a result

Every performance claim in a report or PR states: workload and size, environment, harness and job (or counter/trace/gcdump command), diagnosers enabled, Mean/StdDev/CI (or counter deltas), Allocated/Gen0 when allocations are claimed, and before/after tables side by side. Anything measured less formally is labelled **inferred** or **unverified**, never a speedup.

## Sources

- https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Private.CoreLib/src/System/Buffers/ArrayPool.cs
- https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Memory/src/System/Buffers/MemoryPool.cs
- https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Collections.Immutable/src/System/Collections/Frozen/FrozenDictionary.cs
- https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Private.CoreLib/src/System/SearchValues/SearchValues.cs
- https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Text.Json/src/System/Text/Json/Serialization/JsonSerializerContext.cs
- https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Text.RegularExpressions/src/System/Text/RegularExpressions/GeneratedRegexAttribute.cs
- https://github.com/dotnet/BenchmarkDotNet/blob/a2905acba67ef37232df8681fc765849ee64f2b0/src/BenchmarkDotNet/Jobs/Job.cs
- https://github.com/dotnet/BenchmarkDotNet/blob/a2905acba67ef37232df8681fc765849ee64f2b0/docs/articles/configs/diagnosers.md
- https://github.com/dotnet/performance/blob/f1347007367b9341a4c97063aa663eea77656612/docs/microbenchmark-design-guidelines.md
- https://github.com/dotnet/performance/blob/f1347007367b9341a4c97063aa663eea77656612/docs/profiling-workflow-dotnet-runtime.md
- https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Private.CoreLib/src/System/Threading/Tasks/ValueTask.cs
- https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/Common/src/System/TimeProvider.cs
- https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Diagnostics.DiagnosticSource/src/System/Diagnostics/Metrics/IMeterFactory.cs
- https://github.com/dotnet/dotnet-monitor/blob/8bec8272e2d6aae2be74ca556caff74c88e4df40/README.md
