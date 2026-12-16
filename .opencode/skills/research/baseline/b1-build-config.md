# B1 — Baseline audit: build / config / quality gates (read-only)

## Sources/files read

- path: Directory.Build.props:1 — read in full (9 lines)
- path: Directory.Packages.props:1 — read in full (63 lines)
- path: global.json:1 — read in full (6 lines)
- path: nuget.config:1 — read in full (12 lines)
- path: .editorconfig:1 — read in full (46 lines)
- path: ArggonStores.slnx:1 — read in full (14 lines, 12 projects)
- path: coverlet.runsettings:1 — read in full (14 lines)
- path: concurrent-local.runsettings:1 — read in full (20 lines)
- path: concurrent-local.runsettings.md:1 — read in full (22 lines)
- path: .githooks/pre-commit:1 — read in full (31 lines)
- path: .githooks/no-comments.py:1 — read in full (352 lines)
- path: .github/workflows/ci.yml:1 — read in full (349 lines)
- path: .github/workflows/ci-local.yml:1 — read in full (150 lines)
- path: .github/workflows/codeql.yml:1 — read in full (56 lines)
- path: .github/workflows/cla.yml:1 — read in full (35 lines)
- path: .github/workflows/scorecard.yml:1 — read in full (36 lines)
- path: .github/workflows/deploy.yml:1 — read in full (332 lines)
- path: .github/workflows/release.yml:1 — read in full (81 lines)
- path: .github/workflows/provision.yml:1 — read in full (137 lines)
- path: .github/dependabot.yml:1 — read in full (97 lines)
- path: src/shared/ArggonStores.Shared/ArggonStores.Shared.csproj:12 — spot-read for warning settings (full file, 16 lines)
- path: src/blazor/ArggonStores.Web/ArggonStores.Web.csproj:8 — spot-read for warning settings (full file, 36 lines)
- path: src/api/ArggonStores.Api/ArggonStores.Api.csproj:14 — spot-read for analyzer asset lines (full file, 39 lines)
- path: /tmp/opencode/b1/build.log:364 — local build log from the measured build in Finding 19 (not tracked; bin/obj ignored)

## Findings

1. Central build props set only language/nullability defaults; no warning or analyzer gate exists there.
   - path: Directory.Build.props:3 — `<TargetFramework>net11.0</TargetFramework>`
   - path: Directory.Build.props:4 — `<Nullable>enable</Nullable>`
   - path: Directory.Build.props:5 — `<ImplicitUsings>enable</ImplicitUsings>`
   - path: Directory.Build.props:6 — `<LangVersion>latest</LangVersion>`
   - path: Directory.Build.props:7 — `<AllowMissingPrunePackageData>true</AllowMissingPrunePackageData>`
   - Why it matters: these five properties are the entire file (path: Directory.Build.props:2 — `<PropertyGroup>` through path: Directory.Build.props:8 — `</PropertyGroup>`). There is no `TreatWarningsAsErrors`, `WarningsAsErrors`, `NoWarn`, `AnalysisLevel`, `EnableNETAnalyzers`, `EnforceCodeStyleInBuild`, or documentation-file setting at solution level (see Absent settings list). Warnings therefore never fail a solution build by default.

2. SDK is pinned loosely: exact minimum version with minor roll-forward.
   - path: global.json:3 — `"version": "11.0.100",`
   - path: global.json:4 — `"rollForward": "latestMinor"`
   - Why it matters: any later 11.0.x minor is accepted (`latestMinor`), and there is no `allowPrerelease` key in the file (path: global.json:2 — `"sdk": {` through path: global.json:5 — `}` contains only those two keys). CI honors the pin at path: .github/workflows/ci.yml:44 — `global-json-file: global.json`.

3. NuGet is locked to nuget.org only, with source mapping covering every package.
   - path: nuget.config:4 — `<clear />`
   - path: nuget.config:5 — `<add key="https://api.nuget.org/v3/index.json" value="https://api.nuget.org/v3/index.json" />`
   - path: nuget.config:9 — `<package pattern="*" />`
   - Why it matters: no private feed can be introduced implicitly, and the `*` mapping (path: nuget.config:8 — `<packageSource key="https://api.nuget.org/v3/index.json">`) sends all restores to that single source. There is no audit source or `packageSourceMapping` exemption in the file.

