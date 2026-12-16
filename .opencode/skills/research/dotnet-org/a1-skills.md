# A1 dotnet/skills

Harvest of `dotnet/skills` for ArggonStores (.NET 11 Clean Architecture Domain/App/Infra/Api, Blazor WASM SPA POS/Manager/Storefront/Marketplace, EF Core + Npgsql, Aspire 17, xUnit + Testcontainers + bUnit + Playwright). Every finding carries source, path, quote, why, applies_to. Findings missing any field were deleted, not written.

## Sources (repo, SHA, license, what we read)

- Repo: `dotnet/skills`, default branch `main`, pinned SHA `a82b402b5196b2a9d9d4f298d19981d5d75d86f6`, commit `Fix dotnet-test routing, eval and grader follow-ups from #1445 (#1462)` (2026-12-15). Pinned via `gh api repos/dotnet/skills/commits/main --jq .sha` after `gh auth status` succeeded (account `Arggon`).
- License: MIT. Evidence: `LICENSE` at the pinned SHA starts `The MIT License (MIT)` / `Copyright (c) .NET Foundation and Contributors`.
- Clone method: sparse clone `--depth 1 --filter=blob:none --sparse` to `/tmp/opencode/dotnet-research/a1/skills`, then `git sparse-checkout set .agents/skills plugins agentic-workflows docs eng tests .github`. No full clone; no other repo writes.
- What we read in full or in load-bearing part: `AGENTS.md`, `README.md`, `CONTRIBUTING.md` (skill proposal, eval design, Quality bar), `.agents/skills/{create-skill,improve-skill-quality,create-skill-test,authoring-github-workflows,create-custom-agent}/SKILL.md` and `improve-skill-quality/references/writing-for-baseline-delta.md`, root `*.experiment.yaml`, `plugins/*/skills/*/SKILL.md` frontmatter for all 90 plugin skills plus bodies of the Blazor / data / test / dotnet11 / routing skills, `plugins/dotnet-test/agents/test-engineer.agent.md` and `plugins/dotnet-msbuild/agents/msbuild.agent.md` representatives, `eng/eval-quality/README.md`, `eng/skill-validator/src/{README.md,Shared/FrontmatterParser.cs}`, `agentic-workflows/{README.md,build-failure-analysis,msbuild-quality-review,test-failure-analysis,unskip-closed-tests}` (README, `aw.yml`, entry workflows, unskip config), `docs/agentic-workflows.md`, `docs/design/pr-triage-workflows.md`, and `tests/` layout (99 `eval.yaml` files counted).
- ArggonStores local facts used for `applies_to`: `Directory.Build.props` sets `net11.0`; `global.json` pins SDK `11.0.100`; `Directory.Packages.props` carries `xunit 2.9.3`, `bunit 2.15.2`, `Microsoft.Playwright 1.66.0`; solution projects are `src/api/ArggonStores.{Domain,Application,Infrastructure,Api}`, `src/blazor/ArggonStores.Web` (`Microsoft.NET.Sdk.BlazorWebAssembly`, `WebAssemblyHostBuilder`), `src/shared/ArggonStores.Shared`, `aspire/ArggonStores.{AppHost,ServiceDefaults}`, `tests/ArggonStores.{Api.Tests,Web.Tests,E2E.Tests}`. There is no `.agents/` or `.github/agents/` directory in ArggonStores today; CI is GitHub Actions (`.github/workflows/ci.yml`, `dotnet build ArggonStores.slnx`, no actionlint job found locally).
- Permalink rule for all findings: `https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/<path>`.

### Inventory — every skill (group source + path, then one-line purpose)

Counts at the pinned SHA: 17 plugins, 90 plugin `SKILL.md` files, 5 repo-authoring skills under `.agents/skills/`, 16 `*.agent.md` custom agents, 99 `tests/**/eval.yaml`.

Authoring skills — group source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.agents/skills (path prefix `.agents/skills/`)

| Skill | Purpose |
|---|---|
| `create-skill` | Scaffold a new skill and write a `description` the runtime will route to. |
| `create-skill-test` | Scaffold/resize a Vally `eval.yaml` (stimuli/graders/rubric), size for statistical power. |
| `improve-skill-quality` | Diagnose a skill/agent that loses to baseline, fails to activate, or is underpowered; classify before editing. |
| `authoring-github-workflows` | Author/review GitHub Actions YAML safely (quoting `${{ }}` scalars, actionlint gate). |
| `create-custom-agent` | Scaffold `.agent.md` custom agents with tools, subagents, and handoffs. |

Plugin `dotnet` — group source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet/skills (path prefix `plugins/dotnet/skills/`)

| Skill | Purpose |
|---|---|
| `csharp-expert` | Router/front door: send C#/.NET requests to the narrowest installed specialist or marketplace plugin. |
| `csharp-refactoring` | Behavior-preserving C# refactor (rename/extract/move) with a classification gate before editing. |
| `dotnet-breaking-changes` | Check shipped-library/API-surface compatibility before changing public contracts. |
| `msbuild` | MSBuild/SDK/NuGet build troubleshooting and authoring; binlog-first workflow. |
| `setup-local-sdk` | Install a pinned/preview .NET SDK locally/project-locally without machine-wide changes. |

Plugin `dotnet11` — group source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet11/skills (path prefix `plugins/dotnet11/skills/`)

| Skill | Purpose |
|---|---|
| `process-api-net11` | .NET 11 `System.Diagnostics.Process`/`SafeProcessHandle`: launch, capture without pipe deadlock, timeouts. |
| `system-text-json-net11` | .NET 11 `JsonNamingPolicy.PascalCase` and generic `GetTypeInfo<T>`/`TryGetTypeInfo<T>`. |

Plugin `dotnet-advanced` — group source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-advanced/skills (path prefix `plugins/dotnet-advanced/skills/`)

| Skill | Purpose |
|---|---|
| `csharp-scripts` | Run file-based C# apps with the .NET CLI when no project is wanted. |
| `dotnet-pinvoke` | Correct P/Invoke/LibraryImport: signatures, string marshalling, `SafeHandle` lifetime. |
| `nuget-trusted-publishing` | Set up NuGet trusted publishing (OIDC) on GitHub Actions instead of long-lived API keys. |
| `vectorization` | Design/optimize/review SIMD code (`Vector<>`, TensorPrimitives, hardware intrinsics). |

Plugin `dotnet-ai` — group source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-ai/skills (path prefix `plugins/dotnet-ai/skills/`)

| Skill | Purpose |
|---|---|
| `technology-selection` | Choose .NET AI/ML tech (ML.NET, MEAI, Agent Framework, RAG/MCP) and implement it. |

Plugin `dotnet-aspnetcore` — group source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-aspnetcore/skills (path prefix `plugins/dotnet-aspnetcore/skills/`)

