# Archived release-check files (retired phases)

Retired through change control with the release-safe record kept in-tree. Nothing here is run by
`scripts/deploy/run-release-prechecks.sh`, the pipeline, or any test; the files are kept so the
retired check's bytes and pin stay auditable.

## `w3t-verify-1036-2026-11-12.{sql,sha256}` — `dayC-w3t-verify` phase, RETIRED 2026-11-13

- Original live path: `scripts/db/dayc/w3t-verify-1036.sql` (repo file sha256
  `76e2075b31d86507e6d0ebcd25a4a8e77b676f7f69549adaf8004d41aec9656c`, unchanged by the archive
  moves; the `.sha256` file is kept byte-identical, so its path field still names the pre-archive
  path — it is a historical record, never checked with `sha256sum -c` from this directory).
- **Why the date suffix:** a plain `git mv` to `archive/w3t-verify-1036.sql` left an already-checked-out
  CI workspace with the old CRLF bytes (the pre-fix `.gitattributes` smudged `archive/*` to CRLF; an
  attribute-only change does not rewrite an already-checked-out file, and git saw the CRLF copy as
  clean). Renaming to **new** paths (`w3t-verify-1036-2026-11-12.sql/.sha256`) forces every checkout,
  including an incremental workspace, to materialize the files fresh under the LF rule
  (`scripts/db/dayc/archive/* text eol=lf`), so the pinned LF sha256 always holds.
- Why retired: the phase asserted the #1036 bridge **present** (W01 history head
  `20261103180000_AddPaymentTransactionStoreIdFillTrigger1036`, W02 trigger, W03 function with a
  pinned body md5, W04 `"StoreId"` NULLable) plus `W3T_P01_LINE` (rows=68) and exactly 13 NOTICEs.
  The forward-only drop `20261111220000_DropPaymentTransactionStoreIdFillTrigger1036` shipped in the
  2026-11-12b release (PR #1344) and is applied to production, so every post-drop release would
  NO-GO deterministically if the phase ran.
- Replaced by: nothing. No remaining release phase may assert the bridge present. The pipeline
  phase matrix, `scripts/deploy/run-release-prechecks.sh`, `scripts/deploy/check-run-parameters.sh`,
  `azure-pipelines.yml`, the runbook and the hermetic tests all no longer carry `dayC-w3t-verify`.
- The removal (phase + pins) is a Security-gated change: the retired wrapper constants
  (`PINNED_W3T_*`, `W3T_*_LINE`) are gone, and Security's gated review of this release's pin set
  covers the new `PINNED_POST_SHA` (re-derived P01 head/rows) and this retirement.