4. Package versions are centrally managed with floating versions allowed; the only test/coverage-adjacent pin is coverlet.collector.
   - path: Directory.Packages.props:3 — `<ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>`
   - path: Directory.Packages.props:4 — `<CentralPackageFloatingVersionsEnabled>true</CentralPackageFloatingVersionsEnabled>`
   - path: Directory.Packages.props:15 — `<PackageVersion Include="coverlet.collector" Version="10.1.1" />`
   - Why it matters: floating versions (path: Directory.Packages.props:4) mean a restore today can resolve newer patches than a restore tomorrow for the same commit, so warning counts from Finding 19 are a snapshot, not a reproducible constant. No analyzer package (`.NetAnalyzers`, `StyleCop`, `Sonar`, `Roslynator`, `TrimAnalyzers`) appears anywhere in path: Directory.Packages.props:7 through path: Directory.Packages.props:61 — the version list is product, Aspire, test, and telemetry packages only.

5. `.editorconfig` sets formatting plus only three diagnostic severities, all `none`, for Blazor analyzers.
   - path: .editorconfig:2 — `root = true`
   - path: .editorconfig:10 — `end_of_line = crlf`
   - path: .editorconfig:31 — `dotnet_diagnostic.BL0010.severity = none`
   - path: .editorconfig:32 — `dotnet_diagnostic.BL0012.severity = none`
   - path: .editorconfig:33 — `dotnet_diagnostic.BL0016.severity = none`
   - Why it matters: apart from BL0010/BL0012/BL0016 there is no `dotnet_diagnostic.*.severity` entry in the file — code-style rules at path: .editorconfig:18 (`dotnet_style_qualification_for_field = false:silent`) through path: .editorconfig:29 (`csharp_style_expression_bodied_accessors = true:suggestion`) are only `silent` or `suggestion`. Without `EnforceCodeStyleInBuild` (absent, see list), these do not gate the build; CI enforces style separately via `dotnet format --verify-no-changes` (Finding 10).

6. Measured contradiction: BL0012 and BL0016 still emit as build warnings despite `severity = none`.
   - path: .editorconfig:32 — `dotnet_diagnostic.BL0012.severity = none`
   - path: .editorconfig:33 — `dotnet_diagnostic.BL0016.severity = none`
   - path: /tmp/opencode/b1/build.log:364 — `    167 Warning(s)` (build summary; code breakdown in Finding 19)
   - Why it matters: BL0012 accounts for 20 of the 167 warnings and BL0016 for 23 (raw log lines halved; each warning is printed twice). BL0010 produced zero warnings. The measured build therefore does not honor the two `none` severities as build suppressions. Cause is not established here — the baseline fact is only that the setting and the build output disagree, so no one should rely on those two lines to silence BL0012/BL0016 in builds.

7. Warning settings exist only as two per-project exceptions, not as a solution policy.
   - path: src/shared/ArggonStores.Shared/ArggonStores.Shared.csproj:12 — `<GenerateDocumentationFile>true</GenerateDocumentationFile>`
   - path: src/shared/ArggonStores.Shared/ArggonStores.Shared.csproj:13 — `<NoWarn>$(NoWarn);CS1591</NoWarn>`
   - path: src/blazor/ArggonStores.Web/ArggonStores.Web.csproj:8 — `<WarningsAsErrors>$(WarningsAsErrors);CS8509</WarningsAsErrors>`
   - Why it matters: `CS1591` (missing XML comment) is suppressed only in Shared, and only `CS8509` (exhaustiveness) is promoted to error, only in Web. Every other project inherits the warning-free default from Finding 1, so the same warning class is an error in one project and ignored in the rest.

8. There is no `Directory.Build.targets` and no `.globalconfig` analyzer configuration file.
   - path: Directory.Build.props:1 — `<Project>` (the only shared props file; `rg --files -g '*.props'` returns exactly `Directory.Build.props` and `Directory.Packages.props`)
   - Why it matters: a repo-wide search for `globalconfig|stylecop|roslynator|sonar|analyzers|\.ruleset` file names returns nothing (see Validation log), and `ls Directory.Build.targets .globalconfig` reports both missing. Any future analyzer tuning has no existing home file and would be greenfield.

