# Release check SQL in scripts/db (provenance)

`grant-assertions.sql` is a **byte copy** of the release kit FINAL-KIT-SET-20261110-2135 file
`sql/grant-assertions.sql`. `release-postchecks.sql` was that kit copy (sha `51001fc6...`) through the
2026-11-12 release, and the 2026-11-13 next release re-derived it through change control: the
`dayB` P01 head became `20261114200851_AddOrderWithdrawalRequests` with **107** history rows
(prod head after the 4 migrations the 2026-11-12b deploy applied), and `dayC-w3t-verify` was retired.

The release-prechecks runner (`scripts/deploy/run-release-prechecks.sh`, the Azure DevOps
`releasePrechecks` job, `deploy-local.sh`, `lib/dayc-scan.sh` and the kits only they consumed:
`release-prechecks.sql`, `release-postchecks.sql` and everything under `dayc/`) were retired with
the Azure DevOps pipeline. The Compose stack deploys through `scripts/deploy/stack.sh` and the
remaining kits are provider-neutral SQL run through `stack.sh sql`, the backup restore check and
the DbScripts test suite.

| File | sha256 |
|---|---|
| `grant-assertions.sql` (frozen 2135) | `d55822f3edae352cb8ad72581d57c2d1c7d180c5985c078940ee93eb15e72d98` |
| `d3-owner-checks.sql` | `1cee92df57d1a789cc615c00a9fdda8dac69d8c45a4213e7f7043f74c03ffcd9` |

Each pinned file carries a `.sha256` file: exactly one GNU `sha256sum` line naming the file's own
path. `scripts/tests/release-check-pins.test.sh` asserts both pins and that the retired runner kits
stay retired.

Rules:

- **Never edit a pinned file in place.** Change it only through release change control: a PR with
  the re-derived content, the new `.sha256` pin and the updated literal in
  `release-check-pins.test.sh` in the same PR.
- Never add a comment inside the `.sql` or `.sha256` files: it changes the bytes (and the one-line
  pin rule).
- LF only (`.gitattributes` covers `scripts/db/*.sql` and `scripts/db/*.sha256`).
- `check-app-role.sql`, `d1-prechecks.sql`, `restore-verify.sql` and
  `verify-revoke-create-public.sql` are the provider-neutral audit and restore kits; the C#
  migration tests execute them against a scratch PostgreSQL and pin their behaviour.
