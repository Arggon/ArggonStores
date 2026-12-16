# dotnet-org research — index

Date: 2026-12-15. Phase A harvested upstream .NET organisation repositories into
eight dossiers; Phase B audited this repo's baseline (build/config, architecture,
data/API, frontend/tests); Phase C (this synthesis) deduplicates A against B into
`SYNTHESIS.md` and `IMPROVEMENT-BACKLOG.md`. Every SHA below is copied exactly from
the cited dossier's Sources or Validation log — none was re-fetched or invented in
Phase C. License is stated only where the dossier states it.

## Upstream redirect and local skills path (read first)

- **`dotnet/aspire` moved to `microsoft/aspire`.** A5 proves the redirect via the
  GitHub API: `curl -sI https://api.github.com/repos/dotnet/aspire` returned HTTP 301
  to `https://api.github.com/repositories/696529789`, and that id resolves to
  `full_name: microsoft/aspire`. No dossier or synthesis row cites `dotnet/aspire`
  as a source; all Aspire URLs use `microsoft/aspire` at the pinned SHA below.
- **OpenCode project skills path (TASK12 verified):** `.opencode/skills/<id>/SKILL.md`
  (opencode.ai/docs/skills). Upstream `dotnet/skills` authoring rules (frontmatter,
  router description, evals) transfer to that path; the upstream `.agents/skills/`
  and Copilot `.agent.md` discovery locations do not (see SYNTHESIS S63 and the
  A1 Codex-portability conflict).

## Source index — every upstream repo cited across A1-A8