9. The solution file lists 12 projects with no build-configuration metadata.
   - path: ArggonStores.slnx:2 — `<Project Path="src/api/ArggonStores.Domain/ArggonStores.Domain.csproj" />`
   - path: ArggonStores.slnx:11 — `<Project Path="tests/ArggonStores.Api.Tests/ArggonStores.Tests.csproj" />`
   - path: ArggonStores.slnx:14 — `</Solution>`
   - Why it matters: path: ArggonStores.slnx:1 through path: ArggonStores.slnx:14 contain only `Project` entries — no folders, build types, or per-configuration properties. `dotnet build ArggonStores.slnx` (Finding 10) is therefore the only build entry point and it applies one uniform configuration to product, test, Aspire, and script projects alike.

10. CI's build job gates formatting, comments, notices, tests, and coverage — but builds without `-warnaserror`.
    - path: .github/workflows/ci.yml:63 — `run: python3 .githooks/no-comments.py --diff "${{ github.event.pull_request.base.sha }}"`
    - path: .github/workflows/ci.yml:66 — `run: dotnet build ArggonStores.slnx`
    - path: .github/workflows/ci.yml:72 — `run: dotnet format ArggonStores.slnx --verify-no-changes --no-restore`
    - path: .github/workflows/ci.yml:82 — `dotnet test tests/ArggonStores.Api.Tests/ArggonStores.Tests.csproj --no-build --no-restore --settings coverlet.runsettings --results-directory "$RESULTS_DIR" --logger "trx;LogFileName=$RESULTS_DIR/api.trx"`
    - Why it matters: the no-comments check runs only on pull requests (path: .github/workflows/ci.yml:62 — `if: github.event_name == 'pull_request'`), the build step passes no warning-as-error flag (path: .github/workflows/ci.yml:66), and style is enforced by the separate format verify (path: .github/workflows/ci.yml:72). The same plain build repeats at path: .github/workflows/ci.yml:221 — `run: dotnet build ArggonStores.slnx`, path: .github/workflows/ci-local.yml:52 — `run: dotnet build ArggonStores.slnx`, and path: .github/workflows/codeql.yml:52 — `run: dotnet build ArggonStores.slnx`.

11. CI coverage gate is a Python script over Cobertura XML with two hard thresholds.
    - path: .github/workflows/ci.yml:119 — `"ArggonStores.Domain": 0.70,`
    - path: .github/workflows/ci.yml:120 — `"ArggonStores.Application": 0.50,`
    - path: .github/workflows/ci.yml:128 — `print("ERROR: no coverage.cobertura.xml reports found", file=sys.stderr)`
    - Why it matters: coverage below 70% (Domain) or 50% (Application) fails CI, and missing reports fail outright — but the gate lives only in YAML, not in path: coverlet.runsettings:8, and Infrastructure/Web/Shared have no minimum at all. The identical gate is duplicated at path: .github/workflows/ci-local.yml:83 (`"ArggonStores.Domain": 0.70,`) and path: .github/workflows/ci-local.yml:84 (`"ArggonStores.Application": 0.50,`), so the two files can drift.

12. CodeQL builds C# manually and treats JavaScript/TypeScript as source-only; it adds no compiler-warning gate.
    - path: .github/workflows/codeql.yml:31 — `- language: csharp`
    - path: .github/workflows/codeql.yml:32 — `build-mode: manual`
    - path: .github/workflows/codeql.yml:33 — `- language: javascript-typescript`
    - path: .github/workflows/codeql.yml:34 — `build-mode: none`
    - Why it matters: the C# build at path: .github/workflows/codeql.yml:52 is the same flag-free `dotnet build`, so CodeQL security queries are the only extra analysis beyond compiler warnings. No `queries:` or `query-filters:` customization appears in the file (path: .github/workflows/codeql.yml:45 through path: .github/workflows/codeql.yml:56).

