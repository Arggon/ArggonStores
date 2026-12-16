# A7 Engineering quality gates harvest

Scope pins are the default-branch HEAD commits listed under Sources and were read from shallow clones under `/tmp/opencode/dotnet-research/a7/` after `gh auth status` succeeded, except for dotnet/roslyn which was read only through the GitHub contents API at its pinned SHA and was never cloned. Each finding carries a pinned source URL, upstream path, a verbatim quote of at most three lines, one why sentence for ArggonStores, and local applies_to paths. A finding whose evidence could not be verified was deleted rather than retained.

## Sources

- dotnet/arcade at `868c5c3b76acd3f3f9ab32d543070751ec7e63ab` (branch `main`, HEAD pinned via `gh api repos/dotnet/arcade/commits/HEAD`)
- dotnet/arcade-skills at `0081c3dbdf23d2ee2eeedba24a2d621ab9378dce` (branch `main`, HEAD pinned via `gh api repos/dotnet/arcade-skills/commits/HEAD`)
- dotnet/format at `287e8452dfeecb64d914a42d8655bac5beded944` (branch `archive`, HEAD pinned via `gh api repos/dotnet/format/commits/HEAD`)
- dotnet/code-analysis at `d3a5cb6ef8547e36e87c4378cc3e982d9fe1afe7` (branch `main`, HEAD pinned via `gh api repos/dotnet/code-analysis/commits/HEAD`, last pushed 2022-10-31)
- dotnet/roslyn-analyzers at `4e301e92afe5e027796b14c36d5049c855b2e9a7` (branch `archive`, archived, HEAD pinned via `gh api repos/dotnet/roslyn-analyzers/commits/HEAD`)
- dotnet/roslyn at `e8baa584e065da4d66c5b76f5d9457942f8751fb` (branch `main`, HEAD pinned via `gh api repos/dotnet/roslyn/commits/HEAD`, API-only, no clone)
- dotnet/reproducible-builds at `c20713ee540a5e8adea5838ceb1d81aa0186b3b0` (branch `main`, HEAD pinned via `gh api repos/dotnet/reproducible-builds/commits/HEAD`)
- dotnet/sourcelink at `f13979e6b07c9f1b50d870607d86917a080304ef` (branch `main`, HEAD pinned via `gh api repos/dotnet/sourcelink/commits/HEAD`)
- dotnet/versionsweeper at `4db106fb89f4c6191a1e3901f953b1aae05331b5` (branch `main`, HEAD pinned via `gh api repos/dotnet/versionsweeper/commits/HEAD`)
- dotnet/maintenance-packages at `eb5b539eeb830403053a3126c7535aaa3fcd91fe` (branch `main`, HEAD pinned via `gh api repos/dotnet/maintenance-packages/commits/HEAD`)

Clone roots: `/tmp/opencode/dotnet-research/a7/arcade`, `/tmp/opencode/dotnet-research/a7/arcade-skills`, `/tmp/opencode/dotnet-research/a7/format`, `/tmp/opencode/dotnet-research/a7/code-analysis`, `/tmp/opencode/dotnet-research/a7/roslyn-analyzers`, `/tmp/opencode/dotnet-research/a7/reproducible-builds`, `/tmp/opencode/dotnet-research/a7/sourcelink`, `/tmp/opencode/dotnet-research/a7/versionsweeper`, and `/tmp/opencode/dotnet-research/a7/maintenance-packages`. Roslyn API snapshots were kept at `/tmp/opencode/dotnet-research/a7/roslyn-api/` for quote verification only.

ArggonStores today sets none of `TreatWarningsAsErrors`, `EnableNETAnalyzers`, `EnforceCodeStyleInBuild`, `AnalysisLevel`, or `AnalysisMode` in its root `Directory.Build.props`, which carries only target framework, nullable, implicit usings, and language version, so every analyzer finding below applies to `Directory.Build.props` and `.editorconfig` first and to project files only as overrides.

## Findings

### F01 Treat every warning as an error at repo root

source: https://github.com/dotnet/arcade/blob/868c5c3b76acd3f3f9ab32d543070751ec7e63ab/Directory.Build.props
path: dotnet/arcade/Directory.Build.props
quote:
```text
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
```
why: ArggonStores should set TreatWarningsAsErrors in the root Directory.Build.props so a new analyzer warning in POS, API, or Blazor code fails the build instead of merging unnoticed.
applies_to: Directory.Build.props, repo-wide

### F02 Turn on NET analyzers and enforce code style in build