| Repo | Pinned SHA | License (as stated in dossier) | What we read (per dossier Sources) | Dossiers |
|---|---|---|---|---|
| `dotnet/skills` | `a82b402b5196b2a9d9d4f298d19981d5d75d86f6` | MIT | `AGENTS.md`, `README.md`, `CONTRIBUTING.md`, `.agents/skills/*/SKILL.md`, plugin skill frontmatter/bodies, `eng/eval-quality`, `agentic-workflows/*/README.md`, `tests/` layout; A8 limited to `.github/` | A1, A8 |
| `dotnet/aspnetcore` | `bb89b39defbb67d060f285a5138cfb7aff413127` | MIT | Sparse `src/Http`, `src/OpenApi`, `src/Components`, `src/HealthChecks`, `src/SignalR`, `src/Antiforgery`, `src/OutputCaching`, `src/Middleware/RateLimiting`; MinimalSample, OpenApiServiceCollectionExtensions | A2 |
| `dotnet/AspNetCore.Docs` | `fcb4b29786ecd07117f66423580ffed35dbd8ccb` | CC-BY-4.0 | Sparse `fundamentals`, `web-api`, `performance`, `security`, `host-and-deploy`, `signalr`, `blazor` | A2 |
| `dotnet/razor` | `8fcba40eb7566d4efc2765edb5fbd517605f720b` | No license endpoint returned (404); README only | `README.md` on the archive branch — proves compiler moved to dotnet/roslyn; treated non-applicable for .NET 11 behaviour | A2 |
| `dotnet/EntityFramework.Docs` | `9bd32d7604a5309d6747da6caec386b530e6cae2` | Not stated in dossier | Sparse `entity-framework/core` and `samples/core` | A3 |
| `dotnet/efcore` | `6f08c435cb00b2fd156c42862b274b4d82c1521a` | Not stated in dossier | Sparse `src/EFCore`, `src/EFCore.Relational`, `src/Microsoft.Data.Sqlite.Core` | A3 |
| `dotnet/SqlClient` | `aff6d4c7ba75f8d22b8956d1ce7094616cf708e4` | Not stated in dossier | Sparse `doc/` only; SQL Server/Windows pooling — non-applicable to Npgsql/Postgres, no findings taken | A3 |
| `dotnet/runtime` | `7747f06aae60fb12649e978ed981c7e7db39b4e5` | Not stated in dossier | Buffers/Span/Memory/SearchValues, Frozen collections, JSON/regex source-gen, TimeProvider, ValueTask, ConfigureAwait, GC, Activity/Meter (A4); coding guidelines, nullability, breaking changes (A6) | A4, A6 |
| `dotnet/performance` | `f1347007367b9341a4c97063aa663eea77656612` | Not stated in dossier | `docs/microbenchmark-design-guidelines.md`, `docs/profiling-workflow-dotnet-runtime.md` | A4 |
| `dotnet/BenchmarkDotNet` | `a2905acba67ef37232df8681fc765849ee64f2b0` | Not stated in dossier | `Jobs/Job.cs`, `docs/articles/configs/jobs.md`, `diagnosers.md`, `Columns/StatisticColumn.cs` | A4 |
| `dotnet/diagnostics` | `6af4ee4ccef5899e38e4a0f522b38ec0c850c612` | Not stated in dossier | `documentation/dotnet-{counters,trace,gcdump}-instructions.md` — each carries a stale-docs notice pointing at learn.microsoft.com (A4 conflict 7) | A4 |
| `dotnet/dotnet-monitor` | `8bec8272e2d6aae2be74ca556caff74c88e4df40` | Not stated in dossier | `README.md` (HTTP API + collection-rule triggers) | A4 |
| `dotnet/eShop` | `f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd` | Not stated in dossier | Ordering.Domain/API/Infrastructure, Catalog.API, ServiceDefaults, AppHost, WebApp Home/Extensions | A5 |
| `dotnet/eShopSupport` | `1a772ff84f750167c020fc8b678b7433290ba783` | Not stated in dossier | AppHost `Program.cs` (E2E_TEST flag, Python sidecar), `Evaluator/Program.cs`; A8 confirms no `.github/` tree exists at this SHA | A5, A8 |
| `dotnet/extensions` | `9eefbcf86df73ba2d9774c16e616b3a3bf89c669` | Not stated in dossier | `Microsoft.Extensions.Http.Resilience` standard-resilience pipeline, options, cross-field validator | A5 |
| `microsoft/aspire` | `167f725b7aed33b6f088bf1dbed1a4866f850cb1` | Not stated in dossier | `Aspire.Hosting.Testing` builder and HttpClient extensions (former dotnet/aspire — see redirect note above) | A5 |
| `dotnet/designs` | `b9bc7465feae40aa606b8e781fc290c20b690748` | Not stated in dossier | Better-obsoletion and preview-API design docs | A6 |
| `dotnet/apireviews` | `40123c96dc52c4684d52ff11d8f529d1631ca949` | Not stated in dossier | Listed in A6 Sources; no numbered A6 finding is sourced from it | A6 |
| `dotnet/csharplang` | `e7795d303c407a73ff54b955fbd80ef30b7174c4` | Not stated in dossier | Language-Version-History; collection-expression, primary-constructor, records proposals | A6 |
| `dotnet/standard` | `8d305ed5b9d54dea5734ab28957a5cccf1054c0f` | Not stated in dossier | Archive branch `README.md` only (no new .NET Standard planned) | A6 |
| `dotnet/roslyn` | `e8baa584e065da4d66c5b76f5d9457942f8751fb` | Not stated in dossier | `Microsoft.CodeAnalysis.PublicApiAnalyzers.md` (A6); `.editorconfig` RS/IDE severities via contents API only, never cloned (A7) | A6, A7 |
| `dotnet/roslyn-analyzers` | `4e301e92afe5e027796b14c36d5049c855b2e9a7` | Not stated in dossier | Archive-branch consolidation `README.md` only (analyzers moved to dotnet/roslyn and dotnet/sdk) | A6, A7 |
| `dotnet/arcade` | `868c5c3b76acd3f3f9ab32d543070751ec7e63ab` | Not stated in dossier | `Directory.Build.props`, `.editorconfig`, ProjectDefaults.props, SBOM/CodeQL/Signing guidance, dependabot, Renovate/Validation docs | A7, A8 |
| `dotnet/arcade-skills` | `0081c3dbdf23d2ee2eeedba24a2d621ab9378dce` | Not stated in dossier | `dotnet-compliance` binskim-scan skill (local scans are a superset) | A7 |
| `dotnet/format` | `287e8452dfeecb64d914a42d8655bac5beded944` | Not stated in dossier | Archive `README.md` (development moved to dotnet/sdk; use SDK-bundled formatter) | A7 |
| `dotnet/code-analysis` | `d3a5cb6ef8547e36e87c4378cc3e982d9fe1afe7` | Not stated in dossier | `README.md` analyzer modes only; repo last pushed 2022-10-31, stale node12 action — patterns only | A7 |
| `dotnet/reproducible-builds` | `c20713ee540a5e8adea5838ceb1d81aa0186b3b0` | Not stated in dossier | `README.md`, `DotNet.ReproducibleBuilds.props` (GITHUB_ACTIONS detection), Isolated `Sdk.props` | A7, A8 |
| `dotnet/sourcelink` | `f13979e6b07c9f1b50d870607d86917a080304ef` | Not stated in dossier | `README.md` (SDK-included Source Link since .NET 8) | A7 |
| `dotnet/versionsweeper` | `4db106fb89f4c6191a1e3901f953b1aae05331b5` | Not stated in dossier | `.github/workflows/dog-food.yml` cron, `dotnet-versionsweeper.json` 120-day horizon | A7 |
| `dotnet/maintenance-packages` | `eb5b539eeb830403053a3126c7535aaa3fcd91fe` | Not stated in dossier | `Directory.Build.props` (Recommended mode), `README.md` (package-validation baseline), `package-support-policy.md` | A7 |
| `dotnet/dotnet-docker` | `aad7714d07ac749a85f2d5ba4019b29cc1bb3001` | Not stated in dossier | Syft Dockerfile, image-signatures and distroless docs, NativeAOT/trimmed sample Dockerfiles/csproj | A8 |
| `dotnet/org-policy` | `dccfd079278956da9a8bc2dd8e57f8423401dbb5` | Not stated in dossier | `doc/PR19.md`, `doc/PR20.md`, `doc/PR23.md` (branch protection, Actions restriction); PR21 recorded non-applicable as written | A8 |

