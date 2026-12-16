# A4 — Runtime + Performance

Scope: dotnet/runtime, dotnet/performance, dotnet/BenchmarkDotNet, dotnet/diagnostics, dotnet/dotnet-monitor. Focus: allocation, ArrayPool/MemoryPool, Span/Memory, sealed/readonly struct, FrozenDictionary/Set, SearchValues, JSON+regex source gen, TimeProvider, IAsyncEnumerable, ValueTask, ConfigureAwait, GC/server GC, Activity/Meter/IMeterFactory, EventCounters, BenchmarkDotNet methodology, counters/trace/gcdump.

## Sources

- dotnet/runtime branch `main` pinned SHA `7747f06aae60fb12649e978ed981c7e7db39b4e5` https://github.com/dotnet/runtime/tree/7747f06aae60fb12649e978ed981c7e7db39b4e5
- dotnet/performance branch `main` pinned SHA `f1347007367b9341a4c97063aa663eea77656612` https://github.com/dotnet/performance/tree/f1347007367b9341a4c97063aa663eea77656612
- dotnet/BenchmarkDotNet branch `master` pinned SHA `a2905acba67ef37232df8681fc765849ee64f2b0` https://github.com/dotnet/BenchmarkDotNet/tree/a2905acba67ef37232df8681fc765849ee64f2b0
- dotnet/diagnostics branch `main` pinned SHA `6af4ee4ccef5899e38e4a0f522b38ec0c850c612` https://github.com/dotnet/diagnostics/tree/6af4ee4ccef5899e38e4a0f522b38ec0c850c612
- dotnet/dotnet-monitor branch `main` pinned SHA `8bec8272e2d6aae2be74ca556caff74c88e4df40` https://github.com/dotnet/dotnet-monitor/tree/8bec8272e2d6aae2be74ca556caff74c88e4df40

Method: `gh api` for default-branch SHAs, `curl`/raw.githubusercontent at pinned SHA for files under /tmp/opencode/dotnet-research/a4/; no full runtime clone.

## Findings

### 1. ArrayPool.Shared avoids per-request array allocation
source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Private.CoreLib/src/System/Buffers/ArrayPool.cs
path: src/libraries/System.Private.CoreLib/src/System/Buffers/ArrayPool.cs
quote:
>     public abstract class ArrayPool<T>
>         public static ArrayPool<T> Shared => s_shared;
why: POS checkout and marketplace search hot paths in ArggonStores should rent and return buffers instead of allocating new arrays per request to cut Gen0 pressure.
applies_to: repo-wide

### 2. ArrayPool.Rent/Return contract requires returning rented buffers
source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Private.CoreLib/src/System/Buffers/ArrayPool.cs
path: src/libraries/System.Private.CoreLib/src/System/Buffers/ArrayPool.cs
quote:
>         public abstract T[] Rent(int minimumLength);
>         public abstract void Return(T[] array, bool clearArray = false);
why: ArggonStores services that rent buffers must return them exactly once or the POS and API pools will lose reuse and allocate replacements.
applies_to: src/api, src/shared

### 3. MemoryPool.Shared rents IMemoryOwner blocks
source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Memory/src/System/Buffers/MemoryPool.cs
path: src/libraries/System.Memory/src/System/Buffers/MemoryPool.cs
quote:
>         public static MemoryPool<T> Shared => s_shared;
>         public abstract IMemoryOwner<T> Rent(int minBufferSize = -1);
why: ArggonStores should prefer MemoryPool over raw arrays where owners must be disposed, avoiding leaked rented arrays in streaming and bulk import paths.
applies_to: src/api/ArggonStores.Infrastructure, src/api/ArggonStores.Api

### 4. Span is a readonly ref struct over contiguous memory
source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Private.CoreLib/src/System/Span.cs
path: src/libraries/System.Private.CoreLib/src/System/Span.cs
quote:
>     public readonly ref struct Span<T>
why: ArggonStores parsers for barcodes, SKUs, and JSON payloads should pass ReadOnlySpan instead of substrings or copies to avoid allocations on POS scans.
applies_to: repo-wide

