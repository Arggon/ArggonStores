# Quality-gate staging checklist

Detail behind `../SKILL.md`. Everything here is a plan for future changes;
none of the proposed props exist in `Directory.Build.props` today (verified:
only TFM, nullable, implicit usings, langversion, prune-package-data).

## 0. Re-measure before quoting any count

```bash
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$HOME/.dotnet:$PATH"
dotnet build ArggonStores.slnx
```

Record the `Warning(s)` summary, then halve raw `: warning ` lines if counting
by hand (MSBuild prints each warning twice). B1 snapshot for comparison only:
167 warnings, 0 errors; CS0618 37, CS8604 26, BL0016 23, BL0012 20, CS8602 17,
CS8620 16, SYSLIB0066 9, CS8625 7, CS0067 5. System `dotnet` without
`DOTNET_ROOT` exits 155 (`No .NET SDKs were found`) against `global.json`
11.0.100 `latestMinor` — that is an environment fact, not a build failure.

## 1. Burn down in this order

| Order | Codes | Why first | Fix shape |
|---|---|---|---|
| 1 | CS0618 (obsolete API) | Product-code correctness risk, not style noise | Migrate call sites to the replacement API; no suppression |
| 2 | CS8604, CS8602, CS8620, CS8625, CS8600-series | Nullable contracts in product and test code | Annotate or null-check at the boundary; owner type carries the guarantee |
| 3 | SYSLIB0066 | Obsolete framework API | Migrate per the diagnostic guidance |
| 4 | BL0012, BL0016 | Severity is already `none` in `.editorconfig:32-33` yet they emit | Investigate plumbing before touching more severities; fix component parameters if real |
| 5 | CS0067, CS8631, CS8524, CS8629, CS8619 | Remainder | Fix or scope one named suppression with a removal task |

By project (B1): Web.Tests 67, Web 47, Api.Tests 33, Infrastructure 17,
Application 1, Api 1, AppHost 1. Test-project fixes must not weaken assertions
to silence a nullable warning; fix the test data or the annotation.

Exit criterion for stage 1: a fresh build prints `0 Warning(s)` with no new
`NoWarn`, no new `severity = none`, and no TreatWarningsAsErrors yet.

## 2. Pin one analyzer mechanism

Pick exactly one primary mechanism and name it in the PR:

- `AnalysisMode=Minimum` pinned explicitly (this skill's staging decision):
  SDK default highly-recommended set, protected against silent drift.
- `AnalysisMode=Recommended`: step-up only after stage 1, with the new-warning
  delta measured in its own PR.
- Per-rule `.editorconfig` severities with no mode (Roslyn shape): valid only
  as the single chosen mechanism, never layered over a mode.

Also pin `AnalysisLevel` to the `global.json` SDK line or record why the SDK
default is intended. Existing exceptions to reconcile in the same change:
`ArggonStores.Web.csproj` `WarningsAsErrors=CS8509`,
`ArggonStores.Shared.csproj` `NoWarn=CS1591` plus
`GenerateDocumentationFile=true`.

## 3. Flip the switch

```xml
<PropertyGroup>
  <EnableNETAnalyzers>true</EnableNETAnalyzers>
  <EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>
  <AnalysisMode>Minimum</AnalysisMode>
  <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  <WarningsNotAsErrors>$(WarningsNotAsErrors);NU1901;NU1902;NU1903;NU1904</WarningsNotAsErrors>
  <NuGetAuditMode>all</NuGetAuditMode>
</PropertyGroup>
```

The NU190x carve-out is not optional: audit warnings promoted to errors cannot
be downgraded in MSBuild. Each NU190x finding becomes a dependency-update task;
never disable `NuGetAudit` to make restore quiet. Verify a deliberately
introduced warning now fails the build, then revert it.

## 4. Severity and banned-API details

- Raise `IDE0055` to `warning` so formatting is a build signal, on top of the
  existing CI `dotnet format --verify-no-changes` step (ci.yml:72).
- Keep naming rules at `suggestion`; promote only agreed rules such as
  file-scoped namespaces (`IDE0161`) to `error`.
- RS00xx public-API rules at `error` belong on shipped/shared surface with
  `PublicAPI.txt`; do not impose them solution-wide without that surface.
- Banned APIs: central `BannedApiAnalyzers` version in
  `Directory.Packages.props`, `BannedSymbols.txt` as an additional file, and
  `dotnet_diagnostic.RS0030.severity = error` in `.editorconfig` or a
  `.globalconfig` (none exists today; creating one is a deliberate new file).
  Prove with a temporary banned call that fails, then revert.
- Archives are evidence, not dependencies: do not reference the archived
  `dotnet/format`, `dotnet/roslyn-analyzers`, or `dotnet/code-analysis` action.

## 5. Deterministic build decisions to record

- `PublishRepositoryUrl=true`, `EmbedUntrackedSources=true`,
  `ContinuousIntegrationBuild` conditioned on `GITHUB_ACTIONS=true`.
- `DebugType`: pick `embedded` OR `portable` with symbol-package upload, once,
  in `Directory.Build.props`; record the choice because Docker/self-hosted
  images differ.
- `DisableImplicitNuGetFallbackFolder` and
  `DisableImplicitLibraryPacksFolder`: true, so restore depends only on the
  pinned SDK and `nuget.config` feed (already nuget.org-only with `clear`).
- Source Link: SDK-included for GitHub on net11; no provider package. Verify a
  symbol resolves to the exact commit before claiming traceability.
- Deterministic source paths: keep carve-outs for temp/design-time projects if
  repo-wide enablement breaks them; record any carve-out in the PR.

## 6. Freshness and supply-chain checklist

- Dependabot (verified): NuGet weekly limit 10 with major holds, GitHub
  Actions weekly limit 5, docker and npm entries. Upstream target shape is
  NuGet limit 5 and Renovate fork-mode PRs; propose changes explicitly.
- Versionsweeper (absent locally): monthly cron `0 0 1 * *`,
  `outOfSupportWithinDays: 120`; pair with a SUPPORT.md line that a deployment
  is supported only while every targeted framework stays supported.
- CodeQL: keep separate (`.github/workflows/codeql.yml` manual C# build);
  never merge into `ci.yml` PR path.
- SBOM: `release.yml` already sets `sbom: true`, `provenance: true`, and
  attestation. Missing piece is review: check `manifest.spdx.json` covers the
  shipped outputs; fail closed on tagged releases, continue-on-error only for
  diagnostics.
- Actions: full-SHA pins and `persist-credentials: false` already verified on
  checkout steps (ci.yml, release.yml, codeql.yml). Downloaded tools need a
  pinned version plus SHA256 verification before execution (S10); no actionlint
  step exists locally yet. Quote workflow scalars containing `#` or `: `.
- Images: verify by full digest, never mutable tags; signatures as OCI
  referrer artifacts. Signing fails closed when a signable file has no signing
  information.
- Slow validation (signing, package, symbol checks): nightly pipeline, not PR
  CI. Local binary scans are a superset approximation, never the official
  verdict.

## 7. No-comments encoding examples

Forbidden shape: a source comment explaining why a warning, severity, or
carve-out exists. Replace it with one of:

- a severity pin or `WarningsNotAsErrors` entry naming the exact code,
- a banned symbol in `BannedSymbols.txt`,
- an `[Obsolete]` attribute carrying a diagnostic id and URL,
- a test whose name and assertion fail when the constraint breaks.

Rationale prose belongs in the PR description, an ADR, or this guide.
Enforcement: `.githooks/no-comments.py` (pre-commit hook and PR CI diff check).