| Skill | Purpose |
|---|---|
| `convert-blazor-server-to-webapp` | Convert pre-.NET 8 Blazor Server (`AddServerSideBlazor`/`MapBlazorHub`) to Blazor Web App. |
| `dotnet-webapi` | ASP.NET Core Web API endpoints with HTTP semantics, OpenAPI metadata, centralized error handling. |

Plugin `dotnet-blazor` — group source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-blazor/skills (path prefix `plugins/dotnet-blazor/skills/`)

| Skill | Purpose |
|---|---|
| `add-aspire-to-blazor` | Add Aspire 17 + .NET 11 service discovery/proxy/browser telemetry to an existing Blazor WASM/Web App. |
| `author-component` | Create/review `.razor` components: `[Parameter]` down, `EventCallback` up, lifecycle, disposal. |
| `collect-user-input` | Blazor forms, validation, search/filter panels, file uploads. |
| `configure-auth` | Blazor auth (`[Authorize]`, AuthorizeView, roles) accounting for render mode. |
| `coordinate-components` | Share state between non-parent/child components (cascading values, scoped services). |
| `create-blazor-project` | Scaffold a new Blazor web app/site. |
| `fetch-and-send-data` | API calls and async lifecycles in Blazor; HttpClient registration per render mode. |
| `plan-ui-change` | Decompose a complex Blazor UI feature into focused components before building. |
| `support-prerendering` | Fix prerender duplicate loads/flicker; persist state prerender-to-interactive. |
| `use-igniteui-blazor` | Add/configure Ignite UI for Blazor Lite components. |
| `use-js-interop` | JS interop both directions, collocated `.razor.js` modules. |

Plugin `dotnet-data` — group source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-data/skills (path prefix `plugins/dotnet-data/skills/`)

| Skill | Purpose |
|---|---|
| `create-datadriven-aspnetcore` | Hand-generate ASP.NET Core CRUD (Razor Pages/Blazor/MVC/Minimal API) over EF Core without CLI scaffolders. |
| `optimizing-ef-core-queries` | Review/optimize EF Core data access: N+1, round-trips, tracking, bulk writes, `DbContext` lifetime. |

Plugin `dotnet-diag` — group source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-diag/skills (path prefix `plugins/dotnet-diag/skills/`)

| Skill | Purpose |
|---|---|
| `analyzing-dotnet-performance` | Scan for ~50 .NET performance anti-patterns (async/memory/strings/LINQ/regex/IO) with severity tiers. |
| `android-tombstone-symbolication` | Symbolicate .NET frames in Android tombstones via BuildIds/PC offsets. |
| `apple-crash-symbolication` | Symbolicate .NET frames in Apple `.ips` crash logs via UUIDs/addresses. |
| `clr-activation-debugging` | Diagnose .NET Framework CLR activation (mscoree/CLRLoad logs). |
| `dotnet-trace-collect` | Choose and capture diagnostic artifacts for production performance diagnosis. |
| `dump-collect` | Configure/collect crash dumps for CoreCLR/NativeAOT. |
| `microbenchmarking` | Create/run/review BenchmarkDotNet benchmarks. |

Plugin `dotnet-experimental` — group source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-experimental/skills (path prefix `plugins/dotnet-experimental/skills/`)

| Skill | Purpose |
|---|---|
| `exp-mock-usage-analysis` | Audit mock usage by tracing setups through production execution paths (dead/replaceable mocks). |
| `exp-test-maintainability` | Detect duplicate/copy-paste test boilerplate and structural test-suite maintainability issues. |

Plugin `dotnet-maui` — group source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-maui/skills (path prefix `plugins/dotnet-maui/skills/`)

| Skill | Purpose |
|---|---|
| `dotnet-maui-doctor` | Diagnose/fix MAUI dev environment (SDK/workloads/JDK/Android SDK/Xcode/Windows SDK). |
| `maui-app-lifecycle` | MAUI app/Window lifecycle states and events. |
| `maui-collectionview` | MAUI `CollectionView` layouts, selection, grouping, templates. |
| `maui-data-binding` | MAUI XAML/C# compiled bindings, converters, modes. |
| `maui-dependency-injection` | MAUI DI in `MauiProgram.cs`, lifetimes. |
| `maui-safe-area` | .NET 10+ `SafeAreaEdges`/edge-to-edge layout. |
| `maui-shell-navigation` | MAUI Shell navigation (Flyout/TabBar/URI routing). |
| `maui-theming` | MAUI light/dark theming via `AppThemeBinding`/`DynamicResource`. |

Plugin `dotnet-msbuild` — group source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-msbuild/skills (path prefix `plugins/dotnet-msbuild/skills/`)

| Skill | Purpose |
|---|---|
| `binlog-failure-analysis` | Diagnose build failures from MSBuild binary logs. |
| `binlog-generation` | Generate binlogs (`-bl`) for build/test/pack/publish/restore diagnostics. |
| `build-parallelism` | Analyze MSBuild scheduling/`-m` scaling across projects. |
| `build-perf-baseline` | Establish cold/warm/incremental/no-op build baselines before optimizing. |
| `build-perf-diagnostics` | Diagnose bottlenecks from binlog timelines and Target/Task summaries. |
| `check-bin-obj-clash` | Find `OutputPath`/`IntermediateOutputPath` collisions between projects/TFM variants. |
| `copy-to-output-directory` | Choose `CopyToOutputDirectory` modes (Never/PreserveNewest/Always/IfDifferent). |
| `directory-build-organization` | Organize repeated policy/versions across `Directory.Build.*` hierarchies. |
| `eliminate-redundant-restores` | Remove repeated NuGet restores in multi-step builds safely. |
| `eval-performance` | Diagnose MSBuild evaluation cost before targets run. |
| `extension-points` | MSBuild import/hook discovery (`CustomBefore/After`, NuGet auto-imports, buildTransitive). |
| `find-repeated-work-within-one-build` | Audit executed-task counts/batch costs within one invocation. |
| `including-generated-files` | Integrate targets that create source/Content/None artifacts into the build. |
| `incremental-build` | Fix rebuild-always incremental/no-op builds (Inputs/Outputs). |
| `item-management` | Concrete `ItemGroup` questions: Include/Remove/Update, transforms, batching. |
| `msbuild-antipatterns` | MSBuild anti-patterns (excluding explicit legacy-to-SDK-style modernization). |
| `msbuild-modernization` | Convert legacy non-SDK projects to SDK-style. |
| `property-patterns` | Fix MSBuild property defects: conditions, defaults, append vs overwrite. |
| `resolve-project-references` | Interpret `ResolveProjectReferences` time in performance summaries. |
| `target-authoring` | Canonical custom-target authoring; fix broken SDK target chains. |
| `troubleshoot-binlog-mcp` | Diagnose binlog MCP `CONNECTION_CLOSED`/startup failures. |

Plugin `dotnet-nuget` — group source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-nuget/skills (path prefix `plugins/dotnet-nuget/skills/`)

| Skill | Purpose |
|---|---|
| `convert-to-cpm` | Convert projects/solutions to NuGet Central Package Management (`Directory.Packages.props`). |

