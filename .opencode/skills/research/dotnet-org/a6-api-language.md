# A6

## Sources

- `dotnet/designs` `b9bc7465feae40aa606b8e781fc290c20b690748` branch `main`: https://github.com/dotnet/designs/blob/b9bc7465feae40aa606b8e781fc290c20b690748/
- `dotnet/apireviews` `40123c96dc52c4684d52ff11d8f529d1631ca949` branch `main`: https://github.com/dotnet/apireviews/blob/40123c96dc52c4684d52ff11d8f529d1631ca949/
- `dotnet/csharplang` `e7795d303c407a73ff54b955fbd80ef30b7174c4` branch `main`: https://github.com/dotnet/csharplang/blob/e7795d303c407a73ff54b955fbd80ef30b7174c4/
- `dotnet/standard` `8d305ed5b9d54dea5734ab28957a5cccf1054c0f` branch `archive`, archived: https://github.com/dotnet/standard/blob/8d305ed5b9d54dea5734ab28957a5cccf1054c0f/
- `dotnet/runtime` `7747f06aae60fb12649e978ed981c7e7db39b4e5` branch `main`: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/
- `dotnet/roslyn` `e8baa584e065da4d66c5b76f5d9457942f8751fb` branch `main`, PublicApiAnalyzers only: https://github.com/dotnet/roslyn/blob/e8baa584e065da4d66c5b76f5d9457942f8751fb/src/RoslynAnalyzers/PublicApiAnalyzers/Microsoft.CodeAnalysis.PublicApiAnalyzers.md
- `dotnet/roslyn-analyzers` `4e301e92afe5e027796b14c36d5049c855b2e9a7` branch `main`, consolidation notice only: https://github.com/dotnet/roslyn-analyzers/blob/4e301e92afe5e027796b14c36d5049c855b2e9a7/README.md

## Findings

### F01 Scenario-driven API design comes before member shape

source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/docs/coding-guidelines/framework-design-guidelines-digest.md
path: dotnet/runtime:docs/coding-guidelines/framework-design-guidelines-digest.md
quote: "Start the design process of your public API by defining the top scenarios for"
why: ArggonStores services on net11.0 should start from POS, backoffice, storefront and marketplace scenarios instead of exposing repository or persistence shapes directly.
applies_to: repo-wide

### F02 Public identifiers use PascalCase

