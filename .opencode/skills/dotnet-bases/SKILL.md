---
name: dotnet-bases
description: "Use when the user explicitly asks to 'dotnet-bases', 'bases .NET', 'validate the seven bases', or 'greenfield .NET bases' to audit a .NET project against the seven bases (B1-B7) or scaffold a compliant new project. Runs only on explicit user request. Do not use for feature work, ordinary code review, or routine quality-gate changes."
---

# .NET bases — audit and greenfield bootstrap

Check a .NET project against seven engineering bases (B1 boundaries, B2 data concurrency, B3 quality gates, B4 observability, B5 performance measurement, B6 behavior-test network, B7 delivery and supply chain) or bootstrap a new project that satisfies all seven. Run only on explicit user request; never for feature work.

Two modes:

- **Mode 1 — Audit (default)**: read-only audit of the project in the current directory; writes only `docs/dotnet-bases/AUDIT.md` and `docs/dotnet-bases/BACKLOG.md` (or a user-specified path under `docs/dotnet-bases/`).
- **Mode 2 — Greenfield** (explicit request such as "dotnet-bases greenfield" or "greenfield .NET bases"): scaffold a new compliant project in the target directory with [references/greenfield.md](references/greenfield.md).

Detail lives in three references: [references/checklists.md](references/checklists.md) (sub-criteria per base, counting rule, false-positive traps, N/A rules), [references/greenfield.md](references/greenfield.md) (minimal scaffold recipe per base), [references/report-templates.md](references/report-templates.md) (exact AUDIT.md, BACKLOG.md, GREENFIELD.md skeletons).

## Verdict semantics

PASS = all criteria met with evidence; PARTIAL = some criteria met; FAIL = missing; N/A = technology absent with reason.

Count sub-criteria in [references/checklists.md](references/checklists.md) per base: PASS only if every applicable sub-criterion has evidence; PARTIAL if at least one met and at least one not; FAIL if none met (or the load-bearing one missing across all paths). Compliant controls must never be reported as defects (for example an entity that HAS a concurrency token, or existing unit tests, are cited as met sub-criteria).

## Decision table

| When | Do | Never | Verify |
|---|---|---|---|
| User says `dotnet-bases`, `bases .NET`, or `validate the seven bases` without a greenfield phrase | Run Mode 1 on cwd; write AUDIT.md + BACKLOG.md | Never modify scanned source, config, tests, CI, or docs outside `docs/dotnet-bases/` | `git status --porcelain` lists only `docs/dotnet-bases/` |
| Detect project shape | Scan `.sln`, `.slnx`, `*.csproj`, package refs, CI workflows, container files, tests, docs first | Never infer shape from README or ADR claims alone | `rg --files -g '*.csproj' -g '*.slnx' -g '*.sln'` |
| No .NET project found | Say so and stop; write nothing | Never audit or scaffold a non-.NET project | `test ! -e docs/dotnet-bases && echo none` |
| Assign each base verdict | Walk B1..B7 sub-criteria in checklists; set `PASS`, `PARTIAL`, `FAIL`, or `N/A` | Never mark PASS without `path:line` evidence for every applicable sub-criterion | `rg -c "^\| B[1-7] \|" docs/dotnet-bases/AUDIT.md` prints `7` |
| Evidence for a criterion | Prefer static `path:line`; run commands only when runnable; record each unrun check | Never claim runtime proof not run | `rg -n "## Unverified / open checks" docs/dotnet-bases/AUDIT.md` |
| Non-PASS base | Add at least one finding (severity desc) and at least one backlog item with acceptance check | Never emit vague backlog items or leave a non-PASS base without a finding | Base id appears in `## Findings` and `## Phase` sections |
| Tech absent for a criterion | Mark N/A with the concrete reason from checklists N/A rules | Never mark CI-required criteria N/A because CI is missing | Every N/A row carries a reason |
| User says `greenfield .NET bases` or `dotnet-bases greenfield` | Scaffold all seven bases concretely per greenfield recipe; state default stack assumption | Never leave TODO stubs or suppress `PendingModelChangesWarning` | `rg -c "^\| B[1-7] \|" docs/dotnet-bases/GREENFIELD.md` prints `7` |
| Mode 2 verification | Build, test with TRX, format check, coverage gate, verify every base row has file paths | Never trust exit code alone as proof tests ran | `dotnet build && dotnet test --logger trx` |
| Chat response | Verdict table, top findings, paths of the two output files | Never paste the full audit into chat | Two output paths listed |