Plugin `dotnet-template-engine` — group source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-template-engine/skills (path prefix `plugins/dotnet-template-engine/skills/`)

| Skill | Purpose |
|---|---|
| `template-authoring` | Create/validate custom `dotnet new` templates from existing projects. |
| `template-comparison` | Compare templates side by side to help selection. |
| `template-discovery` | Find/inspect/compare available `dotnet new` templates from natural language. |
| `template-instantiation` | Create projects from templates with validated parameters/defaults/CPM. |
| `template-smart-defaults` | Apply cross-parameter defaults without overriding explicit user values. |
| `template-validation` | Validate custom templates (fields, shortName conflicts, constraints) pre-publish. |

Plugin `dotnet-test` — group source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-test/skills (path prefix `plugins/dotnet-test/skills/`)

| Skill | Purpose |
|---|---|
| `dotnet-test-runner` | Non-obvious `dotnet test` commands/filters/platforms/MTP/coverage/CRAP; dormant for routine runs. |
| `dotnet-testability` | Audit/replace static dependencies (`DateTime.Now`, `File.*`, `Guid`, …) behind minimal seams. |
| `test-authoring` | Always use before writing/fixing/scaffolding tests or finding untested sources (any language). |
| `test-evidence` | Trait tagging, red-green proof for an identified change, mutation-gap verification/closure. |
| `test-review` | Read-only test-quality review/grading: weak, tautological, flaky, smell audits. |

Plugin `dotnet-test-migration` — group source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-test-migration/skills (path prefix `plugins/dotnet-test-migration/skills/`)

| Skill | Purpose |
|---|---|
| `migrate-mstest-v1v2-to-v3` | Upgrade MSTest v1/v2 projects to v3. |
| `migrate-mstest-v3-to-v4` | Upgrade MSTest 3.x to 4.x and fix v4 breaks. |
| `migrate-nunit-to-mstest` | Convert NUnit tests to MSTest v4 preserving VSTest/MTP. |
| `migrate-vstest-to-mtp` | Switch tests/CI from VSTest to Microsoft.Testing.Platform. |
| `migrate-xunit-to-mstest` | Convert xUnit v2/v3 tests to MSTest v4. |
| `migrate-xunit-to-xunit-v3` | Migrate xUnit v2 to xUnit v3 (`OutputType=Exe`, CPM, runner preservation). |

Plugin `dotnet-upgrade` — group source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-upgrade/skills (path prefix `plugins/dotnet-upgrade/skills/`)

| Skill | Purpose |
|---|---|
| `dotnet-aot-compat` | Make projects NativeAOT/trimming compatible (resolve IL trim/AOT warnings). |
| `migrate-dotnet10-to-dotnet11` | Migrate net10.0 to net11.0 and resolve .NET 11/C# 15 breaking changes. |
| `migrate-dotnet8-to-dotnet9` | Migrate net8.0 to net9.0. |
| `migrate-dotnet9-to-dotnet10` | Migrate net9.0 to net10.0. |
| `migrate-nullable-references` | Enable nullable reference types project-wide and resolve warnings. |
| `thread-abort-migration` | Migrate `Thread.Abort` usage to cooperative cancellation. |

Plugin `dotnet-winforms` — group source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-winforms/skills (path prefix `plugins/dotnet-winforms/skills/`)

| Skill | Purpose |
|---|---|
| `winforms-expert` | Create/modify/debug/review Windows Forms apps when a concrete WinForms marker is present. |

Custom agents (not skills; group source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-test/agents, plus `plugins/dotnet-msbuild/agents/`, `plugins/dotnet-diag/agents/`, `plugins/dotnet-template-engine/agents/`, `plugins/dotnet-test-migration/agents/`): `test-engineer` (single entry point routing test work to specialists), `test-quality-auditor`, `testability-migration`, `code-testing-{researcher,planner,implementer,builder,tester,fixer,linter}`, `msbuild` (routes to build-perf/msbuild-code-review), `build-perf`, `msbuild-code-review`, `optimizing-dotnet-performance` (dotnet-diag), `template-engine`, `test-migration` (dotnet-test-migration orchestrator). 16 `*.agent.md` files total.

## Findings

### Finding 1 — Minimum frontmatter is only `name` + `description`

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/CONTRIBUTING.md
path: CONTRIBUTING.md
quote: "The `SKILL.md` is required to have front-matter at a minimum:"
why: ArggonStores can adopt the portable Agent Skills minimum verbatim instead of inventing a local schema per skill.
applies_to: repo-wide (future `.agents/skills/` or `plugins/` skills); template in `CONTRIBUTING.md` shows `name: <skill-name>` / `description: <description of what the skill does, when to use it, and when not to use it>`

### Finding 2 — `description` is the router: action verb + USE FOR / DO NOT USE FOR, 1,024-char budget, no XML tags

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.agents/skills/create-skill/SKILL.md
path: .agents/skills/create-skill/SKILL.md
quote: "The `description` is the **only** text the runtime sees when deciding whether to load the skill."
why: A POS/Manager Blazor skill that does not carry the user's own words (barcode, ESC/POS, stock) in `description` will never activate, regardless of body quality.
applies_to: repo-wide; e.g. future skills for `src/blazor/ArggonStores.Web/Components/` (POS) and `src/api/ArggonStores.Api/Controllers/` — template is `description: <what it does>. USE FOR: <symptoms, error codes, artifact names, quoted user requests>. DO NOT USE FOR: <nearby-but-wrong intents, with the skill that owns them>.`

### Finding 3 — Name rules: lowercase, hyphens, 1–64 chars, no leading/trailing/consecutive hyphens

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.agents/skills/create-skill/SKILL.md
path: .agents/skills/create-skill/SKILL.md
quote: "- Contains only lowercase letters, numbers, and hyphens" (Step 1 also requires 1–64 chars, no leading/trailing or consecutive hyphens)
why: Deterministic kebab names let ArggonStories mirror plugin/skill/test directory names exactly and pass `skill-validator check` without a rename pass.
applies_to: repo-wide (future skill directory names must match frontmatter `name` exactly)

### Finding 4 — Body under 500 lines; progressive disclosure via `references/` (plus `scripts/`, `assets/`)

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/CONTRIBUTING.md
path: CONTRIBUTING.md
quote: "Keep the SKILL.md body under 500 lines for optimal performance. Split content into separate files when you approach this limit. Use a progressive disclosure pattern, referring to those files from the SKILL.md file where needed."
why: Blazor/EF/test skills for a multi-surface POS+Marketplace app will blow past 500 lines if kept monolithic; references keep the common path cheap and load-on-demand.
applies_to: repo-wide; layout prescribed by finding 5. Live example: `plugins/dotnet-test/skills/dotnet-test-runner/` has `SKILL.md` + 11 `references/*.md` + 3 `scripts/*.ps1`

