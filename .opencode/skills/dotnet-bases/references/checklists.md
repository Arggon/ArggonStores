# Audit checklists — seven bases (B1..B7)

Use with `../SKILL.md`. Each sub-criterion is binary: met (has evidence) or not met. Static evidence is a verified `path:line`; runnable commands are optional and each unrun check goes under `## Unverified / open checks` in AUDIT.md.

## Counting rule (apply per base)

- Count only applicable (non-N/A) sub-criteria for the base.
- Sub-criteria are binary and all-or-nothing as written: partial presence inside one sub-criterion (a token on one of two concurrently mutated entities, tracing on one of HTTP/data/client layers) is NOT met. Cite the compliant instance as met evidence context, but do not count the sub-criterion met.
- Load-bearing override, evaluated FIRST: if the base's load-bearing sub-criterion is not met across all evidence paths, the verdict is `FAIL` regardless of other met sub-criteria (exceptions stated in the base section: the B6 unit-suite PARTIAL rule and the B7.4 skip when containers are N/A).
- `PASS`: every applicable sub-criterion has evidence.
- `PARTIAL`: no load-bearing override applies, at least one applicable sub-criterion is met and at least one is not met.
- `FAIL`: no applicable sub-criterion is met, or the load-bearing override fired.
- `N/A`: the technology surface for the base is absent; give the concrete reason.
- A sub-criterion marked N/A with a reason is excluded from the PASS/PARTIAL/FAIL count for that base. If every sub-criterion of a base is N/A, the base verdict is N/A.
- Compliant controls must never be reported as defects. An entity that HAS a concurrency token, existing unit tests, an existing Testcontainers fixture, existing SHA-pinned actions, or an existing coverage gate are cited as met sub-criteria (`path:line`), not findings.
- Finding severity: Critical = fail-open security or silent data/model corruption; High = load-bearing sub-criterion missing or core invariant gap; Medium = quality or measurement gap; Low = consistency or documentation nit. Order findings by severity descending.

## B1 — Compiler-enforceable boundaries

Load-bearing: **B1.3**. If no enforcement check exists in any watched path, B1 is FAIL even when the reference graph is clean.

- **B1.1 Dependency direction and Domain isolation**
  - Look for: `ProjectReference`/`PackageReference` in every `*.csproj`; `using Microsoft.EntityFrameworkCore` or Infrastructure namespaces under Domain; EF packages or EF exception types in Application; Api as composition root.
  - Met when: refs point inward (Application → Domain/Shared, Infrastructure → Application/Domain/Shared, Api → Application/Infrastructure/Shared, Domain/Shared leaves) and Domain has zero infra/EF references and no outward type leaks.
  - Not met when: any violating reference or type leak exists; cite each `path:line`.
  - N/A: single project with no internal layer split (state reason).
- **B1.2 Shared DTO/contracts one home**
  - Look for: `class|record .*(Dto|Request|Response)` definitions in web `Models/`, Application, controllers, Infrastructure wire shapes; duplicates of the shared leaf's contracts.
  - Met when: canonical wire DTOs live in one shared leaf project and no duplicated definitions live elsewhere.
  - N/A: no wire/DTO boundary (single-project tool with no serialized contracts).
- **B1.3 Architecture test or analyzer in CI fails on violation**
  - Look for: architecture tests (reflection, ArchUnitNET, NetArchTest, naming like `*ArchitectureTests*`), analyzer packages with error severity, `.editorconfig`/`.globalconfig` error pins, CI steps invoking them.
  - Met when: an automated boundary check exists and runs in CI with failing severity or a failing test assertion.
  - Not met when: boundaries only appear in README/ADR, or a check exists but no CI step runs it.
- **False-positive traps:** `ARCHITECTURE.md`/ADR claims are not enforcement; `InternalsVisibleTo` to the test assembly and test projects referencing all layers are normal; an empty Shared leaf is compliant; a clean graph without any check scores B1.1/B1.2 only.
- **N/A rules:** B1 overall N/A only for a single-assembly project with no layers or shared contracts (reason required). Missing CI is FAIL for B1.3 when boundaries exist, never N/A.