## Output contracts

- **Mode 1**: `docs/dotnet-bases/AUDIT.md` and `docs/dotnet-bases/BACKLOG.md` in the exact shapes in [references/report-templates.md](references/report-templates.md). Verdict table has one row each B1..B7 with verdict cell exactly `PASS`, `PARTIAL`, `FAIL`, or `N/A`; findings ordered by severity desc; summary counts line present. Verdict evidence quotes the concrete registration symbol for the load-bearing sub-criterion verbatim where one exists (B2 `IsRowVersion()`, B3 `TreatWarningsAsErrors`, B4 `AddOpenTelemetry`, B7 `FallbackPolicy`), alongside its `path:line`; prose names alone are not evidence.
- **Mode 2**: scaffold per [references/greenfield.md](references/greenfield.md) and write `docs/dotnet-bases/GREENFIELD.md` with table `| Base | Satisfied by |` listing concrete file paths per base B1..B7.
- **Chat reply (both modes)**: verdict table (`| Base | Verdict | Primary evidence |`), top findings, and the paths of the two output files.

## Anti-patterns (before / after)

Before — claim without evidence:

```text
B1 PASS: project follows Clean Architecture.
```

After — evidence-bearing verdict:

```markdown
| B1 | PARTIAL | src/Api/Api.csproj:12 — Application takes EF Core; no architecture test in CI |
```

## Verify

```bash
bash .opencode/skills/verify-skills.sh
wc -l .opencode/skills/dotnet-bases/SKILL.md .opencode/skills/dotnet-bases/references/*.md
rg -c "https://github.com/.*/blob/[0-9a-f]{40}/" .opencode/skills/dotnet-bases/SKILL.md
```

For a produced audit: `rg -c '^\| B[1-7] \|' docs/dotnet-bases/AUDIT.md` prints `7`; `git status --porcelain` shows only `docs/dotnet-bases/`.

## Sources

- https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/Ordering.Domain/Ordering.Domain.csproj
- https://github.com/dotnet/eShop/blob/f75cb1d7f56b6a65dbe0eb578a3e8317a542d6bd/src/eShop.ServiceDefaults/Extensions.cs
- https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/saving/concurrency.md
- https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/saving/transactions.md
- https://github.com/dotnet/EntityFramework.Docs/blob/9bd32d7604a5309d6747da6caec386b530e6cae2/entity-framework/core/managing-schemas/migrations/index.md
- https://github.com/dotnet/arcade/blob/868c5c3b76acd3f3f9ab32d543070751ec7e63ab/Directory.Build.props
- https://github.com/dotnet/arcade/blob/868c5c3b76acd3f3f9ab32d543070751ec7e63ab/src/Microsoft.DotNet.Arcade.Sdk/tools/ProjectDefaults.props
- https://github.com/dotnet/arcade/blob/868c5c3b76acd3f3f9ab32d543070751ec7e63ab/Documentation/SBOMGenerationGuidance.md
- https://github.com/dotnet/reproducible-builds/blob/c20713ee540a5e8adea5838ceb1d81aa0186b3b0/README.md
- https://github.com/dotnet/sourcelink/blob/f13979e6b07c9f1b50d870607d86917a080304ef/README.md
- https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/fundamentals/error-handling-api.md
- https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/security/authorization/policies.md
- https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/host-and-deploy/health-checks.md
- https://github.com/dotnet/BenchmarkDotNet/blob/a2905acba67ef37232df8681fc765849ee64f2b0/docs/articles/configs/diagnosers.md
- https://github.com/dotnet/performance/blob/f1347007367b9341a4c97063aa663eea77656612/docs/microbenchmark-design-guidelines.md
- https://github.com/dotnet/runtime/blob/7747f06aae60fb12649e978ed981c7e7db39b4e5/src/libraries/System.Diagnostics.DiagnosticSource/src/System/Diagnostics/Activity.cs
- https://github.com/dotnet/performance/blob/f1347007367b9341a4c97063aa663eea77656612/docs/profiling-workflow-dotnet-runtime.md
- https://github.com/dotnet/dotnet-docker/blob/aad7714d07ac749a85f2d5ba4019b29cc1bb3001/documentation/image-signatures.md
- https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-test/skills/test-review/SKILL.md
- https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.github/workflows/actionlint.yml
- https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/javascript-interoperability/index.md
- https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-test/skills/dotnet-test-runner/SKILL.md