### Finding 5 — Optional bundled directories and relative-path rule

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.agents/skills/create-skill/SKILL.md
path: .agents/skills/create-skill/SKILL.md
quote: "Reference bundled files with paths relative to the directory that contains `SKILL.md`, such as `references/details.md` or `scripts/validate.ps1`."
why: ArggonStores skills installed into a checkout/worktree must resolve references relative to the skill folder, not the workspace root, or staging in evals silently drops coverage.
applies_to: repo-wide; prescribed tree is `SKILL.md` + optional `scripts/` (executable code) + `references/` (loaded on demand) + `assets/` (templates/images/data)

### Finding 6 — Recommended body sections and validation checklist

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.agents/skills/create-skill/SKILL.md
path: .agents/skills/create-skill/SKILL.md
quote: "1. **Purpose**: One paragraph describing the outcome" (template continues When to Use / When Not to Use / Inputs / Workflow / Validation / Common Pitfalls)
why: The template forces each ArggonStores skill to state observable validation (build/test command) up front, matching this repo's `dotnet build`/`dotnet test` gates.
applies_to: repo-wide; CONTRIBUTING adds the same six sections as the skill checklist (Purpose, When/When-not, Inputs, Workflow with checkpoints, Validation, Failure modes/recovery)

### Finding 7 — Write for delta over baseline: encode decisions, do not restate known APIs

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.agents/skills/improve-skill-quality/references/writing-for-baseline-delta.md
path: .agents/skills/improve-skill-quality/references/writing-for-baseline-delta.md
quote: "Every skill in this repo is scored head-to-head against the *same model with no skill loaded*."
why: An `optimizing-ef-core-queries`-style skill for Npgsql must encode ArggonStores-specific traps (store-scoping, `DbContext` lifetime in workers), not EF API reference prose the model already knows.
applies_to: `src/api/ArggonStores.Infrastructure/Data/`, `src/api/ArggonStores.Application/` (all EF/POS query paths)

### Finding 8 — Output contract: "when A, do B, never C, verify D" tables beat plausible alternatives

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/CONTRIBUTING.md
path: CONTRIBUTING.md (Quality bar)
quote: "- Prefer "when A, do B, never C, verify D" tables over lists of plausible alternatives, and end with"
why: POS flows (cash shift, ESC/POS receipt, stock void) need one mandated verdict/command shape the eval can assert, not advisory prose.
applies_to: repo-wide; `src/blazor/ArggonStores.Web/Pages/`, `src/blazor/ArggonStores.Web/Components/` POS flows

### Finding 9 — Every skill needs `eval.yaml` in the same PR, at `tests/<plugin>/<skill-name>/`

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.agents/skills/create-skill/SKILL.md
path: .agents/skills/create-skill/SKILL.md
quote: "A skill without an `eval.yaml` has no evidence that it improves on the baseline. Use `create-skill-test` to add one in the same pull request"
why: Without a paired eval under `tests/`, an ArggonStores skill is unevaluated documentation — the upstream gate treats that as no evidence of value.
applies_to: repo-wide; mirror path `tests/<plugin>/<skill-name>/eval.yaml`; exception only for `disable-model-invocation: true` reference catalogs (covered via consumer evals)

### Finding 10 — Vally schema: `stimuli:` / `graders:` / `defaults:`; `scenarios:`/`assertions:` and top-level `config:` no longer load

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.agents/skills/create-skill-test/SKILL.md
path: .agents/skills/create-skill-test/SKILL.md
quote: "The spec is Vally format. Every eval in this repo uses `stimuli:` and `graders:`; `scenarios:` and `assertions:` are a pre-Vally format that no longer loads."
why: Copying an old `scenarios/assertions` or `config:` skeleton into ArggonStores evals would produce a spec the production Vally loader rejects.
applies_to: repo-wide (`tests/**/eval.yaml` skeleton: `name`, `description`, `type: capability`, `defaults: {timeout, runs}`, `stimuli[]` with `name/prompt/tags/environment/graders/rubric`)

### Finding 11 — Statistical power: ≥5 distinct stimuli, sign test p≤0.05 over discordant votes; `runs` never clears the floor

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.agents/skills/create-skill-test/SKILL.md
path: .agents/skills/create-skill-test/SKILL.md
quote: "**Distinct stimuli ≥ 5**, else the verdict is `underpowered` — never a pass, never a regression."
why: At exactly 5 stimuli one tie is fatal (4 discordant, p≥0.0625), so ArggonStores evals for Blazor/EF skills must budget 7–8+ independent stimuli, not 5 prompts × 5 runs.
applies_to: repo-wide; table at SHA: ≤4 discordant = no pass; 5–7 = zero losses only; 8 = one loss survivable (7W/1L, p=0.035)

### Finding 12 — Experiment YAML shape: vary `/environment/skills`, baseline/skilled/plugin arms, never set `runs` in overrides

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/dotnet-skills.experiment.yaml
path: dotnet-skills.experiment.yaml
quote: "#   - baseline: no skills loaded (a true skill-free control)"
why: The experiment file is the reusable harness contract: setting `runs` in overrides would overwrite every eval's own reliability budget, and omitting the plugin arm hides menu-crowding activation failures.
applies_to: repo-wide; shape is `name`, `evals: [tests/*/!(agent.*)/eval.yaml]`, `overrides: {model, judge_model}`, `vary: [/environment/skills]`, `baseline: baseline`, `variants: {baseline: {environment: {skills: []}}, skilled: {environment: {skills: [plugins/${eval.grandparent}/skills/${eval.parent}]}}}`

### Finding 13 — Deterministic graders first: golden acceptance, mutation rejection, complete-state check

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.agents/skills/create-skill-test/SKILL.md
path: .agents/skills/create-skill-test/SKILL.md
quote: "1. **Golden acceptance:** materialize the fixture and apply the `golden_patch`, if any. The golden workspace and final `golden_trajectory` response must pass every deterministic grader that applies to them."
why: For ArggonStores, a Blazor component eval must prove the golden patch builds/passes bUnit and a realistic mutation (mutated `[Parameter]`, missing `IAsyncDisposable`) fails the grader — otherwise the grader enforces nothing.
applies_to: `tests/` (future evals for `src/blazor/ArggonStores.Web/`, `tests/ArggonStores.Web.Tests/`); grader types are `output-matches/contains`, `file-exists/contains`, `run-command`, `exit-success`, `prompt`

### Finding 14 — Rubric items are outcome-shaped; never reward using the skill

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.agents/skills/create-skill-test/SKILL.md
path: .agents/skills/create-skill-test/SKILL.md
quote: "**outcome** | Whether the agent reached a correct result — WHAT, not HOW | Target this"
why: Rubrics that reward technique/vocabulary inflate overfit scores and measure activation the harness already reports separately.
applies_to: repo-wide; classify each rubric item outcome/technique/vocabulary, target outcome, minimize technique, avoid vocabulary; prompts must never name the skill or quote its vocabulary