## B2 — Explicit data concurrency

Load-bearing: **B2.1**. If no concurrency protection exists for entities mutated from more than one path, B2 is FAIL even when transactions and migrations are clean.

- **B2.1 Concurrency token on every entity mutated from more than one path**
  - Look for: `IsRowVersion`, `IsConcurrencyToken`, `[Timestamp]`, Npgsql shadow `xmin`, `uint Version` tokens; sed/ripgrep write paths touching the same entity (`SaveChanges`, `ExecuteUpdate`, raw `UPDATE`); conditional atomic SQL updates as an equivalent control.
  - Met when: every entity reachable from more than one writer has a token (rowversion/xmin/version) or an equivalent atomic conditional write; cite token lines as met. In verdict evidence, cite the token configuration line verbatim (for example the `IsRowVersion()` / `IsConcurrencyToken()` line), not only the entity property name.
  - Not met when: any concurrently mutated entity lacks a token and lacks an equivalent atomic guard.
  - N/A: no database or other shared mutable store; or design evidence proves every entity has a single writer (record the evidence).
- **B2.2 Conflict resolution from database values, not stale state**
  - Look for: `DbUpdateConcurrencyException` catches; `GetDatabaseValues`, `GetDatabaseValuesAsync`, `Reload`, `OriginalValues.SetValues`, retry loops; divergent handlers per service.
  - Met when: conflicts refresh original/current values from the database and retry or return a database-derived conflict; one uniform handling shape or documented per-path equivalent.
  - Not met when: catch only logs/throws with stale tracker values, or retries without re-reading database values.
  - N/A: same as B2.1 (no persistence or no concurrent writers).
- **B2.3 Explicit transactions wrapped in execution strategy**
  - Look for: every `BeginTransactionAsync` / manual transaction site; compare with `CreateExecutionStrategy` sites enclosing the transaction and commit; note retry-enabled provider configuration (`EnableRetryOnFailure`).
  - Met when: every explicit transaction runs inside the execution-strategy delegate (or no explicit transaction exists and single `SaveChanges` is the boundary).
  - Not met when: any manual transaction sits outside the strategy while retry is enabled.
  - N/A: no explicit transactions and no database.
- **B2.4 Migrations cannot drift**
  - Look for: `PendingModelChangesWarning` (must not be suppressed at runtime or design-time), `ConfigureWarnings`, migrations snapshot files, CI/test pending-model check (`migrations has-pending-model-changes`, drift test).
  - Met when: no suppression of `PendingModelChangesWarning` exists anywhere (runtime or design-time options); drift then fails loudly. A CI pending-model check or snapshot-asserting test is stronger evidence, not a requirement.
  - Not met when: `PendingModelChangesWarning` is ignored in any options or no check exists and drift suppression is present.
  - N/A: no migrations or model-snapshot workflow (no EF Core migrations).
- **False-positive traps:** an entity that HAS a token is met evidence, never a finding; `uint Version` plus `IsRowVersion()`/`IsConcurrencyToken()` and Npgsql `xmin` shadow properties all count; a `UnitOfWork` execution-strategy wrapper is compliant; one `SaveChanges` is atomic and not a manual transaction; `ExecuteUpdateAsync` conditional updates can satisfy B2.1 for a stock path; design-time factory using standard options without suppression is compliant.
- **N/A rules:** B2 N/A only when no persistence/concurrency surface exists (for example stateless worker or file-less library). Do not mark B2 N/A because EF is configured differently.

## B3 — Quality gates that can be turned on

Load-bearing: **B3.2** (warnings fail the build with NU190x carve-out). If `TreatWarningsAsErrors` is absent at root and no staged equivalent exists, B3 is FAIL even when analysis and format entries exist.

- **B3.1 AnalysisLevel and AnalysisMode defined (one pinned analyzer mechanism)**
  - Look for: `AnalysisLevel`, `AnalysisMode`, `EnableNETAnalyzers`, `EnforceCodeStyleInBuild`, `CodeAnalysisTreatWarningsAsErrors`, analyzer packages, `.editorconfig`/`.globalconfig` diagnostic severities; check for stacked duplicate mechanisms.
  - Met when: `AnalysisLevel` and `AnalysisMode` (or exactly one documented mechanism) are pinned in root props/config and analyzers run in build.
  - Not met when: both absent or implicit SDK defaults only.
