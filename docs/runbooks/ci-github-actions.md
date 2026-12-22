# CI on GitHub Actions

The repository's continuous integration runs entirely on GitHub-hosted runners (`.github/workflows/ci.yml`). No self-hosted agent is involved. Because the repository is public, standard runners are free.

## Triggers

`ci.yml` runs on every push and pull request targeting `master`. Runs for the same ref cancel the previous one in progress (`concurrency` with `cancel-in-progress`).

## Jobs

| Job | What it runs | Typical duration |
|---|---|---|
| `build-and-test` | Tailwind bundle freshness, no-comments policy (pull requests), `dotnet build`, `dotnet format --verify-no-changes`, API + Web tests with coverage, coverage gate | 10–15 min |
| `merge-harnesses` | `scripts/ci/run-merge-harnesses.sh`: the shell and Python test battery for the deploy scripts, CI scripts and SQL kits | 3–6 min |
| `e2e` | `tests/ArggonStores.E2E.Tests`: the Aspire AppHost with a PostgreSQL container, Playwright (Chromium) against the real app | 10–25 min |
| `stack` | Builds the four images and drives the real Compose stack on the runner over a local sshd: install, stage, smokes, cutover, rollback under the request poller, backup, restore verification and doctor | 20–40 min |

The four jobs run in parallel. `build-and-test` is the name the branch ruleset requires; do not rename it without updating the ruleset.

## Details worth knowing

- **No-comments policy.** `.githooks/no-comments.py` also scans `.yml`. Workflow files carry no `#` comments, which is why actions are pinned by commit SHA without a version comment. Dependabot's `github-actions` ecosystem keeps the pins current.
- **Test containers.** The API tests label their Testcontainers instances with `arggon.testcontainers=1` and `arggon.ci.build=$BUILD_BUILDID`. The workflow sets `BUILD_BUILDID` to the GitHub run id and `scripts/ci/cleanup-testcontainers.sh` removes them even when the job fails.
- **Coverage.** API and Web tests write `coverage.cobertura.xml` next to each TRX file under the job's results directory. `scripts/ci/trim-missing-trx-attachments.sh` drops attachment entries whose coverage file is absent before the TRX files are uploaded as the `test-results` artifact. The gate enforces line coverage of at least 70% for `ArggonStores.Domain` and 50% for `ArggonStores.Application`, and prints a table in the job summary.
- **E2E.** Aspire CLI is pinned to 17.0.0 (the version `aspire.config.json` and the deploy expect). The job retries the suite once with Playwright traces enabled (`scripts/ci/e2e-trace-mode.sh`) and uploads `e2e-traces` only when it fails.
- **Served headers.** The web image renders the Content-Security-Policy, the routes and the fallback from its nginx templates; the served-headers fixture (`tests/ArggonStores.Web.Tests/Fixtures/web-served-headers.json`) and the parity tests pin them, and the `stack` job exercises the real image.

## Manual run

`.github/workflows/ci-local.yml` runs the same checks on demand (`workflow_dispatch`) on any ref, with an optional `include_e2e` input. The runner comes from the repository variable `CI_LOCAL_RUNNER` and defaults to `ubuntu-latest`.

For a full local run use the canonical entrypoint:

```bash
bash scripts/ci/run-local-ci.sh --pr <number> [--include-e2e]
```

It verifies that `HEAD` matches the pull request head, runs the same battery and writes a manifest under `artifacts/local-ci/<sha>/manifest.json`.

## Adding a check

1. Add the step to `ci.yml` (or a script under `scripts/ci/` plus its test under `scripts/tests/` and an entry for it in `scripts/ci/run-merge-harnesses.sh`, whose entries the `merge-harnesses` job runs).
2. Pin any new action by SHA.
3. If the check must block merges, add its job name to the "Protect master" ruleset.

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

`sha-…` tags are immutable and are what production deploys: `deploy.yml` resolves them by digest and verifies their provenance before staging a release, so the cloud runs the same attested artifact that self-hosters pull. `latest` only moves with a release tag, which is what `docker-compose.yml` uses by default.

To test the container image builds and inspect the computed tags and labels without logging in to GHCR, pushing images, or creating provenance attestations, dispatch the workflow in dry-run mode:

```bash
gh workflow run release.yml -f dry_run=true
```

## Production deploy

`.github/workflows/deploy.yml` deploys those images on demand, from `master`, with an approval on the `production` environment. The procedure is in [deploy-stack.md](deploy-stack.md).