## File map

| File | Role |
|---|---|
| `docs/research/dotnet-org/a1-skills.md` | A1 — dotnet/skills harvest (37 findings): skill authoring/evals, Blazor/EF/test skills, agentic workflows |
| `docs/research/dotnet-org/a2-aspnetcore-blazor.md` | A2 — ASP.NET Core + Blazor harvest (33 findings): Minimal APIs, OpenAPI, caching, auth, health, Blazor WASM |
| `docs/research/dotnet-org/a3-efcore-data.md` | A3 — EF Core/data harvest (42 findings): DbContext lifetime/pooling, tracking, transactions, migrations, tenancy |
| `docs/research/dotnet-org/a4-runtime-performance.md` | A4 — Runtime/performance harvest (32 findings): pools/Span, frozen collections, source-gen, BenchmarkDotNet, diagnostics tools |
| `docs/research/dotnet-org/a5-reference-architecture.md` | A5 — Reference architecture (30 findings): eShop layering/outbox/versioning, ServiceDefaults resilience, Aspire testing, microsoft/aspire redirect proof |
| `docs/research/dotnet-org/a6-api-language.md` | A6 — API/language design (25 findings): framework design guidelines, nullability/Try, breaking changes, C# 12-15, PublicApiAnalyzers |
| `docs/research/dotnet-org/a7-quality-gates.md` | A7 — Quality gates (24 findings): analyzer tiers/severities, reproducible builds, Source Link, NuGet audit, versionsweeper |
| `docs/research/dotnet-org/a8-security-sdlc.md` | A8 — Security/SDLC (20 findings): SBOM/Syft, signing by digest, distroless/non-root, Dependabot, branch protection, pinned actions |
| `docs/research/dotnet-org/SYNTHESIS.md` | Phase C catalog: 75 deduplicated standards (S01-S75) each with upstream source, baseline gap, priority/effort/risk, blocked flag; Top 10; conflicts; product decisions |
| `docs/research/dotnet-org/IMPROVEMENT-BACKLOG.md` | Phase C backlog: ordered checkable items with exact acceptance commands/greps, files touched, evidence links |
| `docs/research/dotnet-org/README.md` | This index: source table with pinned SHAs, file map, redirect/skills-path notes, unverified items |
| `docs/research/baseline/b1-build-config.md` | B1 baseline: build/config/quality gates (167 measured warnings; absent-settings list) |
| `docs/research/baseline/b2-architecture.md` | B2 baseline: project layering, DTO homes, DI/hosted services, tenancy enforcement, hotspots |
| `docs/research/baseline/b3-data-api.md` | B3 baseline: DbContext/tenant filter, queries/transactions/concurrency, routes/ProblemDetails/auth/rate-limiting |
| `docs/research/baseline/b4-frontend-tests.md` | B4 baseline: Blazor WASM host/state/JS interop/HttpClient, a11y, Tailwind, test projects/counts/coverage |