13. The pre-commit hook runs the no-comments check, then formats staged C# only — and silently skips formatting when `dotnet` is absent.
    - path: .githooks/pre-commit:4 — `python3 "$(dirname "$0")/no-comments.py" || exit 1`
    - path: .githooks/pre-commit:7 — `echo "pre-commit: 'dotnet' not found in PATH; skipping formatting" >&2`
    - path: .githooks/pre-commit:21 — `if ! dotnet format ArggonStores.slnx --no-restore --include "${files[@]}" >/dev/null 2>&1; then`
    - Why it matters: a machine without the SDK still passes the hook after the comment check (path: .githooks/pre-commit:6 through path: .githooks/pre-commit:9 exit 0), while machines with the SDK get staged-file formatting plus `git add` (path: .githooks/pre-commit:29 — `git add -- "${files[@]}"`). The hook is wired via `core.hooksPath=.githooks` in git config (see Validation log), not by anything in the repo files themselves.

14. The no-comments checker covers many file types, exempts generated-template markers, and only inspects staged (or `--diff`) content.
    - path: .githooks/no-comments.py:27 — `".targets": "xml", ".slnx": "xml", ".xml": "xml", ".lock": "hash", ".cs": "csharp",`
    - path: .githooks/no-comments.py:209 — `if text.startswith(("# arggon:generated template=", "// arggon:generated template=", "<!-- arggon:generated template="), i):`
    - path: .githooks/no-comments.py:343 — `print(f"{prefix}: comments are forbidden in source code; found in:", file=sys.stderr)`
    - path: .githooks/no-comments.py:348 — `print("Delete each comment. If it carries a constraint, encode it as a type, a check, or a test instead of prose.", file=sys.stderr)`
    - Why it matters: the exemption at path: .githooks/no-comments.py:209 is why path: .editorconfig:1 (`<!-- arggon:generated template="editorconfig" -->`) may carry that marker. The default mode reads the git index (path: .githooks/no-comments.py:323 — `raw = subprocess.check_output(["git", "diff", "--cached", "--name-only", "--diff-filter=ACMR", "-z"])`), so unstaged comments pass locally until staged or CI runs the `--diff` mode.

15. Coverlet runsettings measure only Domain and Application, in Cobertura format, single-hit.
    - path: coverlet.runsettings:7 — `<Format>cobertura</Format>`
    - path: coverlet.runsettings:8 — `<Include>[ArggonStores.Domain]*,[ArggonStores.Application]*</Include>`
    - path: coverlet.runsettings:9 — `<SingleHit>true</SingleHit>`
    - Why it matters: the include list matches the two assemblies gated in Finding 11; Infrastructure, Web, and Shared code is never measured even when tests exercise it. `SingleHit` (path: coverlet.runsettings:9) is the only tuning — no exclude list, branch-format, or threshold lives in this file.

16. The concurrent-local runsettings bound hangs locally but can mask failures; CI never references it.
    - path: concurrent-local.runsettings:7 — `<TestSessionTimeout>600000</TestSessionTimeout>`
    - path: concurrent-local.runsettings:13 — `<HangDumpEnabled>true</HangDumpEnabled>`
    - path: concurrent-local.runsettings:14 — `<HangDumpTimeout>5</HangDumpTimeout>`
    - path: concurrent-local.runsettings.md:3 — `` `concurrent-local.runsettings` bounds a stalled local test run: blame aborts after five minutes of inactivity and `TestSessionTimeout` is the ten-minute backstop. ``
    - path: concurrent-local.runsettings.md:5 — `The backstop has a masking failure. With roughly 172 to 182 tests left unscheduled, the console can still print `Passed! - Failed: 0, Passed: N` and `dotnet test` can still exit 0.`
    - Why it matters: a bare `dotnet test --settings concurrent-local.runsettings` can report green on a truncated run (path: concurrent-local.runsettings.md:5); only the TRX-guard wrapper described at path: concurrent-local.runsettings.md:10 (`scripts/test-with-trx-guard.sh --settings concurrent-local.runsettings --filter "Category!=E2E"`) proves completion. No workflow file references this runsettings (see Validation log workflow search).

