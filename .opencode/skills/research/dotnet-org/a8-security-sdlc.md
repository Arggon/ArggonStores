# A8 Security, supply-chain, and SDLC harvest

Scope pins are the default-branch HEAD commits listed under Sources and were read from sparse clones under `/tmp/opencode/dotnet-research/a8/` after `gh auth status` succeeded. Each finding carries a pinned source URL, upstream path, a verbatim quote of at most three lines, one why sentence for ArggonStores POS and e-commerce, and local applies_to paths. A finding whose evidence could not be verified was deleted rather than retained.

## Sources

- dotnet/arcade at `868c5c3b76acd3f3f9ab32d543070751ec7e63ab` (branch `main`, HEAD pinned via `gh api repos/dotnet/arcade/commits/HEAD`)
- dotnet/dotnet-docker at `aad7714d07ac749a85f2d5ba4019b29cc1bb3001` (branch `main`, HEAD pinned via `gh api repos/dotnet/dotnet-docker/commits/HEAD`)
- dotnet/reproducible-builds at `c20713ee540a5e8adea5838ceb1d81aa0186b3b0` (branch `main`, HEAD pinned via `gh api repos/dotnet/reproducible-builds/commits/HEAD`)
- dotnet/org-policy at `dccfd079278956da9a8bc2dd8e57f8423401dbb5` (branch `main`, HEAD pinned via `gh api repos/dotnet/org-policy/commits/HEAD`)
- dotnet/skills at `a82b402b5196b2a9d9d4f298d19981d5d75d86f6` (branch `main`, HEAD pinned via `gh api repos/dotnet/skills/commits/HEAD`)
- dotnet/eShopSupport at `1a772ff84f750167c020fc8b678b7433290ba783` (branch `main`, HEAD pinned via `gh api repos/dotnet/eShopSupport/commits/HEAD`)

Sparse-clone roots: `/tmp/opencode/dotnet-research/a8/arcade`, `/tmp/opencode/dotnet-research/a8/dotnet-docker`, `/tmp/opencode/dotnet-research/a8/reproducible-builds`, `/tmp/opencode/dotnet-research/a8/org-policy`, `/tmp/opencode/dotnet-research/a8/skills`, and `/tmp/opencode/dotnet-research/a8/eShopSupport`. Skills evidence is limited to `.github/` as briefed, and eShopSupport evidence is limited to `.github/` as briefed.

## Findings

### F01 SBOM for every asset-producing job

source: https://github.com/dotnet/arcade/blob/868c5c3b76acd3f3f9ab32d543070751ec7e63ab/Documentation/SBOMGenerationGuidance.md
path: dotnet/arcade/Documentation/SBOMGenerationGuidance.md
quote:
```text
part of the requiements to be compliant with the Executive Order on Cyber Security, each repository
involved in the composition of .NET needs to produce and upload an SBOM for each job of their
official build that produces or modifies any assets. In this initial phase, we are focusing our
```
why: ArggonStores POS and e-commerce releases should ship an SBOM because a compromised dependency in checkout or payment-adjacent code must be traceable to affected images and storefront builds.
applies_to: .github/workflows/release.yml, repo-wide

### F02 Review the SPDX SBOM against shipped outputs

source: https://github.com/dotnet/arcade/blob/868c5c3b76acd3f3f9ab32d543070751ec7e63ab/Documentation/SBOMGenerationGuidance.md
path: dotnet/arcade/Documentation/SBOMGenerationGuidance.md
quote:
```text
For each SBOM produced, you should download the `spdx2.2/manifest.spdx.json` file to make sure all the
build outputs, OSS (Open Source Software) dependencies are captured in the manifest and that
the product name and version for the SBOM match expectations.
```
why: ArggonStores should verify its release SBOM captures API and storefront outputs plus open-source dependencies so vulnerability response can answer which POS and e-commerce versions contain a flawed package.
applies_to: .github/workflows/release.yml, THIRD-PARTY-NOTICES.md