### Finding 15 — Dormancy guards: `expect_activation: "false"` alone, never with `reject_skills`; plus no-op guard for rewrites

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.agents/skills/create-skill-test/SKILL.md
path: .agents/skills/create-skill-test/SKILL.md
quote: "> **Never combine `expect_activation: false` with `constraints.reject_skills`.** That forces the skilled arm to run skill-free, so the harness cannot observe whether the target skill hijacks the request."
why: A POS skill must prove it stays dormant on, e.g., a pure Domain invariant question, and a refactoring skill must prove it leaves already-correct code untouched.
applies_to: repo-wide; dormancy stimulus = natural off-target prompt + quoted-string tag `expect_activation: "false"` + graders on recognition/restraint/redirection; dormancy does not vote and does not count toward the 5-stimulus floor

### Finding 16 — Fixture rules: git-tracked, behaves as assumed, guarded expected failures, complete file set

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.agents/skills/create-skill-test/SKILL.md
path: .agents/skills/create-skill-test/SKILL.md
quote: "**Every referenced fixture must be tracked by git.** `.gitignore` (e.g. `coverage*.xml`) has silently swallowed a committed fixture: the eval passed locally and failed at setup in CI. Verify with `git ls-files`, not by looking at the working tree."
why: ArggonStores `.gitignore` + generated `bin/obj` artifacts make untracked-fixture failures likely; healthy fixtures must build, broken ones must fail only for the named reason.
applies_to: repo-wide; also: guard expected-failing setup with `|| exit 0`, never clean up a directory containing `SKILL.md`, preserve/check the complete in-scope file set

### Finding 17 — Classify the failure before editing any skill content (fixture → harness → reliability → power → design → content → routing → cost)

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.agents/skills/improve-skill-quality/SKILL.md
path: .agents/skills/improve-skill-quality/SKILL.md
quote: "Classify first, then fix." (intro: "The single most common mistake in this repo is rewriting skill prose in response to a verdict whose real cause was the eval, the fixtures, or the harness.")
why: Rewriting a Blazor skill after an underpowered or fixture-broken verdict wastes the fix and hides the real defect in `tests/` fixtures or the harness.
applies_to: repo-wide; workflow requires quoting a losing trial + judge reason before any content edit, and confirming zero errored/unmatched trials before reading a verdict as measured

### Finding 18 — Repo gate commands: `skill-validator check`, `check_eval_quality.py`, production runner at normal concurrency/timeout

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/AGENTS.md
path: AGENTS.md
quote: "Before pushing eval changes, run `python eng/eval-quality/check_eval_quality.py`. It blocks 22 structural defect classes documented in `eng/eval-quality/README.md` that can corrupt a real evaluation result."
why: These two commands are the copyable pre-push gate for any ArggonStores skill work; a serial-only or enlarged-timeout local pass explicitly does not count as evidence upstream.
applies_to: repo-wide; `dotnet run --project eng/skill-validator/src/SkillValidator.csproj -- check --plugin ./plugins/<plugin>` and `./eng/run-skill-evals.sh <plugin> <skill-name>` (Vally for skills; `skill-validator evaluate` native lane for agents/workflows)

### Finding 19 — Custom-agent contract: `.agent.md` frontmatter fields and handoffs

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.agents/skills/create-custom-agent/SKILL.md
path: .agents/skills/create-custom-agent/SKILL.md
quote: "| `description` | Yes | Placeholder text shown in chat input |" (table also lists `name`, `argument-hint`, `tools`, `agents`, `model`, `handoffs`, `user-invokable`, `disable-model-invocation`, `target`, `mcp-servers`)
why: If ArggonStores adds specialists (POS, EF/Npgsql, test-engineer), the reusable shape is tools allow-list + `agents` subagent list + handoff label/agent/prompt, not a second ad-hoc persona format.
applies_to: repo-wide (future `.github/agents/*.agent.md`); live shape in `plugins/dotnet-test/agents/test-engineer.agent.md`: `name`, `description`, `user-invocable: true`, `disable-model-invocation: false`, `agents: [test-quality-auditor, …]`, `license: MIT`

### Finding 20 — GitHub workflows: unquoted `#` in `${{ }}` truncates the scalar; gate with pinned actionlint

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.agents/skills/authoring-github-workflows/SKILL.md
path: .agents/skills/authoring-github-workflows/SKILL.md
quote: "run-name: ${{ inputs.pr_number != '' && format('Evaluate PR #{0} @ {1}', inputs.pr_number, inputs.head_sha) || '' }}" (shown as the BAD example; fix is double-quoting the whole scalar)
why: ArggonStores workflows with `run-name`/`if`/`env` expressions containing `#`, `: `, or leading specials will parse as YAML yet fail to load on GitHub with zero jobs started.
applies_to: `.github/workflows/*.yml` (ci, ci-local, cla, codeql, deploy, provision, release, scorecard); validate with pinned `actionlint` (`ACTIONLINT_VERSION=1.7.7` + SHA256 check in the skill) via `./actionlint -shellcheck= -pyflakes= -color .github/workflows/*.yml` — YAML-only lint is explicitly not proof

### Finding 21 — Blazor component core rules: parameters down, EventCallback up, never mutate `[Parameter]`

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-blazor/skills/author-component/SKILL.md
path: plugins/dotnet-blazor/skills/author-component/SKILL.md
quote: "- Data flows **down** via `[Parameter]`. Events flow **up** via `EventCallback<T>` (never `Action`/`Func`)."
why: POS components (`ProductSearch`, `ProductPicker`, `Cart`) reused across POS/Storefront/Marketplace pages break silently when parameters are mutated or `Action` callbacks hide re-render needs.
applies_to: `src/blazor/ArggonStores.Web/Components/`, `src/blazor/ArggonStores.Web/Pages/`, guarded by `tests/ArggonStores.Web.Tests/` (bUnit); companion rules in the same list: copy to private field in `OnParametersSet`, never `required/init` (BL0007), handle loading/empty/loaded/error, `@key` on loops, `IReadOnlyList<T>` parameters

### Finding 22 — Blazor sibling partitioning is by discriminator, stated in both descriptions

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-blazor/skills/author-component/SKILL.md
path: plugins/dotnet-blazor/skills/author-component/SKILL.md
quote: "DO NOT USE FOR: creating new projects (use create-blazor-project), JavaScript interop or calling browser APIs from Blazor (use use-js-interop), forms and validation (use collect-user-input), prerendering issues (use support-prerendering)"
why: Without mirrored exclusions, a "validate the product form" prompt activates `author-component` instead of `collect-user-input` and produces a component with no validation story.
applies_to: `src/blazor/ArggonStores.Web/` (ProductFormModal, search/filter panels); partition on the real discriminator (JS interop vs forms vs data vs prerender), not the topic "Blazor"