- **B3.2 Staged TreatWarningsAsErrors with NU190x carve-out**
  - Look for: root `TreatWarningsAsErrors`, `WarningsNotAsErrors`, `WarningsAsErrors`, `NoWarn`, `NuGetAudit`, `NuGetAuditMode`; build warning count evidence.
  - Met when: `TreatWarningsAsErrors=true` at root, `NU1901`-`NU1904` listed in `WarningsNotAsErrors`, `NuGetAuditMode=all` (audit not disabled), and build evidence shows zero warnings or a recorded staged burn-down plan with current count.
  - Not met when: warnings remain non-fatal at root, audit is disabled to dodge NU190x, or the carve-out is missing while `TreatWarningsAsErrors` is on.
  - N/A: never for a .NET project.
- **B3.3 `dotnet format --verify-no-changes` in CI**
  - Look for: CI workflow step `dotnet format <solution> --verify-no-changes --no-restore`; local hook is bonus, not a substitute.
  - Met when: CI runs the verify-no-changes check on the solution or project graph.
  - Not met when: only local formatting or `dotnet format` without verify exists; or no CI step.
  - N/A: never for a .NET project (absence of CI is FAIL).
- **B3.4 Deterministic build + SourceLink**
  - Look for: `Deterministic`, `ContinuousIntegrationBuild`, `PublishRepositoryUrl`, `EmbedUntrackedSources`, `DebugType` (embedded or portable plus symbol package), `Microsoft.SourceLink.*` package (SDK-included on net11; no outdated provider pin).
  - Met when: deterministic and CI build properties are set together with repository URL and untracked-sources embedding, one DebugType choice, and Source Link resolves to the commit.
  - Not met when: properties are absent or conflict (two DebugType strategies, stale provider package on net11).
  - N/A: never for a .NET project.
- **False-positive traps:** existing `.editorconfig` style severity `silent`/`suggestion` is not enforcement; an existing `dotnet format` CI step is B3.3 met even if B3.1/B3.2 fail; central package management is not one of B3 but is compliant context; per-project `WarningsAsErrors` only is not the root gate; NU190x findings tracked as tasks are compliant, NU190x disabled is not.
- **N/A rules:** B3 is never N/A for a .NET project; CI-required sub-criteria fail when CI is missing.

## B4 — End-to-end observability

Load-bearing: **B4.1**.

- **B4.1 OpenTelemetry traces spanning HTTP, data access, external clients**
  - Look for: `AddOpenTelemetry`, `WithTracing`, `AddAspNetCoreInstrumentation`, `AddHttpClientInstrumentation`, `AddEntityFrameworkCoreInstrumentation`, OTLP/console exporter, `UseOtlpExporter`.
  - Met when: tracing is registered with HTTP server, HTTP client, and data-access instrumentation plus an exporter. Cite the `AddOpenTelemetry` registration call verbatim (with its `path:line`) in verdict evidence; writing only "OpenTelemetry" in prose is not evidence.
  - Not met when: only logging or only one layer is traced and no exporter exists.
  - N/A: library-only with no service host (state reason).
- **B4.2 Domain ActivitySource**
  - Look for: `new ActivitySource("<name>")`, `StartActivity`, `AddSource("<name>")`; activity spans around business operations.
  - Met when: a named domain/application ActivitySource exists, is used on business paths, and its name is registered with tracing.
  - Not met when: only framework auto-instrumentation exists.
  - N/A: same as B4.1 when no runnable service.
- **B4.3 Business metrics**
  - Look for: `new Meter(`, `IMeterFactory`, `CreateCounter`, `CreateHistogram`, `AddMeter(`; counters/histograms for business events (orders, checkouts, payments).
  - Met when: at least one named business Meter with instrument(s) is registered with metrics collection.
  - Not met when: only runtime/HTTP metrics exist with no business instrument.
  - N/A: no runnable service.
