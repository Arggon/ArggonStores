# Release check SQL in scripts/db (provenance)

`grant-assertions.sql` is a **byte copy** of the release kit FINAL-KIT-SET-20261110-2135 file
`sql/grant-assertions.sql`. `release-postchecks.sql` was that kit copy (sha `51001fc6…`) through the
2026-11-12 release, but the **next release (2026-11-13) re-derived it through change control**: the
`dayB` P01 head is now `20261114200851_AddOrderWithdrawalRequests` with **107** history rows
(prod head after the 4 migrations the 2026-11-12b deploy applied), and `dayC-w3t-verify` is retired.
It is therefore **no longer** a frozen-2135 byte copy and needs Security's gated re-issue of
`PINNED_POST_SHA` + the `.sha256` content. The `releasePrechecksOnly` pipeline job runs these files
through `scripts/deploy/run-release-prechecks.sh`; the next release queues only `dayB-post`
(post-deploy) — the wave phases (`dayA`, `dayA-post`, `dayB`, `dayB-validate`) are the 2026-11-12
matrix and are not queued.

| File | sha256 |
|---|---|
| `release-postchecks.sql` (next release, re-derived 2026-11-17) | `ee2cfb5f1bff4040e2ce587136db15b1f5b13beb7446484d9aef32aa6f3adde9` |
| `grant-assertions.sql` (frozen 2135) | `d55822f3edae352cb8ad72581d57c2d1c7d180c5985c078940ee93eb15e72d98` |

Each file is pinned twice, and both pins are checked on a private temp copy before any Entra
token is fetched:

1. its `.sha256` file: exactly one GNU `sha256sum` line naming the file's own path;
2. the hard-coded `PINNED_POST_SHA` / `PINNED_GA_SHA` in `run-release-prechecks.sh`, so editing a
   `.sql` and its `.sha256` together still stops the run (exit 2).

Rules:

- **Never edit these files in place on the day.** Change them only through release change control:
  a PR with the re-derived pins, the release manifest, Security's gated ack, and the new
  `PINNED_*_SHA` values in the same PR. The 2026-11-13 next-release re-derivation of
  `release-postchecks.sql` (P01 head/rows) is that exception and is recorded in the PR/tracker.
- Never add a comment inside the `.sql` or `.sha256` files: it changes the bytes (and the one-line
  pin rule).
- LF only (`.gitattributes` covers `scripts/db/*.sql` and `scripts/db/*.sha256`).
- `scripts/tests/run-release-prechecks.test.sh` checks in CI that the repo copies' sha256 equals
  both pins.

## dayB-post / dayB-validate pinned files (PR-2)

The `releasePrechecksPhase` values `dayB-post` and `dayB-validate` also run pinned check files
through `scripts/deploy/run-release-prechecks.sh`. `dayC-w3t-verify` is **retired** (2026-11-13):
the #1036 bridge is dropped in production and its SQL + pin are archived under
`scripts/db/dayc/archive/w3t-verify-1036-2026-11-12.{sql,sha256}` (file sha `b4fe32da…`; the archived
files keep the original bytes and the `.sha256` line still names the pre-archive path). Each one has a `.sha256` file
and a hard-coded `PINNED_*_SHA` constant, both checked on the private 0700 copy before any token:

| File | sha256 | Phase |
|---|---|---|
| `dayc/check-app-role@3e4ad07a-strict-followup.sql` | `53960cd4…` | dayB-post |
| `dayc/validate-prechecks.sql` | `3b46b9b2…` | dayB-post, dayB-validate |
| `dayc/d3-owner-checks.dayB-post.shapes` / `.exact` | `61b8a3bc…` / `fefa7021…` | dayB-post |
| `dayc/rd8-catalog-preview.sql` (R-D8 / G-8, read-only SELECT, `public.`-qualified) | `b5185129…` | dayB-validate |

Three of these plus `deploy/lib/dayc-scan.sh` (`e65ac162…`) are **not** in the
FINAL-KIT-SET-20261110-2135 kit; the release-commit kit manifest refresh must list them too. The
`dayc/` files are LF via `.gitattributes`. `scripts/tests/release-check-pins.test.sh` asserts the
hard-coded constants literally, so any re-pin is a visible test edit plus a new gate.
