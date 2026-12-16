---
name: dotnet-quality-gates
description: "Use when planning or implementing a .NET 'quality gate' rollout, burning down 'analyzer warnings', or enabling 'TreatWarningsAsErrors' in ArggonStores Directory.Build.props, .editorconfig, deterministic build, NuGetAudit, format, or CI supply-chain gates. Do not use for feature work with no gate change."
---

# .NET quality gates — ArggonStores

Make warnings fail the build only after the measured backlog is gone: fix the count, pin one analyzer mechanism, then flip the switch with the audit carve-out. Staging detail: [references/guide.md](references/guide.md)

## Current measured state (verified locally)

`Directory.Build.props` (9 lines) sets only `TargetFramework=net11.0`, `Nullable=enable`, `ImplicitUsings=enable`, `LangVersion=latest`, `AllowMissingPrunePackageData=true` (:3-7). `.editorconfig` sets no diagnostic severity except `BL0010/BL0012/BL0016 = none` (:31-33), yet BL0012/BL0016 still emit in the measured build — do not rely on `none` there until investigated. Absent everywhere checked (B1): global `TreatWarningsAsErrors`, `WarningsAsErrors` (except Web `CS8509`), `NoWarn` (except Shared `CS1591`), `AnalysisLevel`, `AnalysisMode`, `EnableNETAnalyzers`, `EnforceCodeStyleInBuild`, `CodeAnalysisTreatWarningsAsErrors`, analyzer packages, `.globalconfig`, `Directory.Build.targets`, `Deterministic`/`ContinuousIntegrationBuild`/`PublishRepositoryUrl`/`EmbedUntrackedSources`/SourceLink properties, and `NuGetAudit` properties. CI already gates format (`dotnet format ArggonStores.slnx --verify-no-changes --no-restore`, ci.yml:72), no-comments (ci.yml:63, PRs only), and coverage (Domain 0.70, Application 0.50, ci.yml:119-120) — but builds plain `dotnet build` (ci.yml:66).

Snapshot, not a constant: 167 warnings, 0 errors, 49.08s. Top codes CS0618 37, CS8604 26, BL0016 23, BL0012 20, CS8602 17, CS8620 16, SYSLIB0066 9; by project Web.Tests 67, Web 47, Api.Tests 33, Infrastructure 17. Local reproduction needs the user SDK (`DOTNET_ROOT=$HOME/.dotnet`, 11.0.101 in B1); system `dotnet` has no SDK and exits 155 against `global.json` 11.0.100 `latestMinor`.

## Staging plan: burn down, then flip

| Stage | Do | Never | Verify |
|---|---|---|---|
| 0 Measure | Re-run with user SDK; record count by code/project | Quote the 167 snapshot as current | Fresh `Warning(s)` summary in PR |
| 1 Burn down | Fix CS0618 and nullable CS860x/CS862x in product code first | Blanket `NoWarn` or `severity = none` to reach zero | Count trends to 0, no new suppression without a task |
| 2 Pin mechanism | Enable analyzers + code style in build at the chosen tier (guide §3) | Stack `AnalysisMode`, Roslyn severities, and Arcade severities | Build passes; one mechanism named in PR |
| 3 Flip | `TreatWarningsAsErrors=true` with NU1901-NU1904 in `WarningsNotAsErrors` | Flip before stage 1, or disable audit to dodge NU190x | Build prints `0 Warning(s)`; a deliberate warning fails it |
| 4 Supply chain | Format/CodeQL/SBOM/action-pinning as separate gates below | Merge CodeQL into the fast PR build | Each gate has its own step and failure mode |

At flip time the root props gain `EnableNETAnalyzers`, `EnforceCodeStyleInBuild`, pinned `AnalysisMode`/`AnalysisLevel`, `TreatWarningsAsErrors`, the NU190x carve-out above, and `NuGetAuditMode=all` (exact shape in guide §3). NU190x stay warnings-not-errors because audit findings promoted to errors cannot be downgraded in MSBuild; each becomes a dependency-fix task, not silence. Keep per-project exceptions (Web `CS8509`, Shared `CS1591`) explicit or fold them into root policy in the same change.

## Analyzer choice: pick one mechanism

Decision for this repo: pin `AnalysisMode=Minimum` explicitly first — the SDK default highly-recommended set, pinned so an SDK upgrade cannot silently widen or narrow it. Step up to `Recommended` only in a separate PR after a zero-warning build, with the measured delta by code pasted in. Do not stack all three upstream shapes (`Recommended` mode, Roslyn per-rule CA severities, Arcade per-rule severities); IDE style promotions below are not a second CA tier, copying a second CA rule set is. Pin `AnalysisLevel` to the `global.json` SDK line in the same change, or record why the SDK default is the intended pin — `latestMinor` roll-forward otherwise drifts the level in CI.

## .editorconfig severities and banned APIs