### F03 CodeQL as a separate SDL pipeline

source: https://github.com/dotnet/arcade/blob/868c5c3b76acd3f3f9ab32d543070751ec7e63ab/Documentation/CodeQLGuidance.md
path: dotnet/arcade/Documentation/CodeQLGuidance.md
quote:
```text
CodeQL adds a significant time to builds. We therefore recommend creating a new, seperate pipeline instead of incorporating CodeQL scans into existing PR or testing pipelines.
```
why: ArggonStores should keep CodeQL out of the fast POS pull-request path because a separate scan finds security flaws in payment and account code without slowing every storefront change.
applies_to: .github/workflows/codeql.yml

### F04 Fail signing when a signable file has no signing information

source: https://github.com/dotnet/arcade/blob/868c5c3b76acd3f3f9ab32d543070751ec7e63ab/Documentation/Signing.md
path: dotnet/arcade/Documentation/Signing.md
quote:
```text
  - The tool will report an error if a [signable file](https://microsoft.sharepoint.com/teams/codesigninfo/Wiki/Signable%20Files.aspx) is discovered for which no signing information was found. That means that all signable files will need to be either explicitly ignored or have signing information attributed in one of the many ways explained below.
```
why: ArggonStores release signing should fail closed on unsigned binaries because a silently unsigned POS installer or API artifact could bypass trust checks at customer stores.
applies_to: .github/workflows/release.yml, repo-wide

### F05 Embed producing repo and SHA in shipped assets

source: https://github.com/dotnet/arcade/blob/868c5c3b76acd3f3f9ab32d543070751ec7e63ab/Documentation/InfrastructureEcosystemOverview.md
path: dotnet/arcade/Documentation/InfrastructureEcosystemOverview.md
quote:
```text
- **Given an asset that is part of .NET Core, we must be able to determine the SHA and repo at which that asset was produced** – After a product has shipped, it is often necessary to identify where an asset came from for the purposes of servicing or failure repro. Where possible, the SHA and repo that produced the asset should be embedded within the asset.
```
why: ArggonStores should embed or record the producing commit for every release asset because POS incident response must map a shipped image back to the exact source that built it.
applies_to: Directory.Build.props, .github/workflows/release.yml

### F06 Bounded Dependabot updates for NuGet with a pull-request limit

source: https://github.com/dotnet/arcade/blob/868c5c3b76acd3f3f9ab32d543070751ec7e63ab/.github/dependabot.yml
path: dotnet/arcade/.github/dependabot.yml
quote:
```text
updates:
  - package-ecosystem: "nuget"
    open-pull-requests-limit: 5
```
why: ArggonStores should keep bounded NuGet update proposals because POS and e-commerce dependencies need security fixes without overwhelming maintainers with pull requests.
applies_to: .github/dependabot.yml, Directory.Packages.props

### F07 Generate a container SPDX SBOM with Syft

source: https://github.com/dotnet/dotnet-docker/blob/aad7714d07ac749a85f2d5ba4019b29cc1bb3001/eng/docker-tools/Dockerfile.syft
path: dotnet/dotnet-docker/eng/docker-tools/Dockerfile.syft
quote:
```text
RUN --mount=from=scan-image,source=/,target=/rootfs \
    ["/syft", "scan", "/rootfs/", "--select-catalogers", "image", "--output", "spdx-json=/manifest.spdx.json"]
```
why: ArggonStores container releases should carry a Syft SPDX manifest because store operators need a machine-readable inventory of operating-system and runtime packages inside POS and web images.
applies_to: .github/workflows/release.yml, src/api/ArggonStores.Api/Dockerfile, src/blazor/ArggonStores.Web/Dockerfile

### F08 Store image signatures as OCI referrer artifacts