source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/docs/coding-guidelines/framework-design-guidelines-digest.md
path: dotnet/runtime:docs/coding-guidelines/framework-design-guidelines-digest.md
quote: "&#10003; **DO** use PascalCasing (capitalize the first letter of each word) for"
why: ArggonStores public types and members in Domain, Application and Shared should keep PascalCase so Blazor and API consumers read one naming contract on net11.0.
applies_to: src/**

### F03 Types and properties are named with nouns

source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/docs/coding-guidelines/framework-design-guidelines-digest.md
path: dotnet/runtime:docs/coding-guidelines/framework-design-guidelines-digest.md
quote: "&#10003; **DO** name types and properties with nouns or noun phrases."
why: ArggonStores DTOs, domain concepts and view models should be nouns such as invoice or store whereas actions belong on methods.
applies_to: src/api/ArggonStores.Domain/**, src/api/ArggonStores.Application/**, src/shared/**

### F04 Methods and events are named with verbs

source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/docs/coding-guidelines/framework-design-guidelines-digest.md
path: dotnet/runtime:docs/coding-guidelines/framework-design-guidelines-digest.md
quote: "&#10003; **DO** name methods and events with verbs or verb phrases. Always give"
why: ArggonStores application services and POS operations should expose verb-phrase methods so callers can predict intent without reading implementations.
applies_to: src/api/**

### F05 Public names avoid underscores and other non-alphanumeric separators

source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/docs/coding-guidelines/framework-design-guidelines-digest.md
path: dotnet/runtime:docs/coding-guidelines/framework-design-guidelines-digest.md
quote: "&#10007; **DO NOT** use underscores, hyphens, or any other non-alphanumeric"
why: ArggonStores public API and OpenAPI surface should avoid separator-based names that leak storage or route conventions into consumer code.
applies_to: src/api/**, src/shared/**

### F06 Nullability annotations encode the desired contract first

source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/docs/coding-guidelines/api-guidelines/nullability.md
path: dotnet/runtime:docs/coding-guidelines/api-guidelines/nullability.md
quote: "- **DO** annotate all new APIs with the desired contract."
why: ArggonStores on net11.0 with Nullable enable should declare intent in signatures first and then fix implementations to satisfy that contract.
applies_to: repo-wide

### F07 Runtime argument validation stays even for non-nullable parameters

source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/docs/coding-guidelines/api-guidelines/nullability.md
path: dotnet/runtime:docs/coding-guidelines/api-guidelines/nullability.md
quote: "- **DO** continue to validate all arguments as you would have prior to nullability warnings."
why: ArggonStores boundaries facing HTTP, webhooks and Blazor calls on net11.0 cannot trust that every caller has nullability analysis enabled.
applies_to: src/api/**, src/blazor/**

### F08 Returns that may be null are annotated nullable

source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/docs/coding-guidelines/api-guidelines/nullability.md
path: dotnet/runtime:docs/coding-guidelines/api-guidelines/nullability.md
quote: "- **DO** define a return value or out/ref parameter as nullable if `null` may be returned under any circumstance."
why: ArggonStores lookups for stores, customers and invoices should surface possible absence in the signature instead of hiding it behind runtime exceptions.
applies_to: src/api/ArggonStores.Application/**, src/api/ArggonStores.Domain/**

### F09 Generic Try out parameters are MaybeNullWhen false

source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/docs/coding-guidelines/api-guidelines/nullability.md
path: dotnet/runtime:docs/coding-guidelines/api-guidelines/nullability.md
quote: "- **DO** annotate generic `out` arguments on `Try` methods with `[MaybeNullWhen(false)]`."
why: ArggonStores generic Try helpers on net11.0 should let callers use the value safely after a true result without suppressing nullable warnings.
applies_to: src/**

### F10 Non-generic Try out parameters are nullable and NotNullWhen true

source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/docs/coding-guidelines/api-guidelines/nullability.md
path: dotnet/runtime:docs/coding-guidelines/api-guidelines/nullability.md
quote: "- **DO** annotate non-generic `out` reference type arguments on `Try` methods as being nullable and with `[NotNullWhen(true)]` (e.g. `TryCreate([NotNullWhen(true)] out Semaphore? semaphore)`)."
why: ArggonStores TryParse and TryCreate style parsers for payment, tax and webhook payloads should encode success nullability in the signature.
applies_to: src/api/**, src/shared/**

### F11 Failures are reported with exceptions rather than error codes

source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/docs/coding-guidelines/framework-design-guidelines-digest.md
path: dotnet/runtime:docs/coding-guidelines/framework-design-guidelines-digest.md
quote: "&#10007; **DO NOT** use error codes to report failures. Use Exceptions instead."
why: ArggonStores contract violations on net11.0 should throw so POS and API hosts can centralize handling instead of threading codes through every layer.
applies_to: src/api/**

### F12 Existing general-purpose exceptions are preferred over custom types

source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/docs/coding-guidelines/framework-design-guidelines-digest.md
path: dotnet/runtime:docs/coding-guidelines/framework-design-guidelines-digest.md
quote: "&#10003; **DO** prefer throwing existing common general purpose exceptions like"
why: ArggonStores should reuse ArgumentNullException, ArgumentOutOfRangeException and InvalidOperationException where they fit rather than multiplying custom exception types.
applies_to: src/api/**

### F13 Renaming or removing public members is a bucket 1 public-contract break

source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/docs/coding-guidelines/breaking-changes.md
path: dotnet/runtime:docs/coding-guidelines/breaking-changes.md
quote: "* Renaming or removing of a public type, member, or parameter"
why: ArggonStores Shared and Application contracts consumed by Api and Blazor must treat renames and removals as breaking for self-hosted consumers on net11.0.
applies_to: src/shared/**, src/api/ArggonStores.Application/**

### F14 Throwing a more derived exception is an allowed behavioral change

source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/docs/coding-guidelines/breaking-change-rules.md
path: dotnet/runtime:docs/coding-guidelines/breaking-change-rules.md
quote: "* Throwing a more derived exception than an existing exception"
why: ArggonStores can refine a thrown exception to a derived domain exception on net11.0 without breaking callers already catching the base type.
applies_to: src/api/**

### F15 Merged breaking changes still need a documentation issue

source: https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/docs/project/breaking-change-process.md
path: dotnet/runtime:docs/project/breaking-change-process.md
quote: "4. Once the PR is merged, create a [docs issue](https://github.com/dotnet/docs/issues/new?template=dotnet-breaking-change.md)."
why: ArggonStores breaking API changes on net11.0 should close the loop with release notes and migration guidance after merge rather than only code review.
applies_to: repo-wide

### F16 Obsolete APIs gain DiagnosticId and UrlFormat grouping

source: https://github.com/dotnet/designs/blob/b9bc7465feae40aa606b8e781fc290c20b690748/accepted/2020/better-obsoletion/obsoletions-in-net5.md
path: dotnet/designs:accepted/2020/better-obsoletion/obsoletions-in-net5.md
quote: "the `ObsoleteAttribute` gained new `DiagnosticId` and `UrlFormat` properties."
why: ArggonStores should obsolete deprecated POS and payment APIs per-feature on net11.0 so consumers can suppress one migration at a time and follow a guidance link.
applies_to: src/api/**, src/shared/**

### F17 Experimental library APIs use separate diagnostic IDs per feature

source: https://github.com/dotnet/designs/blob/b9bc7465feae40aa606b8e781fc290c20b690748/accepted/2023/preview-apis/preview-apis.md
path: dotnet/designs:accepted/2023/preview-apis/preview-apis.md
quote: "A library owner should use separate diagnostic IDs for each logical feature that"
why: ArggonStores can ship unstable marketplace or billing APIs in stable net11.0 packages while letting consumers opt in per feature instead of accepting all instability at once.
applies_to: src/api/**, src/shared/**

### F18 RS0016 requires declaring every public type and member in PublicAPI.txt

source: https://github.com/dotnet/roslyn/blob/e8baa584e065da4d66c5b76f5d9457942f8751fb/src/RoslynAnalyzers/PublicApiAnalyzers/Microsoft.CodeAnalysis.PublicApiAnalyzers.md
path: dotnet/roslyn:src/RoslynAnalyzers/PublicApiAnalyzers/Microsoft.CodeAnalysis.PublicApiAnalyzers.md
quote: "All public types and members should be declared in PublicAPI.txt. This draws attention to API changes in the code reviews and source control history, and helps prevent breaking changes."
why: ArggonStores shipped libraries on net11.0 should record public surface changes in reviewable text files instead of letting them slip through implementation diffs.
applies_to: src/shared/**, src/api/ArggonStores.Application/**, src/api/ArggonStores.Domain/**

### F19 RS0036 requires nullability annotations in the declared public API

source: https://github.com/dotnet/roslyn/blob/e8baa584e065da4d66c5b76f5d9457942f8751fb/src/RoslynAnalyzers/PublicApiAnalyzers/Microsoft.CodeAnalysis.PublicApiAnalyzers.md
path: dotnet/roslyn:src/RoslynAnalyzers/PublicApiAnalyzers/Microsoft.CodeAnalysis.PublicApiAnalyzers.md
quote: "All public types and members should be declared with nullability annotations in PublicAPI.txt. This draws attention to API nullability changes in the code reviews and source control history, and helps prevent breaking changes."
why: ArggonStores public contracts on net11.0 should treat nullable annotation changes as reviewed API changes rather than invisible metadata edits.
applies_to: src/shared/**, src/api/ArggonStores.Application/**, src/api/ArggonStores.Domain/**

### F20 C# 15 is the language version paired with .NET 11

source: https://github.com/dotnet/csharplang/blob/e7795d303c407a73ff54b955fbd80ef30b7174c4/Language-Version-History.md
path: dotnet/csharplang:Language-Version-History.md
quote: "# C# 15.0 - .NET 11 and Visual Studio 2026 version 18.8"
why: ArggonStores targets net11.0 with LangVersion latest so C# 15 features are the ceiling to evaluate, while C# 14 features remain usable where the pinned SDK supports them.
applies_to: repo-wide

### F21 Collection expressions provide a terse creation syntax with spread

source: https://github.com/dotnet/csharplang/blob/e7795d303c407a73ff54b955fbd80ef30b7174c4/proposals/csharp-12.0/collection-expressions.md
path: dotnet/csharplang:proposals/csharp-12.0/collection-expressions.md
quote: "Collection expressions introduce a new terse syntax, `[e1, e2, e3, etc]`, to create common collection values.  Inlining other collections into these values is possible using a spread element `..e` like so: `[e1, ..c2, e2, ..c2]`."
why: ArggonStores on net11.0 can use collection expressions for seed data, projections and test fixtures instead of verbose initializer blocks.
applies_to: src/**, tests/**

### F22 Primary constructor parameters create captured state and force chained constructors

source: https://github.com/dotnet/csharplang/blob/e7795d303c407a73ff54b955fbd80ef30b7174c4/proposals/csharp-12.0/primary-constructors.md
path: dotnet/csharplang:proposals/csharp-12.0/primary-constructors.md
quote: "Primary constructors put the parameters of one constructor in scope for the whole class or struct to be used for initialization or directly as object state. The trade-off is that any other constructors must call through the primary constructor."
why: ArggonStores services using primary constructors on net11.0 must expect captured parameters to become hidden state and must chain every extra constructor through the primary one.
applies_to: src/api/**

### F23 Primary constructor capture is barred for ref-like and ref parameters

source: https://github.com/dotnet/csharplang/blob/e7795d303c407a73ff54b955fbd80ef30b7174c4/proposals/csharp-12.0/primary-constructors.md
path: dotnet/csharplang:proposals/csharp-12.0/primary-constructors.md
quote: "Capturing is not allowed for parameters that have ref-like type, and capturing is not allowed for `ref`, `in` or `out` parameters."
why: ArggonStores performance-sensitive Span and ref paths on net11.0 must not assume a primary constructor parameter can be captured into instance state.
applies_to: src/api/**

### F24 Records synthesize value equality over their fields

source: https://github.com/dotnet/csharplang/blob/e7795d303c407a73ff54b955fbd80ef30b7174c4/proposals/csharp-9.0/records.md
path: dotnet/csharplang:proposals/csharp-9.0/records.md
quote: "The synthesized `Equals(R?)` returns `true` if and only if each of the following are `true`:"
why: ArggonStores DTOs and result objects on net11.0 gain predictable value equality from records, whereas mutable classes need explicit equality design.
applies_to: src/api/ArggonStores.Application/**, src/shared/**

### F25 No new .NET Standard version is planned

source: https://github.com/dotnet/standard/blob/8d305ed5b9d54dea5734ab28957a5cccf1054c0f/README.md
path: dotnet/standard:README.md
quote: "We do not have plans for new versions of .NETStandard and instead recommend that libraries use the .NET target frameworks like `net6.0` and later to get API additions over previous versions of .NETStandard."
why: ArggonStores libraries on net11.0 should target modern net TFMs directly instead of adding netstandard targets that freeze the API surface.
applies_to: repo-wide

## Conflicts/non-applicable

- Conflict [FDG-legacy] `dotnet/runtime:docs/coding-guidelines/framework-design-guidelines-digest.md` states: "&#10007; **DO NOT** use `ArrayList`, `List<T>`, `Hashtable`, or `Dictionary<K,V>`" in public APIs and prefers `Collection<T>` subtypes, while [modern] `dotnet/csharplang:proposals/csharp-12.0/collection-expressions.md` treats `List<T>` as a first-class collection-expression target and current ArggonStores code exposes concrete collections freely; label both, do not apply the legacy ban mechanically to internal application APIs.
- Conflict [FDG-legacy] prefer-classes-over-interfaces and "&#10007; **DO NOT** seal types unless you have a strong reason to do it." in the same digest, while [observed ArggonStores] code pervasively uses `sealed record` and `sealed class` with primary constructors for services and DTOs; label both, require a stated reason for sealing in ArggonStores rather than inheriting the digest default unchanged.
- Conflict [exceptions-first] "&#10007; **DO NOT** use error codes to report failures. Use Exceptions instead." in the digest, while [Try-pattern] `dotnet/runtime:docs/coding-guidelines/api-guidelines/nullability.md` codifies bool-returning Try methods with annotated out parameters for expected failure; label both, reserve exceptions for contract violations and Try for predictable parse or lookup failure in ArggonStores.
- Conflict [platform-preview] `dotnet/designs:accepted/2021/preview-features/preview-features.md` ties preview use to matching framework and SDK enablement, while [library-experimental] `dotnet/designs:accepted/2023/preview-apis/preview-apis.md` defines library-level experimental APIs with per-feature diagnostic IDs and no SDK-version requirement; label both, use Experimental for ArggonStores library APIs and reserve preview features for platform-spanning features.
- Conflict [moved-analyzers] `dotnet/roslyn-analyzers:README.md` states "All other analyzers moved into the [dotnet/roslyn](https://github.com/dotnet/roslyn) repository." and "The **Microsoft.CodeAnalysis.NetAnalyzers** package moved into the [dotnet/sdk](https://github.com/dotnet/sdk) repository", while the brief scope named the legacy locations; label both, cite PublicApiAnalyzers from `dotnet/roslyn` at the pinned SHA above.
- Non-applicable [dotnet/standard archived] the pinned archive branch contains only `README.md`, `LICENSE.TXT` and `CONTRIBUTING.md` at the tree root, so Framework Design Guidelines substance lives in `dotnet/runtime:docs/coding-guidelines/framework-design-guidelines-digest.md` and `api-guidelines/` rather than in the archived repo.
- Non-applicable [legacy FxCop and CLS in digest] the digest references FxCop and CLSCompliant guidance from the .NET Framework era, while ArggonStores on net11.0 uses current SDK analyzers and nullable reference types; do not adopt FxCop or CLSCompliantAttribute as ArggonStores policy from this harvest alone.
- Conflict [C#15 status] `dotnet/csharplang:Language-Version-History.md` lists C# 15.0 with .NET 11 including unions, closed hierarchies and collection-expression arguments, while those items also exist as individual proposal files under `proposals/csharp-15.0/` with speclet disclaimers; label both, verify each C# 15 feature against the pinned ArggonStores SDK before adopting it in production code.
- Non-applicable [runtime ref assemblies] `dotnet/runtime:docs/coding-guidelines/updating-ref-source.md` prescribes GenAPI reference-assembly generation for runtime libraries, while ArggonStores application projects are not runtime reference assemblies; the transferable lesson is generated-not-handwritten surface records, applied via PublicApiAnalyzers rather than GenAPI ref source.

## Validation log

- Required check: `rg -c "^source:" docs/research/dotnet-org/a6-api-language.md; echo exit:$?` output `25` then `exit:0`.
- Required check: `wc -l docs/research/dotnet-org/a6-api-language.md` output `233 docs/research/dotnet-org/a6-api-language.md` with exit 0.
- Required check: `git status --porcelain` output `?? docs/research/` with exit 0, recorded before this validation-log edit.
- Quote check: every finding quote was matched as an exact substring of its pinned local sparse-clone file with zero misses across 25 findings.
- Scope check: `gh auth status` exited 0 as account Arggon before harvesting pinned SHAs with `gh api` and sparse clones under `/tmp/opencode/dotnet-research/a6/`.