- **B4.4 Liveness + readiness health checks used by orchestrator**
  - Look for: `AddHealthChecks`, `MapHealthChecks("/health/live")`, `/health/ready`, `.AddCheck(..., tags: ["live"])`, DB readiness check tagged `ready`; compose/k8s/Aspire probe definitions referencing the endpoints.
  - Met when: separate live and ready endpoints exist (live self-check only, ready includes dependencies) and orchestrator/deployment config references them.
  - Not met when: one `/health` only, or endpoints exist but no orchestrator wiring exists.
  - N/A: no HTTP/service host or no orchestrator/deployment artifact in project.
- **B4.5 Dev/prod telemetry parity**
  - Look for: telemetry registration guarded by `IsDevelopment()`; console-only exporters in dev; production exporter configured via env/config.
  - Met when: the same tracing and metrics pipeline runs in Production (exporter location configurable, not gated off in prod).
  - Not met when: telemetry is enabled only in Development/Testing or production has no exporter path.
  - N/A: no runnable service.
- **False-positive traps:** `ILogger` logs are not traces; existing health endpoints count as met evidence but do not satisfy missing tagging or orchestrator wiring; an existing ActivitySource is met evidence; missing external-client instrumentation only affects B4.1.
- **N/A rules:** B4 N/A only for a library/CLI with no hosted service or health surface (reason required). Missing observability in a service is FAIL, not N/A.

## B5 — Measurement-first performance

Load-bearing: **B5.1** (benchmark harness with MemoryDiagnoser on hot paths). If no benchmark harness exists, B5 is FAIL even when profiling docs exist.

- **B5.1 BenchmarkDotNet with MemoryDiagnoser on hot paths**
  - Look for: test/benchmark project referencing `BenchmarkDotNet`; `[MemoryDiagnoser]`, `[Benchmark]`, pinned jobs (`SimpleJob`, `ShortRun`/`LongRun`); benchmarks covering an identified hot path (checkout, pricing, serialization, critical endpoint).
  - Met when: benchmark project exists with `[MemoryDiagnoser]` explicitly enabled and at least one benchmark exercises a real hot path.
  - Not met when: benchmark project absent, or present without MemoryDiagnoser, or only stopwatch timing.
  - N/A: never for a runnable .NET service; for a tiny library with no hot path, N/A with proof that no critical path exists.
- **B5.2 Allocation budgets for critical endpoints**
  - Look for: tests asserting `GC.GetAllocatedBytesForCurrentThread` (or equivalent) against an explicit byte budget; benchmark ratio/budget gates; endpoint hot path measurements.
  - Met when: at least one critical endpoint/path has an explicit allocation budget enforced by a test or benchmark gate.
  - Not met when: no budget exists for any critical endpoint.
  - N/A: no critical endpoints (library-only or CLI without request hot path), reason required.
- **B5.3 dotnet-counters / trace / gcdump routine**
  - Look for: runbook or docs with `dotnet-counters monitor`, `dotnet-trace collect`, `dotnet-gcdump collect`; CI/monitoring scripts executing them; dotnet-monitor config.
  - Met when: a rerunnable routine documents/executes counters, trace, and gcdump collection for the service.
  - Not met when: none of the three tools/routine is present.
  - N/A: no long-running process (library-only or CLI).
- **B5.4 JSON/Regex source generators where free**
  - Look for: `JsonSerializerContext`, `[JsonSerializable]`, `[GeneratedRegex]`, `new Regex(` on hot paths.
  - Met when: critical DTO serialization uses a source-generated `JsonSerializerContext` and repeated hot-path regexes use `[GeneratedRegex]` (where such code exists).
  - Not met when: hot paths use reflection JSON or `new Regex` without source generation where it is free.
  - N/A: no JSON serialization and no regex usage in project.