Default `silent`/`suggestion` for style and naming (keep `s_` prefix naming at `suggestion`); raise only agreed rules: `dotnet_diagnostic.IDE0055.severity = warning`, chosen style rules such as file-scoped namespaces to `error`. On shipped/shared contract code pin RS00xx public-API rules to `error` (RS0051-RS0053 pattern) with `PublicAPI.txt`. For banned APIs add `Microsoft.CodeAnalysis.BannedApiAnalyzers` centrally in `Directory.Packages.props`, list banned symbols in `BannedSymbols.txt` as an additional file, and pin `dotnet_diagnostic.RS0030.severity = error` in `.editorconfig` or a `.globalconfig` (none exists today; the globalconfig severity-pin pattern mirrors Arcade's `MSBuildTask0001 = error`). Prove it with one deliberate banned call that fails, then revert. The BL0012/BL0016 `none` mismatch must be investigated before adding more `none` lines.

## Deterministic build, SourceLink, NuGetAudit

Set together: `PublishRepositoryUrl=true`, `EmbedUntrackedSources=true`, `ContinuousIntegrationBuild` true when `GITHUB_ACTIONS=true`, and exactly one `DebugType` — `embedded`, or `portable` plus symbol-package upload. Disable implicit NuGet fallback and library-packs folders so restore depends only on pinned SDK plus `nuget.config` (already nuget.org-only with `clear`). On net11 rely on SDK-included Source Link for GitHub; do not add a `Microsoft.SourceLink.GitHub` package pinned to an older Source Link. `NuGetAuditMode=all` audits transitive dependencies, not only direct references. Keep deterministic-path carve-outs for temp/design-time projects if repo-wide enablement breaks them.

## Format, freshness, supply-chain gates

Keep SDK-bundled `dotnet format --verify-no-changes` in CI; `dotnet/format` is archived into `dotnet/sdk` — never reference an archived formatter, analyzer, or code-analysis action. Dependabot already runs weekly for NuGet (local limit 10, `dependabot.yml:7`) and GitHub Actions (limit 5) with major holds on EF Core/ASP.NET Core; upstream target shape bounds NuGet at 5 and uses Renovate fork-mode PRs — propose limit changes explicitly, do not claim 5 exists. Versionsweeper is absent locally: monthly cron `0 0 1 * *`, `outOfSupportWithinDays: 120`, plus a SUPPORT.md line that support lasts only while every targeted framework stays supported. CodeQL stays a separate pipeline (`.github/workflows/codeql.yml`, manual C# build), never folded into `ci.yml`. `release.yml` already builds with `sbom: true`, `provenance: true`, and attestation (:70-81); the gap is SBOM review — check `manifest.spdx.json` against shipped outputs, fail closed on tagged releases. Actions are already full-SHA pinned with `persist-credentials: false` on checkout (ci.yml:31-34 and siblings); new downloaded tools need pinned version plus SHA256 verification before execution (S10, no actionlint step locally yet), workflow scalars containing `#` or `: ` must be double-quoted, signing fails closed on signable files with no signing info, and images are verified by full digest — tags are mutable.

## No-comments rule: encode the constraint

Source comments are forbidden (`.githooks/no-comments.py`, pre-commit hook, PR CI at ci.yml:63). Never explain a suppression, severity, or carve-out with a code comment. Encode it as a named type, an `[Obsolete]` with diagnostic id and URL, a banned symbol, a severity pin, or a test that fails when the constraint breaks; put rationale in the PR, an ADR, or [references/guide.md](references/guide.md). Only exemption: the `arggon:generated template=` marker.

## Anti-patterns (before / after)

| Before | After |
|---|---|
| `TreatWarningsAsErrors` flipped on a 167-warning build | Burn down to zero, then flip with NU1901-NU1904 carved out |
| Blanket `NoWarn` / `severity = none` to reach green | Fix the named code; suppress one code in one project with a removal task |
| `Recommended` mode plus copied Roslyn and Arcade severity sets | One pinned mechanism; step up only with measured delta |
| Audit disabled so NU190x stops breaking restore | `NuGetAuditMode=all`; NU190x carved out of errors, tracked as tasks |
| Comment explaining an ignored warning | Severity pin, banned symbol, or test encoding the constraint |
| Archived formatter or SourceLink provider package added | SDK-bundled formatter and SDK-included Source Link on net11 |
| CodeQL merged into `ci.yml`; image verified by mutable tag | CodeQL separate workflow; verify by full digest |

## Verify before merging a gate change

```bash
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$HOME/.dotnet:$PATH"
dotnet build ArggonStores.slnx
dotnet format ArggonStores.slnx --verify-no-changes --no-restore
rg -n "TreatWarningsAsErrors|WarningsNotAsErrors|AnalysisMode|EnforceCodeStyleInBuild|NuGetAuditMode" Directory.Build.props
```

Paste the warning summary by code in the PR and confirm no new source comment (`python3 .githooks/no-comments.py` on staged files).

## Sources

- https://github.com/dotnet/arcade/blob/868c5c3b76acd3f3f9ab32d543070751ec7e63ab/Directory.Build.props
- https://github.com/dotnet/arcade/blob/868c5c3b76acd3f3f9ab32d543070751ec7e63ab/src/Microsoft.DotNet.Arcade.Sdk/tools/ProjectDefaults.props
- https://github.com/dotnet/arcade/blob/868c5c3b76acd3f3f9ab32d543070751ec7e63ab/.editorconfig
- https://github.com/dotnet/maintenance-packages/blob/eb5b539eeb830403053a3126c7535aaa3fcd91fe/Directory.Build.props
- https://github.com/dotnet/code-analysis/blob/d3a5cb6ef8547e36e87c4378cc3e982d9fe1afe7/README.md
- https://github.com/dotnet/roslyn/blob/e8baa584e065da4d66c5b76f5d9457942f8751fb/.editorconfig
- https://github.com/dotnet/reproducible-builds/blob/c20713ee540a5e8adea5838ceb1d81aa0186b3b0/README.md
- https://github.com/dotnet/sourcelink/blob/f13979e6b07c9f1b50d870607d86917a080304ef/README.md
- https://github.com/dotnet/versionsweeper/blob/4db106fb89f4c6191a1e3901f953b1aae05331b5/.github/workflows/dog-food.yml
- https://github.com/dotnet/arcade/blob/868c5c3b76acd3f3f9ab32d543070751ec7e63ab/Documentation/SBOMGenerationGuidance.md
- https://github.com/dotnet/arcade/blob/868c5c3b76acd3f3f9ab32d543070751ec7e63ab/Documentation/CodeQLGuidance.md
- https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.github/workflows/skill-validator.yml