### Finding 23 — Blazor WASM data access: `HttpClient` only, no direct server/`DbContext` access

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-blazor/skills/fetch-and-send-data/SKILL.md
path: plugins/dotnet-blazor/skills/fetch-and-send-data/SKILL.md
quote: "| WebAssembly | Browser-side: `HttpClient` only. No direct server access. |"
why: ArggonStores.Web is standalone Blazor WebAssembly (`Microsoft.NET.Sdk.BlazorWebAssembly`, `WebAssemblyHostBuilder`), so any skill telling a component to inject `DbContext`/services is wrong for POS/Manager/Storefront.
applies_to: `src/blazor/ArggonStores.Web/Program.cs`, `src/blazor/ArggonStores.Web/Services/` (`AddHttpClient` named/typed clients); Server/Auto rows of that table do not apply here

### Finding 24 — Aspire-to-Blazor gate is exactly .NET 11 + Aspire 17, with a `compatibility:` frontmatter field

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-blazor/skills/add-aspire-to-blazor/SKILL.md
path: plugins/dotnet-blazor/skills/add-aspire-to-blazor/SKILL.md
quote: "compatibility: Requires .NET 11.0 or later and Aspire 17.0 or later. The browser recipes require Aspire.Hosting.Blazor."
why: ArggonStores sits exactly on that floor (`net11.0` in `Directory.Build.props`, Aspire 17 in README), so this is the rare upstream skill whose prerequisites match without adaptation — but browser recipes additionally need the `Aspire.Hosting.Blazor` package (prerelease selection rules apply).
applies_to: `aspire/ArggonStores.AppHost/`, `aspire/ArggonStores.ServiceDefaults/`, `src/blazor/ArggonStores.Web/`; workflow is service discovery + same-origin API proxying + browser OpenTelemetry to the Aspire dashboard, and it explicitly excludes AppHost databases/containers unrelated to the Blazor front end

### Finding 25 — EF Core review method: trace to execution, count operations/transactions, track shared `DbContext`

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-data/skills/optimizing-ef-core-queries/SKILL.md
path: plugins/dotnet-data/skills/optimizing-ef-core-queries/SKILL.md
quote: "2. Trace each query to execution or enumeration. Check whether operators bind to `Queryable` or `Enumerable`, including inside helpers; an `IEnumerable` can remain a deferred database sequence."
why: POS stock/order queries and background workers are where hidden `SaveChanges`, premature materialization, and overlapping `DbContext` operations hide; counting round-trips on the calling path catches N+1 that a per-query read misses.
applies_to: `src/api/ArggonStores.Infrastructure/Data/`, `src/api/ArggonStores.Infrastructure/Repositories/`, `src/api/ArggonStores.Application/` services; explicitly not for Dapper/raw ADO.NET

### Finding 26 — Web API skill owns HTTP semantics/OpenAPI/error handling and excludes EF work to the data skill

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-aspnetcore/skills/dotnet-webapi/SKILL.md
path: plugins/dotnet-aspnetcore/skills/dotnet-webapi/SKILL.md
quote: "DO NOT USE FOR: general C# coding style, EF Core data access or query" (continuation names optimizing-ef-core-queries, frontend/Blazor, gRPC, SignalR)
why: Keeping the API/Blazor/EF discriminators disjoint prevents one mega-skill from owning ArggonStores.Api controllers, WASM HTTP clients, and Npgsql queries at once.
applies_to: `src/api/ArggonStores.Api/Controllers/`, `src/api/ArggonStores.Api/Startup/`, `src/api/ArggonStores.Api/Middleware/` (status codes, OpenAPI metadata, `.http` files, global error handling)

### Finding 27 — Test-work partitioning: authoring vs review (strict read-only) vs evidence vs runner vs testability

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-test/skills/test-review/SKILL.md
path: plugins/dotnet-test/skills/test-review/SKILL.md
quote: "Do not edit files (including temporary files), build, restore, install tooling, run tests, execute or import code under review, apply or execute mutations, post a PR comment, or invoke or delegate to another agent or skill."
why: The five-way split (test-authoring writes, test-review only grades, test-evidence proves red-green/mutation, dotnet-test-runner selects commands, dotnet-testability adds seams only on opt-in) maps cleanly onto xUnit+bUnit suites and stops a "review" from silently editing tests.
applies_to: `tests/ArggonStores.Api.Tests/`, `tests/ArggonStores.Web.Tests/`, `tests/ArggonStores.E2E.Tests/`; `test-authoring` description claims "ALWAYS USE before writing, adding, generating, fixing…tests", `dotnet-testability` requires explicit opt-in before production edits (`DateTime.Now`→`TimeProvider`, `File.*`→`IFileSystem` seams)

### Finding 28 — `dotnet-test-runner`: route-by-intent references, and stay dormant for routine `dotnet test`

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-test/skills/dotnet-test-runner/SKILL.md
path: plugins/dotnet-test/skills/dotnet-test-runner/SKILL.md
quote: "Stay dormant for routine dotnet test runs during bug fixing or verification, even when picking a filter yourself."
why: ArggonStores CI and local runs (`dotnet test --filter "Category!=E2E"`) must not pay skill-activation cost for a known command, while zero-test/filter-mismatch/coverage cases need the platform-detection references.
applies_to: `tests/`, `.github/workflows/ci.yml` ("Run API and Web tests with coverage"); intent table reads only matching `references/{run-tests,platform-detection,filter-syntax,command-mode,mtp-hot-reload,coverage-analysis,crap-score}.md` files, in parallel when independent

### Finding 29 — .NET 11 skills are gated `USE ONLY` on `net11.0` and start with an SDK capability probe

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet11/skills/system-text-json-net11/SKILL.md
path: plugins/dotnet11/skills/system-text-json-net11/SKILL.md
quote: "PascalCase JSON property or dictionary-key names without writing a custom naming policy" (description gated "USE ONLY when the user is targeting net11.0 or later")
why: ArggonStores is uniformly `net11.0`, so the PascalCase/`GetTypeInfo<T>` guidance applies directly — but only after the Step 0 `dotnet --list-sdks` probe confirms an SDK that can target `net11.0` (global.json pins 11.0.100).
applies_to: `src/api/ArggonStores.Api/`, `src/shared/ArggonStores.Shared/`, `src/blazor/ArggonStores.Web/Serialization/` (JSON naming/metadata); sibling `process-api-net11` carries the same gate and must not be applied to shell-association (open URL/document) requests

### Finding 30 — Router skill pattern: narrowest installed specialist first, marketplace catalog in `references/`

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet/skills/csharp-expert/SKILL.md
path: plugins/dotnet/skills/csharp-expert/SKILL.md
quote: "Act as the front door for C# and .NET work. Determine what the user wants, identify the kind of solution that owns the work, invoke the narrowest installed specialist"
why: A single ArggonStores front-door skill can route POS-Blazor vs EF-Core vs test vs MSBuild requests to the narrow specialist and give exact install steps when it is missing, instead of every skill restating routing.
applies_to: repo-wide (future `.agents/skills/csharp-expert`-style router); routing contract: classify → inspect smallest file set → compare runtime descriptions → invoke via skill tool as first external action for execution requests; missing specialist degrades confidence, it does not auto-stop the task