source: https://github.com/dotnet/dotnet-docker/blob/aad7714d07ac749a85f2d5ba4019b29cc1bb3001/documentation/image-signatures.md
path: dotnet/dotnet-docker/documentation/image-signatures.md
quote:
```text
Signatures are stored as [OCI referrer artifacts](https://github.com/opencontainers/distribution-spec/blob/main/spec.md#listing-referrers)
attached to the signed image in the registry. This structure is visible when
```
why: ArggonStores should treat GHCR signature artifacts as first-class release evidence because POS operators need to verify that a pulled web or API image is the signed release rather than a substituted image.
applies_to: .github/workflows/release.yml

### F09 Verify signatures by full digest because tags are mutable

source: https://github.com/dotnet/dotnet-docker/blob/aad7714d07ac749a85f2d5ba4019b29cc1bb3001/documentation/image-signatures.md
path: dotnet/dotnet-docker/documentation/image-signatures.md
quote:
```text
> Always use full image digests when verifying signatures, since image tags are
> mutable.
```
why: ArggonStores deployment and verification instructions should pin images by digest because a mutable tag moved after release would silently change the POS or storefront code running at a store.
applies_to: .github/workflows/release.yml, docker-compose.yml

### F10 Distroless images run non-root without a shell

source: https://github.com/dotnet/dotnet-docker/blob/aad7714d07ac749a85f2d5ba4019b29cc1bb3001/documentation/distroless.md
path: dotnet/dotnet-docker/documentation/distroless.md
quote:
```text
- Non-root user by default
- No package manager
- No shell
```
why: ArggonStores should prefer distroless final images for the POS API because removing the shell and package manager shrinks the attack surface reachable from a compromised storefront-facing service.
applies_to: src/api/ArggonStores.Api/Dockerfile, src/blazor/ArggonStores.Web/Dockerfile

### F11 Native AOT sample final stage runs as the app user

source: https://github.com/dotnet/dotnet-docker/blob/aad7714d07ac749a85f2d5ba4019b29cc1bb3001/samples/AspNetCoreNativeAot/Dockerfile
path: dotnet/dotnet-docker/samples/AspNetCoreNativeAot/Dockerfile
quote:
```text
COPY --link --from=build /app .
USER $APP_UID
ENTRYPOINT ["./AspNetCoreNativeAot"]
```
why: ArggonStores final container stages should drop privileges in the image definition because the POS API should not run as root in customer stores even if orchestration defaults are permissive.
applies_to: src/api/ArggonStores.Api/Dockerfile, src/blazor/ArggonStores.Web/Dockerfile

### F12 Trimmed single-file container publishing

source: https://github.com/dotnet/dotnet-docker/blob/aad7714d07ac749a85f2d5ba4019b29cc1bb3001/samples/ConsoleAppWithGlobalization/ConsoleAppWithGlobalization.csproj
path: dotnet/dotnet-docker/samples/ConsoleAppWithGlobalization/ConsoleAppWithGlobalization.csproj
quote:
```text
    <EnableSdkContainerSupport>true</EnableSdkContainerSupport>
    <PublishSingleFile>true</PublishSingleFile>
    <PublishTrimmed>true</PublishTrimmed>
```
why: ArggonStores should evaluate trimmed single-file publishing for small POS utilities because a smaller self-contained artifact reduces unused code in offline store tooling while API and Blazor workloads need separate compatibility proof.
applies_to: repo-wide

### F13 Reproducible build properties for repository URL and CI determinism

source: https://github.com/dotnet/reproducible-builds/blob/c20713ee540a5e8adea5838ceb1d81aa0186b3b0/README.md
path: dotnet/reproducible-builds/README.md
quote:
```text
- `PublishRepositoryUrl` = `true`
- `DebugType` = `embedded`. You can specify `portable` in your project if you prefer, but you'll need to upload that `.snupkg` file too.
- `ContinuousIntegrationBuild` = `true` on CI systems
```
why: ArggonStores should set repository URL and deterministic CI properties repo-wide because a POS release rebuilt from the same commit must produce traceable symbols and comparable binaries during incident investigation.
applies_to: Directory.Build.props