source: https://github.com/dotnet/arcade/blob/868c5c3b76acd3f3f9ab32d543070751ec7e63ab/Directory.Build.props
path: dotnet/arcade/Directory.Build.props
quote:
```text
    <EnableNETAnalyzers>true</EnableNETAnalyzers>
    <EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>
```
why: ArggonStores should enable NET analyzers plus EnforceCodeStyleInBuild at repo root so IDE style rules run during dotnet build in CI and not only inside an editor.
applies_to: Directory.Build.props, repo-wide

### F03 Pin an explicit AnalysisMode instead of inheriting the SDK default

source: https://github.com/dotnet/maintenance-packages/blob/eb5b539eeb830403053a3126c7535aaa3fcd91fe/Directory.Build.props
path: dotnet/maintenance-packages/Directory.Build.props
quote:
```text
    <AnalysisMode>Recommended</AnalysisMode>
```
why: ArggonStores should pin AnalysisMode explicitly in Directory.Build.props so an SDK upgrade cannot silently widen or narrow the analyzer set applied to POS and e-commerce code.
applies_to: Directory.Build.props, repo-wide

### F04 Promote only chosen style rules to error severity

source: https://github.com/dotnet/arcade/blob/868c5c3b76acd3f3f9ab32d543070751ec7e63ab/.editorconfig
path: dotnet/arcade/.editorconfig
quote:
```text
csharp_style_namespace_declarations = file_scoped
dotnet_diagnostic.IDE0161.severity = error
```
why: ArggonStores should promote only a small chosen set of style rules such as file-scoped namespaces to error severity in .editorconfig so the gate is strict where the team has agreed and quiet elsewhere.
applies_to: .editorconfig, src/, tests/

### F05 Keep naming rules at suggestion severity

source: https://github.com/dotnet/arcade/blob/868c5c3b76acd3f3f9ab32d543070751ec7e63ab/.editorconfig
path: dotnet/arcade/.editorconfig
quote:
```text
dotnet_naming_rule.static_fields_should_have_prefix.severity = suggestion
```
why: ArggonStores should keep naming rules such as the s_ static-field prefix at suggestion severity in .editorconfig so a rollout does not block POS fixes over naming alone.
applies_to: .editorconfig, src/, tests/

### F06 Make formatting fixes a warning, not only an editor fix

source: https://github.com/dotnet/roslyn/blob/e8baa584e065da4d66c5b76f5d9457942f8751fb/.editorconfig
path: dotnet/roslyn/.editorconfig
quote:
```text
dotnet_diagnostic.IDE0055.severity = warning
```
why: ArggonStores should raise IDE0055 formatting fixes to warning severity in .editorconfig so unformatted POS and storefront code is caught in CI with the same signal as other warnings.
applies_to: .editorconfig, .github/workflows/ci.yml

### F07 Pin public-API analyzer rules to error for shipped surface areas

source: https://github.com/dotnet/roslyn/blob/e8baa584e065da4d66c5b76f5d9457942f8751fb/.editorconfig
path: dotnet/roslyn/.editorconfig
quote:
```text
dotnet_diagnostic.RS0051.severity = error
dotnet_diagnostic.RS0052.severity = error
dotnet_diagnostic.RS0053.severity = error
```
why: ArggonStores shared and API contract code should pin the RS00xx public-API analyzer rules to error severity in .editorconfig so an accidental API change in ArggonStores.Shared or the Api surface fails the build.
applies_to: .editorconfig, src/shared/, src/api/

### F08 Ban unsafe MSBuild-task APIs by analyzer error

source: https://github.com/dotnet/arcade/blob/868c5c3b76acd3f3f9ab32d543070751ec7e63ab/eng/MultiThreadableTaskAnalyzer.globalconfig
path: dotnet/arcade/eng/MultiThreadableTaskAnalyzer.globalconfig
quote:
```text
dotnet_diagnostic.MSBuildTask0001.severity = error
```
why: ArggonStores should use the same banned-API pattern through a globalconfig severity pin for any custom MSBuild task or build script it adds so process-wide APIs that are never safe in a task fail the build as errors.
applies_to: .editorconfig, Directory.Build.props, scripts/

### F09 Use the minimum analyzer set as the stated default mode