- **False-positive traps:** an existing allocation test is B5.2 met even when B5.1 fails; `Stopwatch` micro-timing is not BenchmarkDotNet; existing `[GeneratedRegex]` is met evidence; a benchmark project without `[MemoryDiagnoser]` is not met for B5.1 (MemoryDiagnoser is explicit); cite the benchmark file as evidence of the gap.
- **N/A rules:** only when the technology is absent (no critical endpoint, no long-running process, no JSON/regex). Never mark B5 N/A because measurement feels unnecessary.

## B6 — Behavior-test network

Load-bearing: **B6.1** (integration tests against a real database). If no real-database integration harness exists, B6 is at best PARTIAL when a real test suite exists (unit tests cited as met evidence, never as a finding); B6 is FAIL only when no test suite exists at all or B6.1 is missing and no other B6 evidence exists.

- **B6.1 Integration tests on a real database**
  - Look for: `WebApplicationFactory` / `TestServer` host, `Testcontainers.PostgreSql` (or equivalent real DB container/instance), shared DB fixture, tests exercising HTTP endpoints against that DB.
  - Met when: an integration harness boots the app host against a real database instance and tests run against it (not InMemory/SQLite substitution for provider-specific behavior).
  - Not met when: only unit tests/mocks or only InMemory provider exist. That case is still PARTIAL overall when the unit suite is real (cite it as met evidence for the base); it is FAIL only when no tests exist at all.
  - N/A: no persisted data or no integration surface (library-only), reason required.
- **B6.2 E2E on real stack**
  - Look for: E2E project/fixture (Playwright, Aspire `DistributedApplicationTestingBuilder`, compose `up --wait` smoke test) running against real API + DB/stack, not component mocks only.
  - Met when: at least one test boots/runs the real stack and asserts a user-visible journey or smoke path.
  - Not met when: E2E project absent or all tests mock services.
  - N/A: library-only with no runnable stack.
- **B6.3 Strict isolation default**
  - Look for: bUnit `JSRuntimeMode.Strict` vs `Loose`, hand-rolled `IJSRuntime` fakes; other framework isolation defaults (mocks strict).
  - Met when: component tests that exercise JS/UI contracts default to `JSRuntimeMode.Strict` and Loose is not the default.
  - Not met when: Loose is the dominant/default mode or hand-rolled fakes replace Strict isolation.
  - N/A: no UI/bUnit/JS interop technology in project (state reason).
- **B6.4 Coverage gates on layers that matter**
  - Look for: `coverlet.runsettings` include list, CI coverage gate thresholds, scripts checking Cobertura XML; compare gated assemblies with critical layers.
  - Met when: thresholds enforce coverage on the layers that matter (at least Domain + Application, plus other critical layers or a recorded scope decision) and local/CI gates agree.
  - Not met when: no gate exists, or gate silently measures a narrow subset with no rationale.
  - N/A: never for a .NET project with tests; absence of tests is FAIL.
- **B6.5 Proof tests ran via TRX/counters, never exit-code trust**
  - Look for: `--logger "trx"`, `--results-directory`, scripts parsing TRX counters (`total`, `executed`, `passed`, `failed`), CI steps failing on truncated or missing results; concurrent-local guards.
  - Met when: CI writes TRX and a verification step checks executed counters/expected test count (or equivalent explicit proof) rather than relying on `dotnet test` exit code alone.
  - Not met when: only exit code is trusted, or no test run proof exists.
  - N/A: no test project at all (B6 FAIL overall; do not use to hide missing tests).
- **False-positive traps:** existing Testcontainers fixture, WebApplicationFactory, bUnit Strict tests, Playwright tests, and coverage gates are all compliant controls cited as met; E2E tests count as met even when fewer than unit tests; existing TRX logger alone without a guard/check is partial evidence for B6.5, not met; absence of CI is FAIL for CI-required criteria.
- **N/A rules:** N/A only when the technology surface is absent (no DB, no UI, no runnable stack). Missing CI/workflows never makes B6.4/B6.5 N/A.

## B7 — Delivery and supply chain

Load-bearing: **B7.4** (container images by full digest) when containers exist; skip the load-bearing rule when B7.4 is N/A.