### 5. Memory is a readonly struct and not byref-like
source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Private.CoreLib/src/System/Memory.cs
path: src/libraries/System.Private.CoreLib/src/System/Memory.cs
quote:
>     /// Unlike <see cref="Span{T}"/>, it is not a byref-like type.
>     public readonly struct Memory<T> : IEquatable<Memory<T>>
why: ArggonStores async and queued marketplace flows should store Memory<T> in fields and state machines where Span<T> cannot be stored.
applies_to: repo-wide

### 6. FrozenDictionary.ToFrozenDictionary freezes read-mostly maps
source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Collections.Immutable/src/System/Collections/Frozen/FrozenDictionary.cs
path: src/libraries/System.Collections.Immutable/src/System/Collections/Frozen/FrozenDictionary.cs
quote:
>         public static FrozenDictionary<TKey, TValue> ToFrozenDictionary<TKey, TValue>(this IEnumerable<KeyValuePair<TKey, TValue>> source, IEqualityComparer<TKey>? comparer = null)
>             where TKey : notnull =>
>             GetExistingFrozenOrNewDictionary(source, comparer, out Dictionary<TKey, TValue>? uniqueValues) ??
why: ArggonStores tax rates, payment-method tables, and marketplace category maps that change rarely should be frozen once at startup for fast lock-free reads.
applies_to: src/api/ArggonStores.Application, src/api/ArggonStores.Infrastructure

### 7. FrozenSet.Create/ToFrozenSet freezes allowlists and tags
source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Collections.Immutable/src/System/Collections/Frozen/FrozenSet.cs
path: src/libraries/System.Collections.Immutable/src/System/Collections/Frozen/FrozenSet.cs
quote:
>         public static FrozenSet<T> ToFrozenSet<T>(this IEnumerable<T> source, IEqualityComparer<T>? comparer = null) =>
>             GetExistingFrozenOrNewSet(source, comparer, out HashSet<T>? newSet) ??
>             CreateFromSet(newSet!);
why: ArggonStores allowlists for SKUs, seller categories, and feature flags should be FrozenSet instances so hot POS lookups avoid dictionary churn and locks.
applies_to: repo-wide

### 8. SearchValues.Create optimizes repeated search sets
source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Private.CoreLib/src/System/SearchValues/SearchValues.cs
path: src/libraries/System.Private.CoreLib/src/System/SearchValues/SearchValues.cs
quote:
>     /// SearchValues are optimized for situations where the same set of values is frequently used for searching at runtime.
>         public static SearchValues<byte> Create(params ReadOnlySpan<byte> values)
why: ArggonStores should build one SearchValues instance for delimiters, validation alphabets, and query token separators instead of scanning with IndexOfAny per call.
applies_to: repo-wide

### 9. JsonSerializerContext is the source-generated metadata base
source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Text.Json/src/System/Text/Json/Serialization/JsonSerializerContext.cs
path: src/libraries/System.Text.Json/src/System/Text/Json/Serialization/JsonSerializerContext.cs
quote:
>     public abstract partial class JsonSerializerContext : IJsonTypeInfoResolver, IBuiltInJsonTypeInfoResolver
why: ArggonStores DTOs for checkout, orders, and marketplace listings should use a source-generated JsonSerializerContext to avoid reflection cost and trim issues in Docker images.
applies_to: src/api, src/shared/ArggonStores.Shared

### 10. JsonSerializerOptions is sealed
source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Text.Json/src/System/Text/Json/Serialization/JsonSerializerOptions.cs
path: src/libraries/System.Text.Json/src/System/Text/Json/Serialization/JsonSerializerOptions.cs
quote:
>     public sealed partial class JsonSerializerOptions
why: ArggonStores should treat JsonSerializerOptions as a single shared sealed configuration per endpoint contract rather than subclassing or mutating it per request.
applies_to: src/api/ArggonStores.Api

### 11. GeneratedRegexAttribute generates regex at compile time
source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Text.RegularExpressions/src/System/Text/RegularExpressions/GeneratedRegexAttribute.cs
path: src/libraries/System.Text.RegularExpressions/src/System/Text/RegularExpressions/GeneratedRegexAttribute.cs
quote:
> /// Instructs the System.Text.RegularExpressions source generator to generate an implementation of the specified regular expression.
> public sealed class GeneratedRegexAttribute : Attribute
why: ArggonStores barcode, email, and SKU validation should use [GeneratedRegex] partial methods instead of constructing Regex on the POS hot path.
applies_to: repo-wide