17. Deploy, release, and provision workflows consume already-built artifacts; they contain no build/test quality gate.
    - path: .github/workflows/release.yml:64 — `uses: docker/build-push-action@c3c9e263c25d99ce0380d002d59b67737d91b0dc`
    - path: .github/workflows/deploy.yml:139 — `bash scripts/deploy/release.sh verify-images "$commit" "$RUNNER_TEMP/images.env"`
    - path: .github/workflows/provision.yml:104 — `forwarded=("STACK_DIR=${DEPLOY_STACK_DIR:-/opt/arggonstores}" "SSH_USER=$DEPLOY_SSH_USER" "STACK_TLS=$STACK_TLS" "DEPLOY_SSH_PUBLIC_KEY=$DEPLOY_SSH_PUBLIC_KEY" RELEASE=/opt/arggonstores-provision)`
    - Why it matters: quality is entirely delegated to whichever commit was already published (sha- tags at path: .github/workflows/release.yml:58 — `type=sha,prefix=sha-,format=long`). If a warning-heavy commit reaches `master`, none of these three workflows will notice.

18. Dependabot keeps dependencies and action pins current, weekly, with major-version holds on core frameworks.
    - path: .github/dependabot.yml:3 — `- package-ecosystem: nuget`
    - path: .github/dependabot.yml:6 — `interval: weekly`
    - path: .github/dependabot.yml:14 — `- dependency-name: "Microsoft.EntityFrameworkCore*"`
    - path: .github/dependabot.yml:15 — `update-types: ["version-update:semver-major"]`
    - path: .github/dependabot.yml:86 — `- package-ecosystem: github-actions`
    - Why it matters: major updates for EF Core, ASP.NET Core, `Microsoft.Extensions.*`, OpenAPI, and the dotnet docker images are held back (path: .github/dependabot.yml:11 through path: .github/dependabot.yml:23), so the `11.0.x` baseline in Finding 2 will not move majors automatically. Every workflow action is pinned by full commit SHA (e.g. path: .github/workflows/ci.yml:31 — `uses: actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1`), and Dependabot's `github-actions` entry is what keeps those pins fresh.

19. Measured baseline: the solution builds with 167 warnings and 0 errors; warnings concentrate in tests and the Blazor web project.
    - path: /tmp/opencode/b1/build.log:364 — `    167 Warning(s)`
    - path: /tmp/opencode/b1/build.log:365 — `    0 Error(s)`
    - path: /tmp/opencode/b1/build.log:367 — `Time Elapsed 00:00:49.08`
    - Why it matters: the build was run as `dotnet build ArggonStores.slnx -warnaserror:false` with the user SDK (Finding 20) and exited 0. Raw log lines matching `: warning ` number 334 — exactly twice the summary, because MSBuild prints each warning once during compilation and once in the end-of-build list — with 166 distinct texts (one `CS8602` text in `StorefrontCartStateTest.cs` appears 4 times). Halved counts by code: CS0618 37, CS8604 26, BL0016 23, BL0012 20, CS8602 17, CS8620 16, SYSLIB0066 9, CS8625 7, CS0067 5, CS8631 2, CS8524 2, CS8629 1, CS8619 1, CS8600 1 (total 167). By project: Web.Tests 67, Web 47, Api.Tests 33, Infrastructure 17, Application 1, Api 1, AppHost 1 (total 167). Because there is no `TreatWarningsAsErrors` (Finding 1) and no `-warnaserror` in CI (Finding 10), all 167 warnings pass CI today — including counted-anyway `CS0618` obsolete-API uses in product code and `CS8604`/`CS8602` nullable dereferences in product code.

20. Environment caveat: the system `dotnet` cannot build this repo; the user-local SDK can.
    - path: global.json:3 — `"version": "11.0.100",`
    - path: /tmp/opencode/b1/build.log:1 — build performed with `DOTNET_ROOT=$HOME/.dotnet` and `$HOME/.dotnet` on PATH (SDK 11.0.101), log exit 0
    - Why it matters: a plain `dotnet build ArggonStores.slnx -warnaserror:false` fails immediately with exit 155, `No .NET SDKs were found.` / `Install the [11.0.100] .NET SDK` (see Validation log), because `/usr/bin/dotnet` has no SDK installed beside it. CI is unaffected (it installs the SDK via path: .github/workflows/ci.yml:42 — `uses: actions/setup-dotnet@0f4a354dd5547a28c70b7853dbd95d5b67886e73` with path: .github/workflows/ci.yml:44 — `global-json-file: global.json`), but any local reproduction of Finding 19 must use the user SDK explicitly. The 49-second build left `git status --porcelain` empty (bin/obj ignored).