### F14 Isolated builds depend only on the chosen SDK and package feed

source: https://github.com/dotnet/reproducible-builds/blob/c20713ee540a5e8adea5838ceb1d81aa0186b3b0/README.md
path: dotnet/reproducible-builds/README.md
quote:
```text
This package configures a variety of properties and item groups to prevent your build from unintentionally 
depending on other installed software that's not described by your repo. All build dependencies should come
from either the MSBuild SDK you've chosen, or from nuget packages restored from your package feed. 
```
why: ArggonStores builds should depend only on the pinned SDK and restored packages because a developer machine with extra software must not silently change the POS or e-commerce binary shipped to stores.
applies_to: Directory.Build.props, Directory.Packages.props, nuget.config, global.json

### F15 Default branch protection prevents force pushes and requires pull requests

source: https://github.com/dotnet/org-policy/blob/dccfd079278956da9a8bc2dd8e57f8423401dbb5/doc/PR19.md
path: dotnet/org-policy/doc/PR19.md
quote:
```text
The default branches should have branch protection rules, such as preventing
force pushes and requiring PRs.
```
why: ArggonStores should protect its default branch because direct pushes to the POS and e-commerce mainline would bypass the review that catches payment and inventory regressions.
applies_to: repo-wide

### F16 Release branch protection prevents force pushes and requires pull requests

source: https://github.com/dotnet/org-policy/blob/dccfd079278956da9a8bc2dd8e57f8423401dbb5/doc/PR20.md
path: dotnet/org-policy/doc/PR20.md
quote:
```text
Release branches should have branch protection rules, such as preventing force
pushes and requiring PRs.
```
why: ArggonStores should protect release branches because a force-pushed release branch could rewrite the code behind a tagged storefront version after customers received it.
applies_to: repo-wide

### F17 Restrict GitHub Actions to local or patterned allowlists

source: https://github.com/dotnet/org-policy/blob/dccfd079278956da9a8bc2dd8e57f8423401dbb5/doc/PR23.md
path: dotnet/org-policy/doc/PR23.md
quote:
```text
Microsoft-owned repos should [restrict] which GitHub Actions can be used. For
repos that use workflows, the actions should be restricted to **Local Only** or
[by specifying a list of patterns][patterns] that describe which actions are
```
why: ArggonStores should restrict which third-party Actions can run because a compromised marketplace action in a release workflow could exfiltrate secrets or tamper with POS images.
applies_to: .github/workflows/

### F18 Weekly Dependabot updates for GitHub Actions

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.github/dependabot.yml
path: dotnet/skills/.github/dependabot.yml
quote:
```text
  package-ecosystem: github-actions
  schedule:
    interval: weekly
```
why: ArggonStores should receive weekly GitHub Actions update proposals because unpatched workflow actions are part of the supply chain that builds and publishes POS and e-commerce images.
applies_to: .github/dependabot.yml, .github/workflows/

### F19 Verify downloaded tool archives against a pinned checksum before execution

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.github/workflows/actionlint.yml
path: dotnet/skills/.github/workflows/actionlint.yml
quote:
```text
          # extracting/executing it, so a compromised asset or transport can't
          # run attacker-controlled code on the runner.
          echo "${ACTIONLINT_SHA256}  actionlint.tar.gz" | sha256sum -c -
```
why: ArggonStores workflows should verify any downloaded tool by pinned checksum before running it because a compromised scanner binary in CI could poison POS or storefront releases undetected.
applies_to: .github/workflows/

### F20 Check out with pinned action SHA and no persisted credentials

source: https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.github/workflows/skill-validator.yml
path: dotnet/skills/.github/workflows/skill-validator.yml
quote:
```text
      - uses: actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v6
        with:
          persist-credentials: false
```
why: ArggonStores workflows should not persist checkout credentials by default because a leaked build token could be abused against the repository that ships POS and e-commerce software.
applies_to: .github/workflows/