### 12. TimeProvider abstracts the system clock
source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/Common/src/System/TimeProvider.cs
path: src/libraries/Common/src/System/TimeProvider.cs
quote:
>     public abstract class TimeProvider
>         public static TimeProvider System { get; } = new SystemTimeProvider();
why: ArggonStores expiry, reservation timeouts, and POS session logic should inject TimeProvider so tests can fake time and production uses TimeProvider.System.
applies_to: repo-wide

### 13. ValueTask is a readonly struct awaitable
source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Private.CoreLib/src/System/Threading/Tasks/ValueTask.cs
path: src/libraries/System.Private.CoreLib/src/System/Threading/Tasks/ValueTask.cs
quote:
>     public readonly struct ValueTask : IEquatable<ValueTask>
why: ArggonStores high-frequency repository and cache lookups that usually complete synchronously should return ValueTask to avoid Task allocations per POS transaction.
applies_to: src/api/ArggonStores.Application, src/api/ArggonStores.Infrastructure

### 14. ValueTask instances are meant to be awaited directly, not cached
source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Private.CoreLib/src/System/Threading/Tasks/ValueTask.cs
path: src/libraries/System.Private.CoreLib/src/System/Threading/Tasks/ValueTask.cs
quote:
>     /// <see cref="ValueTask"/> instances are meant to be directly awaited.  To do more complicated operations with them, a <see cref="Task"/>
>     /// should be extracted using <see cref="AsTask"/>.  Such operations might include caching a task instance to be awaited later,
>     /// Once the result of a <see cref="ValueTask"/> instance has been retrieved, do not attempt to retrieve it again.
why: ArggonStores must await each ValueTask once and immediately or extract a Task, because re-awaiting a pooled ValueTask in checkout code corrupts results.
applies_to: repo-wide

### 15. IAsyncEnumerable exposes asynchronous iteration with cancellation
source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Private.CoreLib/src/System/Collections/Generic/IAsyncEnumerable.cs
path: src/libraries/System.Private.CoreLib/src/System/Collections/Generic/IAsyncEnumerable.cs
quote:
>     public interface IAsyncEnumerable<out T>
>         IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default);
why: ArggonStores marketplace catalog and order-history streaming should use IAsyncEnumerable with a CancellationToken so disconnected POS clients stop server work promptly.
applies_to: src/api/ArggonStores.Api, src/api/ArggonStores.Application

### 16. ConfigureAwaitOptions.None matches ConfigureAwait(false)
source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Private.CoreLib/src/System/Threading/Tasks/ConfigureAwaitOptions.cs
path: src/libraries/System.Private.CoreLib/src/System/Threading/Tasks/ConfigureAwaitOptions.cs
quote:
>         /// <see cref="Task.ConfigureAwait(ConfigureAwaitOptions)"/> with a <see cref="None"/> argument behaves
>         /// identically to using <see cref="Task.ConfigureAwait(bool)"/> with a <see langword="false"/> argument.
>         None = 0x0,
why: ArggonStores ASP.NET Core services have no SynchronizationContext, so library code should use ConfigureAwait(false) / None to avoid unnecessary context capture on thread-pool continuations.
applies_to: src/api, src/shared

### 17. ConfigureAwaitOptions.ContinueOnCapturedContext matches ConfigureAwait(true)
source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Private.CoreLib/src/System/Threading/Tasks/ConfigureAwaitOptions.cs
path: src/libraries/System.Private.CoreLib/src/System/Threading/Tasks/ConfigureAwaitOptions.cs
quote:
>         /// <see cref="Task.ConfigureAwait(ConfigureAwaitOptions)"/> with a <see cref="ContinueOnCapturedContext"/> argument
>         /// behaves identically to using <see cref="Task.ConfigureAwait(bool)"/> with a <see langword="true"/> argument.
>         ContinueOnCapturedContext = 0x1,
why: ArggonStores Blazor POS UI code that must resume on the dispatcher should explicitly use ContinueOnCapturedContext instead of relying on ambient context capture.
applies_to: src/blazor/ArggonStores.Web