- **B7.1 API versioning before external clients**
  - Look for: `AddApiVersioning`, `ApiVersion` attributes/routes, `ReportApiVersions=true`, versioned route prefixes; evidence of external/third-party clients; ADRs defining client contract.
  - Met when: versioning is registered and exposed routes carry versions before external clients are supported.
  - Not met when: external clients exist or are planned and routes are unversioned.
  - N/A: no external HTTP clients (internal-only API with evidence), reason required.
- **B7.2 Single RFC 9457 ProblemDetails shape across stack including 500 handler**
  - Look for: `AddProblemDetails`, `UseExceptionHandler`, `UseStatusCodePages`, `IProblemDetailsService`, custom JSON 500 handler, `ProblemDetails` vs plain `BadRequest(message)`/`Conflict()`; verify `application/problem+json` on error responses.
  - Met when: one central ProblemDetails pipeline covers validation, status-code, and unhandled 500 responses across the API.
  - Not met when: custom non-ProblemDetails 500 body, duplicated per-controller problem builders, or plain error results remain on wire paths.
  - N/A: no HTTP API.
- **B7.3 Fallback authorization policy fail-closed**
  - Look for: `AddAuthorization` `FallbackPolicy`, `DefaultPolicy`, `[AllowAnonymous]` on public endpoints, authentication scheme registration, tests for metadata-less endpoint.
  - Met when: `FallbackPolicy` requires an authenticated user by default and public endpoints are explicitly allowed.
  - Not met when: only `DefaultPolicy` is set or no fallback exists.
  - N/A: no HTTP endpoints or no authentication surface (state reason).
- **B7.4 Container images by digest, not latest**
  - Look for: Dockerfile `FROM ...@sha256:<64 hex>`, compose/release image references with `@sha256:` or tags resolved to digest before deploy; any `:latest` usage; final stage `USER` evidence as informational.
  - Met when: every base image and deployed image reference is pinned by full digest; no mutable `latest` default exists.
  - Not met when: tags only or `latest` is used as default.
  - N/A: no container/Dockerfile/compose artifacts in project.
- **B7.5 SBOM + attestations**
  - Look for: `sbom: true`, Syft/SPDX generation, `actions/attest-build-provenance` or `provenance: true`, SBOM review/upload step failing closed on tagged releases.
  - Met when: release pipeline produces an SBOM (SPDX) and provenance attestation for shipped artifacts.
  - Not met when: no SBOM or no attestation exists for shipped artifacts.
  - N/A: no published artifacts or releases at all (state reason).
- **B7.6 Actions pinned + checksum-verified tool downloads**
  - Look for: every workflow `uses:` with 40-char SHA and `persist-credentials: false` on checkout; downloaded CLI/tool steps with pinned version plus `sha256sum -c` verification before execution.
  - Met when: all actions are full-SHA pinned and every downloaded tool is checksum-verified.
  - Not met when: any action uses a mutable tag/branch, or a downloaded tool runs unverified.
  - N/A: no CI workflows or downloaded tools exist (state reason).
- **B7.7 Idempotent migration step in deployment**
  - Look for: deploy workflow/compose migration service running `dotnet ef database update`, migration bundle (`dotnet ef migrations bundle` then `efbundle`), script checking applied migrations; duplicate migration apply paths.
  - Met when: deployment has one idempotent migration step (bundle/update/script) safe to rerun and no automatic conflicting second path.
  - Not met when: migrations only run ad hoc or deploy step would double-apply/fail on rerun.
  - N/A: no database/migrations in project.
- **False-positive traps:** existing SHA-pinned actions, existing SBOM step on release, existing digest-pinned base image, existing `USER` directive, and existing versioned routes are met evidence; existing `AddProblemDetails` only for validation with a custom 500 still fails B7.2; startup `MigrateAsync` is not automatically a deployment step, record the actual apply path; `actions/checkout` pinned by SHA is met even if an unrelated step lacks checksum — list only the gap.
- **N/A rules:** N/A only when the relevant delivery technology/artifact is absent (no API, no containers, no releases, no workflows, no migrations). Missing CI does not make B7.6 N/A when workflows exist unpinned; it is FAIL.
