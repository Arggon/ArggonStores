# Release check SQL in scripts/db (provenance)

`release-postchecks.sql` and `grant-assertions.sql` are **byte copies** of the release kit
FINAL-KIT-SET-20261110-2135 files `sql/release-postchecks.sql` and `sql/grant-assertions.sql`.
The `releasePrechecksOnly` pipeline job runs them in phase `dayA-post` (after W2, before W3)
through `scripts/deploy/run-release-prechecks.sh`.

| File | sha256 |
|---|---|
| `release-postchecks.sql` | `51001fc624c8ead0d17a6161656b41c0fd049f011022b786f84318131b7bd880` |
| `grant-assertions.sql` | `698430610062300fa2684a147323aff7128f5789583bed44130f87d3ec0d2b44` |

Each file is pinned twice, and both pins are checked on a private temp copy before any Entra
token is fetched:

1. its `.sha256` file: exactly one GNU `sha256sum` line naming the file's own path;
2. the hard-coded `PINNED_POST_SHA` / `PINNED_GA_SHA` in `run-release-prechecks.sh`, so editing a
   `.sql` and its `.sha256` together still stops the run (exit 2).

Rules:

- **Never edit these files in place.** Change them only with the kit: kit regen, a new kit
  manifest, Security's ack, and the new `PINNED_*_SHA` values in the same PR.
- Never add a comment inside the `.sql` or `.sha256` files: it changes the bytes (breaking the
  2135 equality) or the one-line pin rule.
- LF only (`.gitattributes` covers `scripts/db/*.sql` and `scripts/db/*.sha256`).
- `scripts/tests/run-release-prechecks.test.sh` checks in CI that the repo copies' sha256 equals
  both pins.

## dayB-post / dayC-w3t-verify / dayB-validate pinned files (PR-2)

The `releasePrechecksPhase` values `dayB-post`, `dayC-w3t-verify` and `dayB-validate` also run
pinned check files through `scripts/deploy/run-release-prechecks.sh`. Each one has a `.sha256` file
and a hard-coded `PINNED_*_SHA` constant, both checked on the private 0700 copy before any token:

| File | sha256 | Phase |
|---|---|---|
| `dayc/check-app-role@3e4ad07a-strict-followup.sql` | `fa3c6c86…` | dayB-post |
| `dayc/w3t-verify-1036.sql` | `76e2075b…` | dayC-w3t-verify |
| `dayc/validate-prechecks.sql` | `d63c482a…` | dayC-w3t-verify, dayB-validate |
| `dayc/d3-owner-checks.dayB-post.shapes` / `.exact` | `61b8a3bc…` / `fefa7021…` | dayB-post |
| `dayc/rd8-catalog-preview.sql` (R-D8 / G-8, read-only SELECT, `public.`-qualified) | `ef935ff1…` | dayB-validate |

Four of these plus `deploy/lib/dayc-scan.sh` (`25b01237…`) are **not** in the
FINAL-KIT-SET-20261110-2135 kit; the release-commit kit manifest refresh must list them too. The
`dayc/` files are LF via `.gitattributes`. `scripts/tests/release-check-pins.test.sh` asserts the
hard-coded constants literally, so any re-pin is a visible test edit plus a new gate.