### 18. Server GC is a compile-time/runtime mode distinct from workstation GC
source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/coreclr/gc/gc.cpp
path: src/coreclr/gc/gc.cpp
quote:
> #ifdef SERVER_GC
> namespace SVR {
> #else // SERVER_GC
why: ArggonStores Docker API hosts should validate server GC settings for concurrent POS load via runtime config rather than assuming workstation GC tuning transfers.
applies_to: repo-wide

### 19. Activity is a disposable distributed-tracing span type
source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Diagnostics.DiagnosticSource/src/System/Diagnostics/Activity.cs
path: src/libraries/System.Diagnostics.DiagnosticSource/src/System/Diagnostics/Activity.cs
quote:
>     public partial class Activity : IDisposable
>         private static readonly ActivitySource s_defaultSource = new ActivitySource(string.Empty);
why: ArggonStores should emit Activities around checkout, payment, and marketplace seller operations so POS-to-API traces correlate end to end.
applies_to: src/api, src/blazor

### 20. Meter creates and tracks instruments
source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Diagnostics.DiagnosticSource/src/System/Diagnostics/Metrics/Meter.cs
path: src/libraries/System.Diagnostics.DiagnosticSource/src/System/Diagnostics/Metrics/Meter.cs
quote:
>     /// Meter is the class responsible for creating and tracking the Instruments.
>     public class Meter : IDisposable
why: ArggonStores should centralise meters for orders per minute, POS latency, and payment failures instead of scattering counters across handlers.
applies_to: src/api/ArggonStores.Api, src/api/ArggonStores.Infrastructure

### 21. IMeterFactory caches meters by name, version, and tags
source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Diagnostics.DiagnosticSource/src/System/Diagnostics/Metrics/IMeterFactory.cs
path: src/libraries/System.Diagnostics.DiagnosticSource/src/System/Diagnostics/Metrics/IMeterFactory.cs
quote:
>     /// - Attaching the factory instance as a scope to the Meter constructor for all created Meter objects.
>     /// - Storing created meters in a cache and returning a cached instance if a meter with the same parameters (name, version, and tags) is requested.
>     /// - Disposing of all cached Meter objects upon factory disposal.
why: ArggonStores hosted services and scoped handlers should obtain meters from IMeterFactory so repeated creation does not duplicate instruments or leak meters.
applies_to: repo-wide

### 22. EventCounter.WriteMetric publishes sampled values
source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Private.CoreLib/src/System/Diagnostics/Tracing/EventCounter.cs
path: src/libraries/System.Private.CoreLib/src/System/Diagnostics/Tracing/EventCounter.cs
quote:
>         public void WriteMetric(float value)
>         {
>             Enqueue((double)value);
why: ArggonStores legacy EventSource-based health checks can publish queue depth and POS sync lag with WriteMetric for dotnet-counters without adding a metrics stack.
applies_to: src/api/ArggonStores.Infrastructure

### 23. BenchmarkDotNet Job presets include ShortRun and LongRun
source: https://github.com/dotnet/BenchmarkDotNet/blob/a2905acba67ef37232df8681fc765849ee64f2b0/src/BenchmarkDotNet/Jobs/Job.cs
path: src/BenchmarkDotNet/Jobs/Job.cs
quote:
>         public static readonly Job ShortRun = new Job(nameof(ShortRun), RunMode.Short).Freeze();
>         public static readonly Job MediumRun = new Job(nameof(MediumRun), RunMode.Medium).Freeze();
>         public static readonly Job LongRun = new Job(nameof(LongRun), RunMode.Long).Freeze();
why: ArggonStores perf tests should use Dry for smoke checks and ShortRun/LongRun for publishable numbers rather than one-off Stopwatch timings on a developer laptop.
applies_to: repo-wide

### 24. A BenchmarkDotNet job describes how to run a benchmark
source: https://github.com/dotnet/BenchmarkDotNet/blob/a2905acba67ef37232df8681fc765849ee64f2b0/docs/articles/configs/jobs.md
path: docs/articles/configs/jobs.md
quote:
> Basically, a *job* describes how to run your benchmark. Practically, it's a set of characteristics which can be specified. You can specify one or several jobs for your benchmarks.
why: ArggonStores CI benchmarks must pin job characteristics such as runtime moniker and iteration counts so POS regressions are comparable across nightly runs.
applies_to: repo-wide

### 25. MemoryDiagnoser is not enabled by default
source: https://github.com/dotnet/BenchmarkDotNet/blob/a2905acba67ef37232df8681fc765849ee64f2b0/docs/articles/configs/diagnosers.md
path: docs/articles/configs/diagnosers.md
quote:
> - GC and Memory Allocation (`MemoryDiagnoser`) which is cross platform, built-in and **is not enabled by default anymore**.
>   Please see Adam Sitnik's [blog post](https://adamsitnik.com/the-new-Memory-Diagnoser/) for all the details.
why: ArggonStores allocation benchmarks must explicitly add MemoryDiagnoser, otherwise Gen0 and Allocated columns will be missing and allocation regressions will pass unnoticed.
applies_to: repo-wide

### 26. StatisticColumn.Mean is the arithmetic mean of measurements
source: https://github.com/dotnet/BenchmarkDotNet/blob/a2905acba67ef37232df8681fc765849ee64f2b0/src/BenchmarkDotNet/Columns/StatisticColumn.cs
path: src/BenchmarkDotNet/Columns/StatisticColumn.cs
quote:
>         public static readonly IStatisticColumn Mean = new StatisticColumn(Column.Mean, "Arithmetic mean of all measurements",
>             s => s.Mean, Priority.Main);
why: ArggonStores should judge checkout latency by Mean, StdDev, and confidence intervals from StatisticColumn rather than a single best-of run.
applies_to: repo-wide

### 27. Benchmark results are a distribution, not a single value
source: https://github.com/dotnet/performance/blob/f1347007367b9341a4c97063aa663eea77656612/docs/microbenchmark-design-guidelines.md
path: docs/microbenchmark-design-guidelines.md
quote:
> Benchmarks are different. First of all, the result of a benchmark run is never a single value. It's a whole distribution, described with values like mean, standard deviation, min, max and so on. To get a meaningful distribution, the benchmark has to be executed many, many times. **This takes a lot of time**. With the current [recommended settings](https://github.com/dotnet/performance/blob/51d8f8483b139bb1edde97f917fa436671693f6f/src/harness/BenchmarkDotNet.Extensions/RecommendedConfig.cs#L17-L20) used in this repository, it takes on average six seconds to run a single benchmark.
why: ArggonStores microbenchmarks for pricing and tax calculation must report distributions because a single timing hides variance under POS concurrent load.
applies_to: repo-wide

### 28. Profiling workflow prefers dotnet-trace on Unix
source: https://github.com/dotnet/performance/blob/f1347007367b9341a4c97063aa663eea77656612/docs/profiling-workflow-dotnet-runtime.md
path: docs/profiling-workflow-dotnet-runtime.md
quote:
>   * [dotnet trace](https://github.com/dotnet/diagnostics/blob/main/documentation/dotnet-trace-instructions.md) works on every OS, it's easy to use and it should be your **default choice** on Unix systems.
>   * [PerfCollect](#perfcollect) is a simple, yet very powerful script that allows for profiling native parts of .NET Core. You should use it if `dotnet trace` can not handle your case.
why: ArggonStores Linux Docker hosts should default to dotnet-trace for CPU investigation and only escalate to PerfCollect when trace cannot handle the case.
applies_to: repo-wide

### 29. dotnet-counters observes EventCounter values for health monitoring
source: https://github.com/dotnet/diagnostics/blob/6af4ee4ccef5899e38e4a0f522b38ec0c850c612/documentation/dotnet-counters-instructions.md
path: documentation/dotnet-counters-instructions.md
quote:
> dotnet-counters is a performance monitoring tool for ad-hoc health monitoring or 1st level performance investigation. It can observe performance counter values that are published via `EventCounter` API (https://docs.microsoft.com/en-us/dotnet/api/system.diagnostics.tracing.eventcounter). For example, you can quickly monitor things like the CPU usage or the rate of exceptions being thrown in your .NET Core application to see if there is anything suspiscious before diving into more serious performance investigation using PerfView or dotnet-trace.
why: ArggonStores on-call should run dotnet-counters monitor for CPU and exception rates as a first-level check before capturing full traces in production.
applies_to: repo-wide

### 30. dotnet-trace collect captures a trace from a running process
source: https://github.com/dotnet/diagnostics/blob/6af4ee4ccef5899e38e4a0f522b38ec0c850c612/documentation/dotnet-trace-instructions.md
path: documentation/dotnet-trace-instructions.md
quote:
> dotnet-trace collect --process-id <PID> --providers Microsoft-Windows-DotNETRuntime --output trace.nettrace
why: ArggonStores should capture dotnet-trace output with the Microsoft-Windows-DotNETRuntime provider when investigating POS latency incidents on Linux after dotnet-counters looks normal.
applies_to: repo-wide

### 31. dotnet-gcdump collects gcdumps of live processes
source: https://github.com/dotnet/diagnostics/blob/6af4ee4ccef5899e38e4a0f522b38ec0c850c612/documentation/dotnet-gcdump-instructions.md
path: documentation/dotnet-gcdump-instructions.md
quote:
> The dotnet-gcdump tool is a cross-platform CLI tool that collects gcdumps of live .NET processes. It is built using the EventPipe technology which is a cross-platform alternative to ETW on Windows. Gcdumps are created by triggering a GC
> in the target process, turning on special events, and regenerating the graph of object roots from the event stream. This allows for gcdumps to be collected while the process is running with minimal overhead. These dumps are useful for
> several scenarios:
why: ArggonStores should use dotnet-gcdump to compare heap object counts and roots when a leak is suspected instead of restarting containers blindly.
applies_to: repo-wide

### 32. dotnet-monitor captures artifacts via HTTP API or triggers
source: https://github.com/dotnet/dotnet-monitor/blob/8bec8272e2d6aae2be74ca556caff74c88e4df40/README.md
path: README.md
quote:
> - An [HTTP API](documentation/api/README.md) for on demand collection of artifacts. You can call these API endpoints when you already know your application is experiencing an issue and you are interested in gathering more information.
> - [Triggers](documentation/collectionrules/collectionrules.md) for rule-based configuration for always-on collection of artifacts. You may configure rules to collect diagnostic artifacts when a desired condition is met, for example, collect a process dump when you have sustained high CPU.
why: ArggonStores production POS/API hosts should expose dotnet-monitor triggers to auto-collect dumps on sustained high CPU instead of relying on manual SSH sessions.
applies_to: repo-wide

## Conflicts/non-applicable

1. CONFLICT ValueTask reuse vs Task reuse: runtime ValueTask remarks say instances are meant to be directly awaited and not retrieved again (finding 14), so ArggonStores cannot cache a ValueTask like a Task; both behaviours are documented in the same file and the ValueTask restriction wins for ValueTask-typed APIs.
   - source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Private.CoreLib/src/System/Threading/Tasks/ValueTask.cs
   - quote: `Once the result of a <see cref="ValueTask"/> instance has been retrieved, do not attempt to retrieve it again.`
2. CONFLICT GeneratedRegex casing is compile-time vs runtime Regex casing is runtime: GeneratedRegexAttribute docs state source-generated casing depends on the target framework at compile time, unlike runtime engines; ArggonStores must pin the TFM when relying on IgnoreCase generated regexes for SKUs.
   - source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Text.RegularExpressions/src/System/Text/RegularExpressions/GeneratedRegexAttribute.cs
   - quote: `This differs from the rest of the <see cref="Regex"/> engines, which perform this transformation at run time,`
3. CONFLICT MemoryDiagnoser exists but is not enabled by default: BenchmarkDotNet docs say it is cross-platform and built-in yet not enabled by default anymore, so assuming allocations are measured without the attribute is non-applicable.
   - source: https://github.com/dotnet/BenchmarkDotNet/blob/a2905acba67ef37232df8681fc765849ee64f2b0/docs/articles/configs/diagnosers.md
   - quote: `GC and Memory Allocation (MemoryDiagnoser) which is cross platform, built-in and **is not enabled by default anymore**.`
4. CONFLICT Windows-only diagnosers vs cross-platform EventPipe profiler: diagnosers.md lists JIT Stats, ETW, and Hardware Counter diagnosers in the Windows-only BenchmarkDotNet.Diagnostics.Windows package, while EventPipeProfiler is described as cross-platform; Linux ArggonStores hosts cannot use the Windows-only diagnosers — label NON-APPLICABLE on Linux.
   - source: https://github.com/dotnet/BenchmarkDotNet/blob/a2905acba67ef37232df8681fc765849ee64f2b0/docs/articles/configs/diagnosers.md
   - quote: `It is a cross-platform profiler that allows profile .NET code on every platform - Windows, Linux, macOS.`
5. CONFLICT JsonSerializerContext compatibility is strict: IsCompatibleWithOptions requires Converters.Count==0 and Encoder null, so adding custom converters to a source-gen context silently falls back; ArggonStores must not assume a custom converter is honoured by the generated context.
   - source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Text.Json/src/System/Text/Json/Serialization/JsonSerializerContext.cs
   - quote: `options.Converters.Count == 0 &&`
6. CONFLICT ConfigureAwaitOptions.SuppressThrowing is Task-only: docs note it is supported only for Task.ConfigureAwait, not Task<T>, so generic ArggonStores helper code cannot copy that pattern onto Task<T> awaits.
   - source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Private.CoreLib/src/System/Threading/Tasks/ConfigureAwaitOptions.cs
   - quote: `This option is supported only for <see cref="Task.ConfigureAwait(ConfigureAwaitOptions)"/>`
7. NON-APPLICABLE stale diagnostics instructions: dotnet-counters, dotnet-trace, and dotnet-gcdump instruction files in dotnet/diagnostics each state documentation is now maintained elsewhere and no longer updated; command syntax in those files is evidence of workflow shape, not current documentation — prefer learn.microsoft.com pages they link to.
   - source: https://github.com/dotnet/diagnostics/blob/6af4ee4ccef5899e38e4a0f522b38ec0c850c612/documentation/dotnet-counters-instructions.md
   - quote: `This documentation is now being maintained here: [dotnet-counters](https://learn.microsoft.com/dotnet/core/diagnostics/dotnet-counters). This doc is no longer being updated.`
8. NON-APPLICABLE PerfView/Visual Studio profiler sections of dotnet/performance profiling workflow for ArggonStores Linux hosts: the workflow itself says dotnet-trace should be the default on Unix, so Windows-only profiler steps do not apply to the Docker/Linux POS deployment.
   - source: https://github.com/dotnet/performance/blob/f1347007367b9341a4c97063aa663eea77656612/docs/profiling-workflow-dotnet-runtime.md
   - quote: `[dotnet trace](https://github.com/dotnet/diagnostics/blob/main/documentation/dotnet-trace-instructions.md) works on every OS, it's easy to use and it should be your **default choice** on Unix systems.`

## Validation log

Exact commands and results are appended after the mandatory checks run in the worktree; see Validation log entries below.
Validation commands run in worktree `/home/arggondev/.local/share/opencode/worktree/bda0ba/tidy-wolf` (gh auth verified, raw files fetched at pinned SHAs under /tmp/opencode/dotnet-research/a4/):

```text
$ rg -c "^source:" docs/research/dotnet-org/a4-runtime-performance.md; echo exit:$?
32
exit:0
$ wc -l docs/research/dotnet-org/a4-runtime-performance.md; echo exit:$?
336 docs/research/dotnet-org/a4-runtime-performance.md
exit:0
$ git status --porcelain; echo exit:$?
?? docs/research/
exit:0
```

Quote verification (python3 script reading this file, extracting every `source:`/`path:`/`quote:` block and checking each quoted line is a substring of the pinned-SHA file fetched under /tmp/opencode/dotnet-research/a4/):

```text
checked quotes=66 fails=0
```

Note: wc -l above was taken before this Validation log was appended; see final report for the post-append line count.