source: https://github.com/dotnet/code-analysis/blob/d3a5cb6ef8547e36e87c4378cc3e982d9fe1afe7/README.md
path: dotnet/code-analysis/README.md
quote:
```text
| `minimum` | Minimum or highly-recommended set of code analyzers are enabled. This is the default. |
```
why: ArggonStores rollout planning should treat minimum as the SDK default baseline and require a deliberate written step up to Recommended or All so POS and storefront teams see the cost of each tier before adopting it.
applies_to: Directory.Build.props, .editorconfig, repo-wide

### F10 Make build-breaking analyzer failure an explicit CI input

source: https://github.com/dotnet/code-analysis/blob/d3a5cb6ef8547e36e87c4378cc3e982d9fe1afe7/README.md
path: dotnet/code-analysis/README.md
quote:
```text
`build-breaking`|Boolean value `true` or `false` indicating if code analysis violations should break the build.
```
why: ArggonStores CI should state explicitly whether analyzer violations break the build in .github/workflows/ci.yml so a POS hotfix branch is never surprised by an implicit gate change.
applies_to: .github/workflows/ci.yml, Directory.Build.props

### F11 Use the SDK-bundled formatter, not the archived format repo

source: https://github.com/dotnet/format/blob/287e8452dfeecb64d914a42d8655bac5beded944/README.md
path: dotnet/format/README.md
quote:
```text
Going forward, the .NET SDK team is using the [dotnet/sdk](https://github.com/dotnet/sdk) repository for further development and respond to issues formerly in this repository.
```
why: ArggonStores CI should keep using the SDK-bundled dotnet format with verify-no-changes rather than any archived formatter package so formatting fixes track the pinned SDK in global.json.
applies_to: .github/workflows/ci.yml, .editorconfig, global.json

### F12 Set repository URL, embedded symbols, and CI build flag together

source: https://github.com/dotnet/reproducible-builds/blob/c20713ee540a5e8adea5838ceb1d81aa0186b3b0/README.md
path: dotnet/reproducible-builds/README.md
quote:
```text
- `PublishRepositoryUrl` = `true`
- `DebugType` = `embedded`. You can specify `portable` in your project if you prefer, but you'll need to upload that `.snupkg` file too.
- `ContinuousIntegrationBuild` = `true` on CI systems
```
why: ArggonStores should set PublishRepositoryUrl, embedded DebugType, and CI detection together in Directory.Build.props so shipped POS and API binaries carry the repository link and deterministic CI paths needed for crash debugging.
applies_to: Directory.Build.props, repo-wide

### F13 Detect GitHub Actions as a CI build automatically

source: https://github.com/dotnet/reproducible-builds/blob/c20713ee540a5e8adea5838ceb1d81aa0186b3b0/src/DotNet.ReproducibleBuilds/DotNet.ReproducibleBuilds.props
path: dotnet/reproducible-builds/src/DotNet.ReproducibleBuilds/DotNet.ReproducibleBuilds.props
quote:
```text
    <ContinuousIntegrationBuild Condition="'$(GITHUB_ACTIONS)' == 'true' AND '$(ContinuousIntegrationBuild)' != 'true'">true</ContinuousIntegrationBuild>
```
why: ArggonStores builds on GitHub Actions should auto-detect ContinuousIntegrationBuild from GITHUB_ACTIONS so Source Link and deterministic paths behave the same on every POS release runner without per-workflow edits.
applies_to: Directory.Build.props, .github/workflows/

### F14 Disable implicit NuGet fallback and library-pack folders

source: https://github.com/dotnet/reproducible-builds/blob/c20713ee540a5e8adea5838ceb1d81aa0186b3b0/src/DotNet.ReproducibleBuilds.Isolated/Sdk/Sdk.props
path: dotnet/reproducible-builds/src/DotNet.ReproducibleBuilds.Isolated/Sdk/Sdk.props
quote:
```text
    <DisableImplicitNuGetFallbackFolder>true</DisableImplicitNuGetFallbackFolder>
    <DisableImplicitLibraryPacksFolder>true</DisableImplicitLibraryPacksFolder>
```
why: ArggonStores restore should disable the implicit NuGet fallback folder and library-packs folder so a POS build cannot silently resolve packages from host caches that a clean checkout would not have.
applies_to: Directory.Build.props, nuget.config

### F15 Rely on SDK-included Source Link on modern targets

source: https://github.com/dotnet/sourcelink/blob/f13979e6b07c9f1b50d870607d86917a080304ef/README.md
path: dotnet/sourcelink/README.md
quote:
```text
Starting with .NET 8, Source Link for the following source control providers is included in the .NET SDK and enabled by default:
```
why: ArggonStores on net11 should rely on the SDK-included Source Link for GitHub instead of adding provider packages so POS crash stacks resolve to the exact commit without extra restore surface.
applies_to: Directory.Build.props, Directory.Packages.props, repo-wide