## Conflicts/non-applicable

- SBOM tooling location conflicts: the Arcade SBOM guidance says at its line 3 that the document needs an update for 1ES PT changes, while the current Arcade template at `eng/common/templates/steps/generate-sbom.yml` delegates to core templates with `is1ESPipeline: false`. Both sides point to Azure DevOps template machinery, whereas ArggonStores releases through GitHub Actions with buildx `sbom: true` and provenance in `.github/workflows/release.yml`, so the transferable practice is SPDX output and review, not the ADO template verbatim.
- SBOM failure mode conflicts: Arcade guidance documents `sbomContinueOnError` defaulting to not breaking the build in `Documentation/SBOMGenerationGuidance.md` lines 82-83, while a fail-closed release gate for tagged ArggonStores GHCR images would block publication when the SBOM is missing. Both positions are recorded, and the POS release recommendation in this harvest is fail-closed for tagged releases and continue-on-error only for diagnostics.
- CodeQL platform conflicts: Arcade guidance requires CodeQL 3000 with results published to TSA and SDL tooling handled by 1ES Pipeline Templates, while ArggonStores already runs `github/codeql-action` from `.github/workflows/codeql.yml` on GitHub-hosted runners. The separate-pipeline principle transfers, and the Arcade Azure Pipelines and TSA wiring does not transfer literally.
- CodeQL-only classifier trap: `dotnet/dotnet-docker/CodeQL.yml` at the pinned SHA contains only `path_classifiers` for sample wwwroot libraries and summarizes no scan workflow in the sparse checkout, so it must not be copied as a CodeQL setup for ArggonStores. The usable evidence is the Arcade separate-pipeline guidance in F03, not that classifier file.
- Release signing platform conflicts: Arcade signing uses MicroBuild and ESRP, and `eng/validate-signing.yml` notes that real signing only runs in the internal official build and is not testable locally or in a pull request, while `dotnet/dotnet-docker/eng/docker-tools/templates/jobs/sign-images.yml` signs and then verifies container images and `documentation/image-signatures.md` documents Notary verification. ArggonStores uses GitHub attestations in `.github/workflows/release.yml`, so Arcade certificate assignment and ESRP wiring are reference-only and the container digest-verification practice is the transferable part.
- Third-party binary signing conflicts: `dotnet/arcade/eng/Signing.props` requires already-signed third-party libraries to be dual-signed with a third-party certificate, while ArggonStores consumes NuGet packages without an equivalent Arcade signing step. Both sides are kept, and the applicable ArggonStores analogue is package provenance and SBOM review rather than adopting Microsoft certificate names.
- Org-policy secrets rule is non-applicable as written: `dotnet/org-policy/doc/PR21.md` says Microsoft-owned repos should not leverage GitHub secrets because secrets are assumed maintained on Azure DevOps mirrors, while ArggonStores is not Microsoft-owned and its release workflow uses the GitHub token for GHCR and its compose stack expects operator-provided secrets such as the JWT secret. Deleting GitHub secrets on that basis would break ArggonStores publishing, so the transferable practice is least-privilege token scope and F20 credential handling, not PR21 verbatim.
- Org-policy Actions restriction conflicts with marketplace use: PR23 in F17 allows Local Only or a pattern allowlist for Microsoft-owned repos, while ArggonStores workflows intentionally use pinned marketplace actions such as Docker, CodeQL, setup-dotnet, and Scorecard actions already pinned by SHA in local workflow files. Both sides are kept, and the ArggonStores equivalent is SHA pinning plus Dependabot for actions in F18, not Local Only.
- Branch-protection severity conflicts inside org-policy: `doc/README.md` table lists PR19 and PR20 as Warning while PR23 is Error, yet each rule text says branches should have protection. Both the warning severity and the rule text are recorded, and ArggonStores should treat default and release branch protection as required checks regardless of the upstream warning label.
- Scorecard and dependency-review action have no scoped upstream evidence: searches of the sparse scoped trees at the pinned SHAs found no OpenSSF Scorecard workflow and no dependency-review action in dotnet/arcade, dotnet/reproducible-builds, dotnet/dotnet-docker, dotnet/org-policy, dotnet/skills/.github, or the absent dotnet/eShopSupport/.github, so no Scorecard or dependency-review finding is claimed. ArggonStores already has a local `.github/workflows/scorecard.yml`, which is a local observation only and not upstream evidence in this harvest.
- eShopSupport scoped path is absent: the tree at `1a772ff84f750167c020fc8b678b7433290ba783` contains no `.github/` directory in the sparse clone and no `.github` paths in the `gh api` recursive tree, so no finding is sourced from dotnet/eShopSupport/.github. The root `SECURITY.md` in that repo is a Microsoft template outside the briefed `.github` scope and was therefore excluded as finding evidence.
- Skills PAT-pool and generated-workflow pattern conflicts with minimal secrets: several generated workflows under `dotnet/skills/.github/workflows/` use a Copilot PAT pool environment and many secrets, while other hand-authored workflows use `persist-credentials: false` and read-only permissions. Both patterns exist at the pinned SHA, and only the read-only, non-persisted credential pattern in F20 is recommended for ArggonStores POS workflows.
- Non-root coverage is partial locally: the samples in F11 use `USER $APP_UID` and the local API Dockerfile at `src/api/ArggonStores.Api/Dockerfile` already ends with `USER app`, while the local Web Dockerfile at `src/blazor/ArggonStores.Web/Dockerfile` has no `USER` directive and relies on the nginx image entrypoint behaviour. Both facts are kept, and the Web image needs an explicit non-root verification before claiming parity.
- Syft builder root user conflicts with final-image hardening: `dotnet/dotnet-docker/eng/docker-tools/Dockerfile.syft` runs its scan stage as root to mount the target rootfs, while F10 final images should be non-root and distroless. Both are correct for their stage, and ArggonStores must not copy the builder stage user into POS or storefront final images.
- Trimming and AOT applicability conflicts: F12 trimmed single-file publishing and the Native AOT sample at `dotnet/dotnet-docker/samples/AspNetCoreNativeAot/AspNetCoreNativeAot.csproj` with PublishAot true suit small console and native workloads, while the ArggonStores Blazor Web app publishes a browser workload and the API uses reflection-heavy frameworks where trimming and AOT need compatibility proof. Both the samples and the local constraint are kept, so no repo-wide PublishAot or PublishTrimmed enablement is claimed.
- Reproducible-builds framework warning is non-applicable locally: the Isolated SDK warning RPB0002 targets .NET Framework reference assemblies under `src/DotNet.ReproducibleBuilds.Isolated/Sdk/Sdk.props`, while ArggonStores targets `net11.0` in `Directory.Build.props`. The isolated-dependency principle in F14 transfers, and the net462 remediation detail does not.
- Mutable image tags conflict locally: F09 requires digest verification because tags are mutable, while `docker-compose.yml` defaults API and Web images to mutable `latest` style image variables for self-hosted installs. Both are recorded, and fixing that is a digest-pinning change to deployment docs and compose examples rather than a reason to reject digest verification.

## Validation log

Commands are recorded verbatim in the final worker report and the decisive checks are `rg -c "^source:" docs/research/dotnet-org/a8-security-sdlc.md; echo exit:$?`, `wc -l docs/research/dotnet-org/a8-security-sdlc.md`, and `git status --porcelain` run in the worktree root. Quote verification was performed against the sparse clones at the pinned SHAs before writing, requiring every quote block to appear verbatim in its upstream file and every finding to contain source, path, quote, why, and applies_to fields.

rg source count: 20, exit:0
wc output: 294 docs/research/dotnet-org/a8-security-sdlc.md
git status output: ?? docs/research/