## Absent settings list

Searched across Directory.Build.props, Directory.Packages.props, every `*.csproj`, `.editorconfig`, `global.json`, `nuget.config`, both runsettings, `.github/workflows/**`, and `.githooks/**` (see Validation log). The following are absent everywhere in that scope, except where an exception is noted:

- `TreatWarningsAsErrors` — absent globally; no project sets it.
- `WarningsAsErrors` (global) — absent; only exception: path: src/blazor/ArggonStores.Web/ArggonStores.Web.csproj:8 — `<WarningsAsErrors>$(WarningsAsErrors);CS8509</WarningsAsErrors>`.
- `NoWarn` (global) — absent; only exception: path: src/shared/ArggonStores.Shared/ArggonStores.Shared.csproj:13 — `<NoWarn>$(NoWarn);CS1591</NoWarn>`.
- `AnalysisLevel` — absent.
- `EnableNETAnalyzers` / `EnableAnalyzers` — absent (no explicit opt-in/out; SDK defaults apply implicitly).
- `AnalysisMode` / `AnalysisModeAllEnabledByDefault` / `AnalysisModeRecommended` — absent.
- `EnforceCodeStyleInBuild` — absent; `.editorconfig` style rules therefore do not run during build (CI compensates with `dotnet format --verify-no-changes`).
- `CodeAnalysisTreatWarningsAsErrors` — absent.
- `RunAnalyzersDuringBuild` / `RunAnalyzersDuringLiveAnalysis` — absent.
- Analyzer packages (`Microsoft.CodeAnalysis.NetAnalyzers`, `StyleCop.Analyzers`, `SonarAnalyzer.*`, `Roslynator.*`, `Microsoft.CodeAnalysis.TrimAnalyzers`, Meziantou, SecurityCodeScan, etc.) — absent from path: Directory.Packages.props:7–61 and from every `*.csproj` `PackageReference` (only `IncludeAssets` mentions of EF Core `analyzers` assets at path: src/api/ArggonStores.Api/ArggonStores.Api.csproj:14 — `<IncludeAssets>runtime; build; native; contentfiles; analyzers; buildtransitive</IncludeAssets>`).
- `.globalconfig` file — absent (and no `.ruleset`, `stylecop.json`, or Roslynator config file anywhere in the repo).
- `Directory.Build.targets` — absent (does not exist at repo root).
- `GenerateDocumentationFile` (global) — absent; only exception: path: src/shared/ArggonStores.Shared/ArggonStores.Shared.csproj:12 — `<GenerateDocumentationFile>true</GenerateDocumentationFile>`.
- `Deterministic`, `ContinuousIntegrationBuild`, `EmbedUntrackedSources`, SourceLink properties — absent from all props/csproj files searched.
- `NuGetAudit` / restore-audit properties — absent from props/csproj files; supply-chain auditing exists only as the Scorecard workflow (path: .github/workflows/scorecard.yml:28 — `uses: ossf/scorecard-action@23f22cd43608bae7a1f1fa2603d7314dee9538a5`).
- `-warnaserror` / `--warnaserror` flags in CI — absent from every `dotnet build` invocation (Finding 10).
- `dotnet_diagnostic.*.severity` entries other than BL0010/BL0012/BL0016 — absent from `.editorconfig`.
- `allowPrerelease` in `global.json` — absent (only `version` and `rollForward` present).
- Branch coverage thresholds and Infrastructure/Web/Shared coverage minimums — absent (only the two line thresholds in Finding 11).

Present, for contrast (so the absent list is not misread as "nothing is configured"): `Nullable=enable` and `ImplicitUsings=enable` (path: Directory.Build.props:4, path: Directory.Build.props:5), central package management (path: Directory.Packages.props:3), format verification in CI (path: .github/workflows/ci.yml:72), no-comments enforcement in hook and PR CI (path: .githooks/pre-commit:4, path: .github/workflows/ci.yml:63), coverlet collection (path: coverlet.runsettings:7), and a coverage gate for two assemblies (path: .github/workflows/ci.yml:119).

## Validation log

