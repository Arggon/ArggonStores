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