### F16 Publish the repository URL and embed untracked sources by default

source: https://github.com/dotnet/arcade/blob/868c5c3b76acd3f3f9ab32d543070751ec7e63ab/src/Microsoft.DotNet.Arcade.Sdk/tools/ProjectDefaults.props
path: dotnet/arcade/src/Microsoft.DotNet.Arcade.Sdk/tools/ProjectDefaults.props
quote:
```text
    <PublishRepositoryUrl>true</PublishRepositoryUrl>
    <EmbedUntrackedSources>true</EmbedUntrackedSources>
```
why: ArggonStores should default PublishRepositoryUrl and EmbedUntrackedSources to true in Directory.Build.props so any future packaged library carries its repository link and generated sources arrive in symbols for POS support.
applies_to: Directory.Build.props, repo-wide

### F17 Sweep target frameworks monthly on a cron

source: https://github.com/dotnet/versionsweeper/blob/4db106fb89f4c6191a1e3901f953b1aae05331b5/.github/workflows/dog-food.yml
path: dotnet/versionsweeper/.github/workflows/dog-food.yml
quote:
```text
  - cron: '0 0 1 * *'
```
why: ArggonStores should run a monthly scheduled workflow that sweeps for out-of-support target frameworks so a POS or Aspire project cannot drift onto an end-of-life .NET unnoticed between releases.
applies_to: .github/workflows/, global.json, Directory.Build.props

### F18 Warn well before a framework leaves support

source: https://github.com/dotnet/versionsweeper/blob/4db106fb89f4c6191a1e3901f953b1aae05331b5/dotnet-versionsweeper.json
path: dotnet/versionsweeper/dotnet-versionsweeper.json
quote:
```text
    "outOfSupportWithinDays": 120,
```
why: ArggonStores version sweeper config should flag frameworks 120 days before end of support so the POS and storefront upgrade can be planned inside a normal release window instead of as an emergency.
applies_to: dotnet-versionsweeper.json, .github/workflows/, SUPPORT.md

### F19 Support a package only while its frameworks stay supported

source: https://github.com/dotnet/maintenance-packages/blob/eb5b539eeb830403053a3126c7535aaa3fcd91fe/package-support-policy.md
path: dotnet/maintenance-packages/package-support-policy.md
quote:
```text
A package will be supported for as long as it targets frameworks that are still supported.
```
why: ArggonStores should copy this deprecation rule into SUPPORT.md so merchants know a self-hosted POS deployment is supported only while every framework it targets remains supported upstream.
applies_to: SUPPORT.md, SELF_HOSTING.md, docs/

### F20 Baseline package validation against the last stable version

source: https://github.com/dotnet/maintenance-packages/blob/eb5b539eeb830403053a3126c7535aaa3fcd91fe/README.md
path: dotnet/maintenance-packages/README.md
quote:
```text
  C. The `PackageValidationBaselineVersion` value should match the same value as the unconditioned `VersionPrefix`.
```
why: ArggonStores should set PackageValidationBaselineVersion to the last stable VersionPrefix on any packaged project so ApiCompat runs on pack and catches a breaking API change before a POS library release ships.
applies_to: Directory.Build.props, src/shared/, src/**/*.csproj

### F21 Audit all transitive dependencies for known vulnerabilities

source: https://github.com/dotnet/arcade/blob/868c5c3b76acd3f3f9ab32d543070751ec7e63ab/src/Microsoft.DotNet.Arcade.Sdk/tools/ProjectDefaults.props
path: dotnet/arcade/src/Microsoft.DotNet.Arcade.Sdk/tools/ProjectDefaults.props
quote:
```text
    <NuGetAuditMode Condition="'$(NuGetAuditMode)' == ''">all</NuGetAuditMode>
```
why: ArggonStores should set NuGetAuditMode to all in Directory.Build.props so restore audits transitive dependencies of the POS, payment, and e-commerce stack and not only direct references.
applies_to: Directory.Build.props, Directory.Packages.props, repo-wide

### F22 Update dependencies by forked bot pull requests, not direct writes