### Finding 31 — Behavior-preserving refactoring gate: classify first, rename by bindings not text

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet/skills/csharp-refactoring/SKILL.md
path: plugins/dotnet/skills/csharp-refactoring/SKILL.md
quote: "A refactor changes **structure**, never observable **behavior**. Do the edit with binding-aware tools, then confirm behavior held with a build + the relevant tests."
why: Clean Architecture refactors across Domain/Application/Infrastructure must separate structural ops from behavior/contract changes (which hand off to upgrade/breaking-changes), and textual rename corrupts strings/reflection/`#if` branches.
applies_to: `src/api/ArggonStores.Domain/`, `src/api/ArggonStores.Application/`, `src/api/ArggonStores.Infrastructure/`; whole-request stop shape is `Not a behavior-preserving refactor: <reason>.` / `No files changed.` / `Next workflow: <workflow>.`

### Finding 32 — `dotnet-breaking-changes` is gated to code whose callers you do not control; inspect hidden surfaces first

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet/skills/dotnet-breaking-changes/SKILL.md
path: plugins/dotnet/skills/dotnet-breaking-changes/SKILL.md
quote: "DO NOT USE FOR: an executable whose callers all live in one project; renaming a local variable or private member, even in a shipped library; formatting; framework/SDK/NuGet upgrades (use dotnet-upgrade)."
why: ArggonStores is a single-solution executable, so this skill is mostly dormant here — but its inspect-first surface list (PublicAPI txt, ApiCompat, multi-targeting, generated partials, InternalsVisibleTo) is the correct checklist before extracting any Domain/Application library.
applies_to: repo-wide, dormant by default; activates only for `src/shared/ArggonStores.Shared/` or a future shipped package where callers are external

### Finding 33 — Agentic-workflow packages: sources live outside `.github/workflows/`, install pinned, commit source + generated lock

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/agentic-workflows/README.md
path: agentic-workflows/README.md
quote: "`.github/workflows/` so they do not run in this repository." (preceded on the prior line by "The workflow sources are kept outside")
why: The packaging contract (`aw.yml` manifest with `includes:` + config prompts, `gh aw add-wizard`, commit both `.md` source and generated `.lock.yml`, update via `gh aw update`) is what makes the four workflows below installable/adaptable instead of copy-pasted YAML.
applies_to: `.github/workflows/` (four candidate packages); rule: "Pin production installations to a release tag or commit SHA instead of `main`."

### Finding 34 — Build Failure Analysis is advisory, never rebuilds, and assumes Azure Pipelines binlogs (adapt, do not drop in)

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/agentic-workflows/build-failure-analysis/README.md
path: agentic-workflows/build-failure-analysis/README.md
quote: "published by that build, analyzes them with `binlog-mcp`, and posts an advisory summary" (next lines: "It does not rebuild or execute pull request code.")
why: ArggonStores CI is GitHub Actions (`dotnet build ArggonStores.slnx`), not Azure DevOps, so the trigger/artifacts must be rewired (emit `-bl` in the GH job, upload binlog artifact, trigger on the check_run failure) while preserving the no-rebuild/no-PR-code-execution safety property.
applies_to: `.github/workflows/ci.yml` (adaptation site); as shipped it requires repo variables `BUILD_FAILURE_ANALYSIS_CHECK_NAME/ADO_ORGANIZATION/ADO_PROJECT/ADO_DEFINITION_ID` and publicly readable ADO artifacts — fit verdict: adapt pattern, not reusable verbatim

### Finding 35 — MSBuild Quality Review: read-only, ≤10 findings, `pull_request_target`, never checks out PR code

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/agentic-workflows/msbuild-quality-review/README.md
path: agentic-workflows/msbuild-quality-review/README.md
quote: "The workflow is read-only. It does not build pull request code, modify files, create issues, or open pull requests. Each run emits at most one `COMMENT` review and reports at most 10 findings."
why: This is the highest-fit agentic workflow for ArggonStores: PRs touching `Directory.Build.props`, `Directory.Packages.props`, or any `.csproj` get a bounded, changed-lines-only review without executing untrusted code.
applies_to: `.github/workflows/` (install target); trigger covers `.csproj/.props/.targets/Directory.Build.*/Directory.Packages.*`, always excludes `bin/obj/artifacts/fixtures/testdata/baselines/snapshots`, optional `MSBUILD_QUALITY_REVIEW_EXCLUDED_PATHS` repo variable — fit verdict: reusable with exclusion tuning

### Finding 36 — Test Failure Analysis: consumer-owned collector produces a bounded, sanitized artifact; fetch job fails closed on mismatch

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/agentic-workflows/test-failure-analysis/README.md
path: agentic-workflows/test-failure-analysis/README.md
quote: "- a 64 MiB compressed artifact limit;" (fetch job also: ≤200 ZIP entries, ≤100 files, ≤4 MiB/file, ≤16 MiB total, ≤5,000 records, `.json/.jsonl/.txt` only, exact repo/PR/SHA/build-identity match, freshness rechecked before output)
why: ArggonStores already produces TRX/coverage in CI (`RESULTS_DIR` in `ci.yml`); the reusable pattern is a deterministic collector that normalizes results without AI and must not embed credentials, binaries, dumps, or arbitrary URLs.
applies_to: `.github/workflows/ci.yml` (new collector job) → installed `test-failure-analysis` workflow; `metadata.json` schema (`schema_version`, `repository`, `pr_number`, `head_sha`, `tested_sha`, `build_identity`, `analysis_phase`, `completeness.*` authoritative — incomplete evidence is inconclusive, never clean) — fit verdict: reusable pattern, collector must be written for xUnit/TRX

### Finding 37 — Unskip Closed Tests: deterministic manifest + TRX proof; exit code never proves execution (xUnit adaptation required)

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/agentic-workflows/unskip-closed-tests/README.md
path: agentic-workflows/unskip-closed-tests/README.md
quote: "Exit code alone never proves execution. Missing or malformed results, zero selected tests, all-skipped results, or an intended/result FQN mismatch revert that candidate."
why: The safety core (Roslyn-inventoried `Ignore` sites bound to path/blob/span/digest, only `state_reason: completed` issues or merged PRs qualify, read-only planner selects manifest IDs, trusted verifier reruns per-FQN TRX checks) transfers to ArggonStores — but the shipped config knows only MSTest attributes.
applies_to: `.github/workflows/unskip-closed-tests.config.json` (adaptation site: `ignore_attribute_names`/`test_attribute_names`/`attribute_aliases` must become xUnit `Fact`/`Theory` + `Skip`, `source_roots` must become `tests/`); local grep found no `[Fact(Skip…)]`/`[Theory(Skip…)]` in ArggonStores tests today, so immediate value is low — fit verdict: adapt later, do not install verbatim

## Conflicts and non-applicable items

