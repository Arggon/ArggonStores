# CI on GitHub Actions

The repository's continuous integration runs entirely on GitHub-hosted runners (`.github/workflows/ci.yml`). No self-hosted agent is involved. Because the repository is public, standard runners are free.

## Triggers

`ci.yml` runs on every push and pull request targeting `master` or `dev`. Runs for the same ref cancel the previous one in progress (`concurrency` with `cancel-in-progress`).

## Jobs

| Job | What it runs | Typical duration |
|---|---|---|
| `build-and-test` | Tailwind bundle freshness, no-comments policy (pull requests), `dotnet build`, `dotnet format --verify-no-changes`, Static Web App header assertions, API + Web tests with coverage, coverage gate | 10–15 min |
| `merge-harnesses` | `scripts/ci/run-merge-harnesses.sh`: the shell and Python test battery for the deploy scripts, CI scripts and SQL kits, including the Bicep build and lint of `infra/email/acs-email.bicep` and `infra/postgres-chile/main.bicep` | 3–6 min |
| `e2e` | `tests/ArggonStores.E2E.Tests`: the Aspire AppHost with a PostgreSQL container, Playwright (Chromium) against the real app | 10–25 min |

The three jobs run in parallel. `build-and-test` is the name the branch ruleset requires; do not rename it without updating the ruleset.

## Details worth knowing

- **No-comments policy.** `.githooks/no-comments.py` also scans `.yml`. Workflow files carry no `#` comments, which is why actions are pinned by commit SHA without a version comment. Dependabot's `github-actions` ecosystem keeps the pins current.
- **Test containers.** The API tests label their Testcontainers instances with `arggon.testcontainers=1` and `arggon.ci.build=$BUILD_BUILDID`. The workflow sets `BUILD_BUILDID` to the GitHub run id and `scripts/ci/cleanup-testcontainers.sh` removes them even when the job fails.
- **Coverage.** API and Web tests write `coverage.cobertura.xml` next to each TRX file under the job's results directory. `scripts/ci/trim-missing-trx-attachments.sh` drops attachment entries whose coverage file is absent before the TRX files are uploaded as the `test-results` artifact. The gate enforces line coverage of at least 70% for `ArggonStores.Domain` and 50% for `ArggonStores.Application`, and prints a table in the job summary.
- **E2E.** Aspire CLI is pinned to 17.0.0 (the version `aspire.config.json` and the deploy expect). The job retries the suite once with Playwright traces enabled (`scripts/ci/e2e-trace-mode.sh`) and uploads `e2e-traces` only when it fails. On a GitHub-hosted runner no host-network sibling container is needed; `scripts/ci/run-host-network.sh` is only for agents that themselves run inside a container.
- **Static Web App headers.** The `@azure/static-web-apps-cli` emulator serves `src/blazor/ArggonStores.Web/wwwroot` and the job asserts the Content-Security-Policy directives and the immutable `Cache-Control` on fonts that production serves.

## Manual run

`.github/workflows/ci-local.yml` runs the same checks on demand (`workflow_dispatch`) on any ref, with an optional `include_e2e` input. The runner comes from the repository variable `CI_LOCAL_RUNNER` and defaults to `ubuntu-latest`.

For a full local run use the canonical entrypoint:

```bash
bash scripts/ci/run-local-ci.sh --pr <number> [--include-e2e]
```

It verifies that `HEAD` matches the pull request head, runs the same battery and writes a manifest under `artifacts/local-ci/<sha>/manifest.json`.

## Adding a check

1. Add the step to `ci.yml` (or a script under `scripts/ci/` plus its test under `scripts/tests/`, which the `merge-harnesses` job runs automatically).
2. Pin any new action by SHA.
3. If the check must block merges, add its job name to the "Protect master and dev" ruleset.

## Container images

`.github/workflows/release.yml` publishes three multi-arch images (`linux/amd64`, `linux/arm64`) to GitHub Container Registry with an SBOM, build provenance and a provenance attestation:

| Image | Dockerfile |
|---|---|
| `ghcr.io/arggon/arggonstores-api` | `src/api/ArggonStores.Api/Dockerfile` |
| `ghcr.io/arggon/arggonstores-web` | `src/blazor/ArggonStores.Web/Dockerfile` |
| `ghcr.io/arggon/arggonstores-db-scripts` | `scripts/ArggonStores.DbScripts/Dockerfile` |

Tags depend on what triggered the run:

| Trigger | Tags |
|---|---|
| Push to `master`, or a manual run | `sha-<full commit sha>` |
| Push of a `v*.*.*` tag | `sha-<full commit sha>`, `1.x.y`, `1.x`, `latest` |

`sha-…` tags are immutable and are what production deploys: `aspire deploy` never builds from source. In publish mode the AppHost declares `api` and `db-scripts` as containers of those images at the tag given by `Parameters:api-image-tag` (`scripts/deploy/deploy-prod.sh` passes `API_IMAGE_TAG`), so the cloud runs the same attested artifact that self-hosters pull. `latest` only moves with a release tag, which is what `docker-compose.yml` uses by default.

## Production deploy

`.github/workflows/deploy.yml` deploys those images on demand, from `master`, with an approval on the `production` environment. The procedure is in [deploy-github-actions.md](deploy-github-actions.md).