- `rg -n "TreatWarningsAsErrors|WarningsAsErrors|NoWarn|AnalysisLevel|EnableNETAnalyzers|EnableAnalyzers|EnforceCodeStyleInBuild|CodeAnalysisTreatWarnings|RunAnalyzers|AnalysisMode|GenerateDocumentationFile|Treat|WarningsNotAsErrors" Directory.Build.props Directory.Packages.props .editorconfig ArggonStores.slnx global.json nuget.config coverlet.runsettings concurrent-local.runsettings .github/workflows/ .githooks/` — no matches, exit:1
- `rg -n "PackageReference.*(Analyzer|CodeAnalysis|StyleCop|Roslyn|Sonar|NetAnalyzers|TrimAnalyzers)" --glob '*.csproj' --glob '*.props' .` — no matches, exit:0 (rg exit swallowed by head pipeline; output empty)
- `rg --files -g '*.props' -g '*.targets'` — only Directory.Build.props and Directory.Packages.props, exit:0
- `rg --files -g '*.csproj' | sort` — 12 projects listed, exit:0
- `rg -n -i "warn|analyz|code.*style|documentationfile|deterministic|nullablecontextoptions" --glob '*.csproj' --glob '*.props' --glob '*.targets' .` — 6 hits (Shared GenerateDocumentationFile/NoWarn, Web WarningsAsErrors, EF Core IncludeAssets analyzers x3), exit:0
- `rg -n "IncludeAssets|PrivateAssets|Analyzer" --glob '*.csproj' .` — 9 hits (EF Core assets + PrivateAssets only), exit:0
- `rg -n "dotnet (build|test|format)|warnaserror|TreatWarnings|verify-no-changes|no-comments|coverlet|concurrent" .github/workflows/ .githooks/` — build/format/test lines listed in Finding 10, no warnaserror anywhere, exit:0
- `rg -n "dotnet_diagnostic|severity|file_header|end_of_line|charset" .editorconfig` — BL0010/12/16 none + charset/end_of_line lines only, exit:0
- `rg --files -g '*.runsettings' | sort` — concurrent-local.runsettings, coverlet.runsettings, exit:0
- `ls -la Directory.Build.targets Directory.Packages.targets` — both `No such file or directory`, exit:2
- `rg --files | rg -i "globalconfig|stylecop|roslynator|sonar|analyzers|\.ruleset"` — no matches, exit:1
- `ls -la .globalconfig Directory.Build.targets` — both `No such file or directory`, exit:2
- `wc -l .github/workflows/*.yml .github/dependabot.yml .github/release.yml` — 1305 total lines across 10 files, exit:0
- `git config --get core.hooksPath` — `.githooks`, exit:0
- `git log --oneline -1` — `0f753950 Merge pull request #236 from Arggon/chore/upgrade-dotnet-11-and-dependencies`, exit:0
- `dotnet build ArggonStores.slnx -warnaserror:false` (system dotnet, no DOTNET_ROOT) — `No .NET SDKs were found.` / `Install the [11.0.100] .NET SDK`, exit:155
- `DOTNET_ROOT=$HOME/.dotnet $HOME/.dotnet/dotnet --list-sdks` — `11.0.101 [/home/arggondev/.dotnet/sdk]`, exit:0
- `export DOTNET_ROOT=$HOME/.dotnet; export PATH=$HOME/.dotnet:$PATH; dotnet build ArggonStores.slnx -warnaserror:false > /tmp/opencode/b1/build.log 2>&1` — succeeded, `167 Warning(s)` / `0 Error(s)` / `Time Elapsed 00:00:49.08`, exit:0
- `rg -c "warning " /tmp/opencode/b1/build.log` — `334` (2x the 167 summary; each warning printed twice), exit:0
- `rg ": warning " /tmp/opencode/b1/build.log | sort -u | wc -l` — `166` distinct warning texts, exit:0
- `rg -o "warning [A-Z]+[0-9]+" /tmp/opencode/b1/build.log | sort | uniq -c | sort -rn` — CS0618 74, CS8604 52, BL0016 46, BL0012 40, CS8602 34, CS8620 32, SYSLIB0066 18, CS8625 14, CS0067 10, CS8631 4, CS8524 4, CS8629 2, CS8619 2, CS8600 2 (raw, halve for Finding 19), exit:0
- `git status --porcelain` (before writing this file, and after the build) — empty output, exit:0