- CONFLICT — eval-gate check count. `AGENTS.md`: "It blocks 22 structural defect classes"; `.agents/skills/create-skill-test/SKILL.md` Step 10: "`check_eval_quality.py` blocks 22 structural defect classes"; `.agents/skills/improve-skill-quality/SKILL.md`: "it blocks 22 defect classes". CONFLICT with `eng/eval-quality/README.md`: "The gate has **23 failing checks**." Both recorded; treat the README count as current for the checker, the 22s as stale prose.
- CONFLICT — 500-line rule vs shipped skills. `CONTRIBUTING.md` / `create-skill`: "Keep the SKILL.md body under 500 lines". CONFLICT with measured lengths at the pinned SHA: `plugins/dotnet-aspnetcore/skills/dotnet-webapi/SKILL.md` 506 lines, `plugins/dotnet-msbuild/skills/msbuild-modernization/SKILL.md` 501 lines, `plugins/dotnet11/skills/process-api-net11/SKILL.md` 665 lines. Both recorded; the rule is guidance with shipped exceptions, not an enforced invariant.
- CONFLICT — minimal frontmatter template vs shipped frontmatter. Templates in `CONTRIBUTING.md` and `create-skill` show only `name` + `description`. CONFLICT with shipped corpus: 89 of 90 plugin skills also carry `license: MIT`; only 2 carry `metadata:` (`dotnet-test-runner` portability block); only 1 carries `compatibility:` (`add-aspire-to-blazor`). The 5 `.agents/skills` mostly omit `license:` (only `authoring-github-workflows` has it). Both recorded; ArggonStores should copy the shipped majority (`license: MIT`) plus `compatibility:` where a version floor is load-bearing.
- CONFLICT — two `InvestigatingResults.md` guides. `improve-skill-quality` References: "`eng/vally-adapter/InvestigatingResults.md` — … This is the current guide; the similarly-named `eng/skill-validator/src/docs/InvestigatingResults.md` documents the retired `skill-validator evaluate` schema". CONFLICT with `AGENTS.md`: "review and update `eng/skill-validator/src/docs/InvestigatingResults.md` to keep the failure investigation guidance…in sync" when modifying the evaluation pipeline. Both recorded; upstream itself flags the validator copy as retired-schema documentation.
- CONFLICT — Codex agent portability. `README.md`: "Files under `agents/*.agent.md` use GitHub Copilot custom-agent conventions. They are not installed as native OpenAI Codex agents." and "This repository does not currently ship them because Codex plugin installation does not place agent files in those discovery locations." CONFLICT-in-effect with a naive "portable plugin" reading: skills/MCP are portable, `.agent.md` handoffs and LSP declarations are not exposed to Codex installs. Both recorded.
- Non-applicable as-is — `build-failure-analysis`: requires public Azure DevOps org/project/pipeline + `triggerInfo["pr.sourceSha"]` + published `*.binlog` artifacts. ArggonStores CI is GitHub Actions only; adaptation (GH-side `-bl` generation + artifact upload + check_run trigger) is required before any value.
- Non-applicable as-is — `unskip-closed-tests` default config: `ignore_attribute_names` is only `Microsoft.VisualStudio.TestTools.UnitTesting.IgnoreAttribute` and test attributes are MSTest `TestMethod/DataTestMethod`. ArggonStores is xUnit 2.9.3 (Api/Web/E2E tests) with no `[Fact(Skip…)]` occurrences found locally. Install only after rewriting the config to xUnit and only when skipped tests exist.
- Non-applicable — `migrate-dotnet10-to-dotnet11` retarget steps: its description says "DO NOT USE FOR: … greenfield .NET 11 projects", and ArggonStores already targets `net11.0` everywhere (`Directory.Build.props`). Residual value only as a .NET 11 breaking-change checklist (e.g. BL0011–BL0016, CSRF-on-form-posts assumptions) during future upgrades.
- Non-applicable — `dotnet-breaking-changes` for the main solution (see Finding 32): gated off for a single-solution executable; also `migrate-*-to-mstest` / `migrate-vstest-to-mtp` skills (ArggonStores is xUnit/VSTest and not migrating frameworks), all `dotnet-maui`, `dotnet-winforms`, `convert-blazor-server-to-webapp` (WASM-only, no `MapBlazorHub`), `clr-activation-debugging` (.NET Framework only), `android/apple-crash-symbolication` (no mobile targets), `support-prerendering` (standalone WASM has no server prerender handoff; relevant only if a Server/Auto render mode is ever added), and `use-igniteui-blazor` (no Ignite UI packages in `Directory.Packages.props`).
- Reusable here vs adapt — summary: reusable verbatim: Findings 1–18 (authoring/eval contract), 19 (agent shape), 20 (workflow quoting), 35 (MSBuild review with exclusion tuning). Reusable with ArggonStores binding: 21–32 (Blazor WASM/EF/test/dotnet11 skills — prerequisites already match), 36 (test-failure collector pattern; collector itself must be written). Adapt-first: 34 (ADO→GitHub Actions rewire), 37 (MSTest→xUnit config). Dormant until triggered: 32.

## Validation log (exact commands + one-line result each)

- `gh auth status` → exit 0, logged in to github.com as `Arggon` (token scopes gist/project/read:org/repo/workflow).
- `gh api repos/dotnet/skills/commits/main --jq .sha` → exit 0, `a82b402b5196b2a9d9d4f298d19981d5d75d86f6`.
- `git clone --depth 1 --filter=blob:none --sparse https://github.com/dotnet/skills /tmp/opencode/dotnet-research/a1/skills` → exit 0, clone succeeded in `/tmp/opencode/dotnet-research/a1/`.
- `git -C /tmp/opencode/dotnet-research/a1/skills rev-parse HEAD` → `a82b402b5196b2a9d9d4f298d19981d5d75d86f6` (matches pinned SHA above).
- `git sparse-checkout set .agents/skills plugins agentic-workflows docs eng tests .github` → exit 0; subsequent `find . -name SKILL.md | wc -l` → 98 (90 plugin + 5 authoring + 2 validator fixtures + skill-validator test fixtures counted in tree).
- Inventory count `find plugins -name SKILL.md` → 90; `find plugins -name '*.agent.md' | wc -l` → 16; `find tests -name eval.yaml | wc -l` → 99.
- `rg -c "^source:" docs/research/dotnet-org/a1-skills.md; echo exit:$?` → exit 0, output `37` (37 findings; `^path:`, `^quote:`, `^why:`, `^applies_to:` also count 37 each).
- `wc -l docs/research/dotnet-org/a1-skills.md` → exit 0, output `527 docs/research/dotnet-org/a1-skills.md`.
- `git -C /home/arggondev/.local/share/opencode/worktree/bda0ba/tidy-wolf status --porcelain` → exit 0, output `?? docs/research/` (only the new research directory; no other repo writes).
- Not verified: no upstream eval, `skill-validator check`, `check_eval_quality.py`, `gh aw compile`, or ArggonStores build/test was run for this harvest (research-only write); quotes were verified against the sparse clone at the pinned SHA, inventories against live frontmatter reads.
