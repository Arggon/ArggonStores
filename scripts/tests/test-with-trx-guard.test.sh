#!/usr/bin/env bash
set -uo pipefail

ROOT="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
GUARD="$ROOT/scripts/test-with-trx-guard.sh"
if [ ! -x "$GUARD" ]; then
  echo "test-with-trx-guard.test.sh: $GUARD is missing or not executable" >&2
  exit 1
fi

TMPROOT="$(mktemp -d "${TMPDIR:-/tmp}/trx-guard-test.XXXXXX")"
trap 'rm -rf -- "$TMPROOT"' EXIT
SHIM_DIR="$TMPROOT/bin"
mkdir -p "$SHIM_DIR"

cat >"$SHIM_DIR/dotnet" <<'SHIM'
#!/usr/bin/env bash
results_dir=""
while [ "$#" -gt 0 ]; do
  case "$1" in
    --results-directory)
      results_dir="$2"
      shift 2
      ;;
    *)
      shift
      ;;
  esac
done
if [ "${FAKE_NO_TRX:-0}" != "1" ]; then
  cp "$FAKE_TRX" "$results_dir/fake.trx"
fi
printf 'Passed!  - Failed:     0, Passed:    24, Skipped:     0, Total:    24\n'
exit "${FAKE_DOTNET_RC:-0}"
SHIM
chmod +x "$SHIM_DIR/dotnet"

cat >"$TMPROOT/truncated.trx" <<'TRX'
<?xml version="1.0" encoding="UTF-8"?>
<TestRun id="truncated" name="fake" xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
  <ResultSummary outcome="Failed">
    <Counters total="182" executed="24" passed="24" failed="0" error="0" timeout="0" aborted="0" passedButRunAborted="0" notExecuted="158" />
    <RunInfos>
      <RunInfo computerName="fake" outcome="Error" timestamp="2026-10-11T00:00:00.000Z">
        <Text>Aborting test run: test run timeout exceeded</Text>
      </RunInfo>
    </RunInfos>
  </ResultSummary>
</TestRun>
TRX

cat >"$TMPROOT/green.trx" <<'TRX'
<?xml version="1.0" encoding="UTF-8"?>
<TestRun id="green" name="fake" xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
  <Results>
    <UnitTestResult testName="ClampsWithoutAbortingCartLoad" outcome="Passed" />
  </Results>
  <ResultSummary outcome="Completed">
    <Counters total="24" executed="24" passed="24" failed="0" error="0" timeout="0" aborted="0" passedButRunAborted="0" notExecuted="0" />
  </ResultSummary>
</TestRun>
TRX

cat >"$TMPROOT/benign.trx" <<'TRX'
<?xml version="1.0" encoding="UTF-8"?>
<TestRun id="benign" name="fake" xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
  <ResultSummary outcome="Completed">
    <Counters total="0" executed="0" passed="0" failed="0" error="0" timeout="0" aborted="0" passedButRunAborted="0" notExecuted="0" />
    <RunInfos>
      <RunInfo computerName="fake" outcome="Warning" timestamp="2026-10-11T00:00:00.000Z">
        <Text>No test matches the given testcase filter Category!=E2E</Text>
      </RunInfo>
    </RunInfos>
  </ResultSummary>
</TestRun>
TRX

TOTAL=0
PASSED=0
FAILED_CASES=()

run_case() {
  local name="$1" fixture="$2" dotnet_rc="$3" expect="$4" expect_text="$5" no_trx="${6:-0}"
  local case_dir="$TMPROOT/cases/$name"
  mkdir -p "$case_dir"
  TOTAL=$((TOTAL + 1))

  local out rc problems=""
  out="$(FAKE_TRX="$fixture" FAKE_DOTNET_RC="$dotnet_rc" FAKE_NO_TRX="$no_trx" \
    PATH="$SHIM_DIR:$PATH" "$GUARD" --results-dir "$case_dir/results" --filter 'Category!=E2E' 2>&1)"
  rc=$?
  [ "$rc" -eq "$expect" ] || problems="exit $rc != expected $expect"
  if [ -n "$expect_text" ] && ! grep -Fq -- "$expect_text" <<<"$out"; then
    problems="$problems; missing output: $expect_text"
  fi

  local indented="  ${out//$'\n'/$'\n'  }"
  printf '\n=== %s (expect exit %s) ===\n%s\n' "$name" "$expect" "$indented"
  if [ -z "$problems" ]; then
    echo '  PASS'
    PASSED=$((PASSED + 1))
  else
    echo "  FAIL: $problems"
    FAILED_CASES+=("$name: $problems")
  fi
}

run_case truncated "$TMPROOT/truncated.trx" 0 1 'Aborting test run: test run timeout exceeded'
run_case green "$TMPROOT/green.trx" 0 0 'trx-guard: PASS'
run_case benign-runinfo "$TMPROOT/benign.trx" 0 0 'trx-guard: PASS'
run_case no-trx "$TMPROOT/green.trx" 0 1 'no TRX under' 1
run_case dotnet-failed "$TMPROOT/green.trx" 1 1 'dotnet test exited 1'

printf '\ntest-with-trx-guard.test.sh: %d cases, %d passed, %d failed\n' \
  "$TOTAL" "$PASSED" "$((${#FAILED_CASES[@]}))"
for failure in "${FAILED_CASES[@]}"; do
  printf '  FAILED %s\n' "$failure"
done
[ "$TOTAL" -gt 0 ] && [ "${#FAILED_CASES[@]}" -eq 0 ]