## Known unverified items (carried, not closed by Phase C)

- **No product code was built or tested in Phase C.** A7 explicitly ran no
  ArggonStores build/format/test; B4 explicitly ran no `dotnet build` or
  `dotnet test` (no bin artifacts existed); A1 ran no upstream eval,
  `skill-validator check`, `check_eval_quality.py`, or `gh aw compile`. Quote
  verification in A1-A8 was against pinned-SHA sparse clones/API snapshots only.
- **B1 environment caveat:** the system `dotnet` cannot build this repo
  (`No .NET SDKs were found`, exit 155); the measured 167-warning build used the
  user-local SDK 11.0.101 (`DOTNET_ROOT=$HOME/.dotnet`). BL0012/BL0016 emit as
  warnings despite `severity = none` in `.editorconfig` — cause not established.
- **B3 not verified (its own log):** runtime query translation, cartesian-result
  behaviour, transaction retry behaviour under failure, migration apply order
  against a live database, rate-limit enforcement under load, and authorisation
  outcomes for metadata-less endpoints were not run — findings are source/grep based.
- **B2 method counts are approximate** (`~` suffix, regex-based) and hotspot line
  counts have a documented off-by-one between the counting script and `wc -l`.
- **A4 stale diagnostics docs:** dotnet/diagnostics counters/trace/gcdump instruction
  files state they are no longer updated; command shapes are workflow evidence only,
  current docs live at learn.microsoft.com (A4 conflict 7).
- **Catalogue rows with `gap unproven - needs measurement`** (baseline silent, no
  line invented): S15 branch protection, S27 value converters, S28 indexes,
  S41 output-cache ordering, S48 Virtualize, S51 pools/Span, S52 frozen/SearchValues,
  S54 TimeProvider, S55 ValueTask/async surface, S57 observability, S58 naming audit,
  S63-S66 skills/evals inventory, S74 bearer forwarding. Each has a measurement-first
  backlog item; none may be quoted as a proven gap.
- **S60 and S75 may already hold locally** (exception shape, SignalR transport);
  their backlog treatment is measure-first. S14/S71 note standards already partly
  met locally (separate CodeQL pipeline, Aspire testing builder in use).
- **A8 negative results kept:** no upstream Scorecard/dependency-review evidence was
  found in the scoped trees (local scorecard.yml is a local observation only);
  `dotnet/eShopSupport/.github` does not exist at the pinned SHA;
  `dotnet/dotnet-docker/CodeQL.yml` is a classifier file, not a CodeQL setup.
- **Archived/stale upstream repos** (patterns only, never dependencies):
  dotnet/razor (to dotnet/roslyn), dotnet/format (to dotnet/sdk),
  dotnet/roslyn-analyzers (to dotnet/roslyn + dotnet/sdk), dotnet/code-analysis
  (last pushed 2022-10-31), dotnet/standard (archive branch, README only).