source: https://github.com/dotnet/arcade/blob/868c5c3b76acd3f3f9ab32d543070751ec7e63ab/Documentation/Renovate.md
path: dotnet/arcade/Documentation/Renovate.md
quote:
```text
Renovate will be used in fork mode, limiting its permissions to forked repositories.
```
why: ArggonStores dependency automation should open fork-backed pull requests for updates so POS dependency bumps pass the normal CI and review gates instead of landing as direct bot writes.
applies_to: .github/, renovate.json, Directory.Packages.props

### F23 Move post-build validation to a nightly pipeline

source: https://github.com/dotnet/arcade/blob/868c5c3b76acd3f3f9ab32d543070751ec7e63ab/Documentation/Validation.md
path: dotnet/arcade/Documentation/Validation.md
quote:
```text
While many of these validation steps can be performed in official builds, the supported model is to onboard to the nightly validation pipeline.
```
why: ArggonStores should move slow signing, package, and symbol validation to a nightly workflow so pull-request CI stays fast for POS fixes while releases still get the full validation battery before shipping.
applies_to: .github/workflows/, .github/workflows/release.yml

### F24 Treat local binary scans as a superset, not the official verdict

source: https://github.com/dotnet/arcade-skills/blob/0081c3dbdf23d2ee2eeedba24a2d621ab9378dce/plugins/dotnet-compliance/skills/binskim-scan/SKILL.md
path: dotnet/arcade-skills/plugins/dotnet-compliance/skills/binskim-scan/SKILL.md
quote:
```text
> **Local scans are an approximation.** The official pipeline runs BinSkim via Guardian with additional filtering. Local scans produce a **superset** of official findings.
```
why: ArggonStores local binary scans should be reported as a superset approximation so the team does not chase portal-only filtered findings or ignore real POS binary issues that local scanning surfaces early.
applies_to: .github/workflows/, scripts/, docs/security/

## Conflicts/non-applicable

