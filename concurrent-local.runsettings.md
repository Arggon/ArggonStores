# Concurrent-local runsettings and the TRX guard

`concurrent-local.runsettings` bounds a stalled local test run: blame aborts after five minutes of inactivity and `TestSessionTimeout` is the ten-minute backstop. Those bounds are opt-in and only meant for several `dotnet test` runs at once on one machine.

The backstop has a masking failure. With roughly 172 to 182 tests left unscheduled, the console can still print `Passed! - Failed: 0, Passed: N` and `dotnet test` can still exit 0. The TRX is the trustworthy artifact: `ResultSummary/@outcome` is `Failed`, `RunInfos/RunInfo/Text` contains `Aborting test run: test run timeout exceeded`, and `Counters` records fewer `executed` than `total`. A green console line is not evidence for a concurrent-local run.

Use the wrapper instead of bare `dotnet test` for these runs:

```
scripts/test-with-trx-guard.sh --settings concurrent-local.runsettings --filter "Category!=E2E"
```

It forces a TRX logger into a fresh `TestResults/trx-guard-<timestamp>` directory (override with `--results-dir DIR`) and forwards the remaining arguments to `dotnet test`. Every TRX under that directory is read through `ResultSummary` only. The command exits non-zero if any of these hold:

- a `RunInfos/RunInfo/Text` contains "aborting" (case-insensitive);
- `ResultSummary/@outcome` is not `Completed` (which also catches failed tests);
- `Counters.executed` is below `Counters.total`, or any truncation/abort counter (`error`, `timeout`, `aborted`, `passedButRunAborted`, `notExecuted`) is non-zero;
- `dotnet test` exits non-zero, no TRX exists, or a TRX cannot be parsed.

Benign `RunInfo` warnings and test names containing "Aborting" do not trip the guard: only the `ResultSummary/RunInfos` text is scanned. The wrapper leaves the TRX files in place for a hang dump or sequence analysis.

Behaviour cases live in `scripts/tests/test-with-trx-guard.test.sh`; run it with `bash scripts/tests/test-with-trx-guard.test.sh`. It uses a fake `dotnet` that prints a green console line and emits either a truncated TRX or a green TRX, so the exit code is proven against the artifact rather than the console.