- Analyzer tier conflict, both kept: dotnet/code-analysis README at d3a5cb6ef8547e36e87c4378cc3e982d9fe1afe7 says `minimum` is the default (`path: dotnet/code-analysis/README.md`, quote `| \`minimum\` | Minimum or highly-recommended set of code analyzers are enabled. This is the default. |`), while dotnet/maintenance-packages Directory.Build.props at eb5b539eeb830403053a3126c7535aaa3fcd91fe pins `<AnalysisMode>Recommended</AnalysisMode>`, and dotnet/roslyn .editorconfig at e8baa584e065da4d66c5b76f5d9457942f8751fb instead promotes individual rules such as IDE0055 and RS0051-0053 by severity with no AnalysisMode at all. ArggonStores must pick one primary mechanism first, Recommended mode or per-rule severities, and not copy all three at once.
- TreatWarningsAsErrors exception, both kept: dotnet/arcade Directory.Build.props at 868c5c3b76acd3f3f9ab32d543070751ec7e63ab sets `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, while dotnet/arcade ProjectDefaults.props at the same SHA adds NU1901 through NU1904 to WarningsNotAsErrors (`path: dotnet/arcade/src/Microsoft.DotNet.Arcade.Sdk/tools/ProjectDefaults.props`) because NuGet audit warnings promoted to errors cannot be downgraded in MSBuild, and disables NuGet audit entirely for official builds. Copying TreatWarningsAsErrors without the NU190x carve-out will break ArggonStores restore on audit findings it cannot downgrade.
- DebugType conflict, both kept: dotnet/reproducible-builds README at c20713ee540a5e8adea5838ceb1d81aa0186b3b0 recommends `DebugType` = `embedded`, dotnet/arcade ProjectDefaults.props at 868c5c3b76acd3f3f9ab32d543070751ec7e63ab sets portable for official builds and embedded otherwise (`<DebugType>portable</DebugType>` then `<DebugType Condition="'$(OfficialBuild)' != 'true'">embedded</DebugType>`), and dotnet/maintenance-packages Directory.Build.props at eb5b539eeb830403053a3126c7535aaa3fcd91fe forces `<DebugType>portable</DebugType>` always. ArggonStores Docker and self-hosted images must choose embedded for embedded-symbol debugging or portable plus a symbol package upload, not both defaults at once.
- Deterministic source paths conflict, both kept: dotnet/reproducible-builds aims at fully reproducible binaries, while dotnet/arcade Workarounds.props at 868c5c3b76acd3f3f9ab32d543070751ec7e63ab sets `<DeterministicSourcePaths>false</DeterministicSourcePaths>` for WPF temp projects and RepositoryInfo.targets at the same SHA does the same when Source Link is disabled for local builds. Turning deterministic paths on repo-wide in ArggonStores without those carve-outs will break design-time and temp-project builds.
- Severity style conflict, both kept: dotnet/arcade .editorconfig at 868c5c3b76acd3f3f9ab32d543070751ec7e63ab keeps most style rules at suggestion or silent and errors only IDE0161 and IDE0073, while dotnet/roslyn .editorconfig at e8baa584e065da4d66c5b76f5d9457942f8751fb raises selected IDE and CA rules to warning in specific subtrees and disables them in test subtrees. A blanket error rollout in ArggonStores would be stricter than either upstream team and is not evidenced here.
- Archived repos are non-applicable as dependencies: dotnet/format README at 287e8452dfeecb64d914a42d8655bac5beded944 consolidates into dotnet/sdk, dotnet/roslyn-analyzers README at 4e301e92afe5e027796b14c36d5049c855b2e9a7 says Microsoft.CodeAnalysis.NetAnalyzers moved into dotnet/sdk and all other analyzers moved into dotnet/roslyn, and dotnet/code-analysis at d3a5cb6ef8547e36e87c4378cc3e982d9fe1afe7 was last pushed in 2022 and runs on node12 in its action. Their gate patterns are harvested above, but ArggonStores must not reference archived packages or the stale action.
- Arcade platform machinery is non-applicable: Helix, Maestro and BAR dependency flow, Azure DevOps feeds, signing and symbol-store publishing, and the nightly Validate-DotNet pipeline in dotnet/arcade at 868c5c3b76acd3f3f9ab32d543070751ec7e63ab assume Microsoft internal infrastructure that ArggonStores on GitHub Actions does not have, so only the validation split in F23 transfers, not the pipelines themselves.
- Maintenance servicing workflow is non-applicable to applications: the IsPackable toggle, frozen AssemblyVersion, and dated release-tag dance in dotnet/maintenance-packages README at eb5b539eeb830403053a3126c7535aaa3fcd91fe exist to re-ship orphaned framework library packages, while ArggonStores ships POS and e-commerce applications from Docker images, so only the support policy in F19 and the ApiCompat baseline in F20 transfer.
- Source Link provider packages are non-applicable on net11: dotnet/sourcelink README at f13979e6b07c9f1b50d870607d86917a080304ef recommends provider PackageReferences with PrivateAssets for pre-.NET 8 or non-SDK providers, while ArggonStores targets net11 on GitHub where the SDK includes GitHub Source Link by default, so adding Microsoft.SourceLink.GitHub would pin an older Source Link than the SDK ships.
- Versionsweeper legacy patterns are non-applicable: dotnet/versionsweeper at 4db106fb89f4c6191a1e3901f953b1aae05331b5 also scans project.json, DNX projects, and .NET Framework Dockerfile bases, none of which exist in ArggonStores, so the cron and horizon in F17 and F18 apply only through global.json and Directory.Build.props targets.
- BinSkim official verdict is non-applicable locally: dotnet/arcade-skills binskim-scan at 0081c3dbdf23d2ee2eeedba24a2d621ab9378dce states SDL does not run on PR validation builds and local scans are a superset, so ArggonStores cannot reproduce the Microsoft Guardian pass or fail verdict locally and must not present a local BinSkim run as release sign-off.

## Validation log

- `gh auth status` exited 0 and reported account Arggon logged in to github.com before any clone or API read.
- HEAD SHAs were pinned per repo with `gh api repos/dotnet/<repo>/commits/HEAD` and recorded under Sources; dotnet/roslyn was read with `gh api repos/dotnet/roslyn/contents/<path>?ref=e8baa584e065da4d66c5b76f5d9457942f8751fb` only and was never cloned.
- `rg -c "^source:" docs/research/dotnet-org/a7-quality-gates.md; echo exit:$?` was run after writing and printed `24` then `exit:0`.
- `wc -l docs/research/dotnet-org/a7-quality-gates.md` was run after writing and printed `318 docs/research/dotnet-org/a7-quality-gates.md`.
- `git status --porcelain` was run after writing and printed `?? docs/research/` because sibling harvest files from parallel agents are also untracked in this worktree.
- Quote verification was run with a Python script that read each finding quote block back from this file and searched for the exact block text in the matching clone file under `/tmp/opencode/dotnet-research/a7/`, with dotnet/roslyn quotes searched in `/tmp/opencode/dotnet-research/a7/roslyn-api/`, and all 24 findings printed OK with at most 3 quote lines each.
- No build, format, or test command for ArggonStores was run, because this harvest writes documentation only and changes no code.
