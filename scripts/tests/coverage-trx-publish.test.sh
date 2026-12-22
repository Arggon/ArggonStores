#!/usr/bin/env bash
set -uo pipefail
root="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
trx="$tmp/trx"
coverage="$trx/_omarchy_2026-11-24_02_03_22/In/omarchy/coverage.cobertura.xml"
mkdir -p "$(dirname "$coverage")"

cat > "$trx/api.trx" <<'XML'
<?xml version="1.0" encoding="utf-8"?>
<TestRun id="bbf08307-072b-43d7-81f7-2839c970e8f3" name="@omarchy 2026-11-24 02:03:22" xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
  <Times creation="2026-11-24T02:03:22.4370880-03:00" />
  <TestSettings name="default" id="bf696072-b634-4f42-89d5-f5b4ae694ec3">
    <Deployment runDeploymentRoot="_omarchy_2026-11-24_02_03_22" />
  </TestSettings>
  <Results>
    <UnitTestResult executionId="c1a14de4-b279-4db6-8309-c67149b528d4" testName="ApiTest.Passes" outcome="Passed" />
  </Results>
  <ResultSummary outcome="Completed">
    <Counters total="1" executed="1" passed="1" failed="0" />
    <CollectorDataEntries>
      <Collector agentName="omarchy" uri="datacollector://microsoft/CoverletCodeCoverage/1.0" collectorDisplayName="XPlat code coverage">
        <UriAttachments>
          <UriAttachment>
            <A href="omarchy/coverage.cobertura.xml"></A>
          </UriAttachment>
        </UriAttachments>
      </Collector>
    </CollectorDataEntries>
  </ResultSummary>
</TestRun>
XML

cat > "$trx/e2e.trx" <<'XML'
<?xml version="1.0" encoding="utf-8"?>
<TestRun id="9d1ec4d8-0c13-4a8a-9ad7-78fd85c8b7d1" name="@omarchy 2026-11-24 02:05:00" xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
  <Times creation="2026-11-24T02:05:00.0000000-03:00" />
  <Results>
    <UnitTestResult executionId="e1a14de4-b279-4db6-8309-c67149b528d4" testName="E2ETest.Passes" outcome="Passed" />
  </Results>
  <ResultSummary outcome="Completed">
    <Counters total="1" executed="1" passed="1" failed="0" />
  </ResultSummary>
</TestRun>
XML

cat > "$coverage" <<'XML'
<?xml version="1.0" encoding="utf-8"?>
<coverage line-rate="1" branch-rate="1" version="1" timestamp="1">
  <packages>
    <package name="ArggonStores.Domain" line-rate="1" branch-rate="1">
      <classes>
        <class name="ArggonStores.Domain.Cart" filename="Cart.cs" line-rate="1" branch-rate="1">
          <lines><line number="1" hits="1" /></lines>
        </class>
      </classes>
    </package>
  </packages>
</coverage>
XML

pass=0; fail=0
check() {
  local name="$1" out="$2" rc="$3" erc="$4"; shift 4
  local ok=1
  [ "$rc" = "$erc" ] || ok=0
  for pat in "$@"; do
    if [ "${pat#!}" != "$pat" ]; then
      grep -qF -- "${pat#!}" <<<"$out" && ok=0
    else
      grep -qF -- "$pat" <<<"$out" || ok=0
    fi
  done
  if [ "$ok" = 1 ]; then pass=$((pass+1)); echo "PASS $name"
  else fail=$((fail+1)); echo "FAIL $name (rc=$rc)"; sed 's/^/    /' <<<"$out"; fi
}
check_file() {
  local name="$1" file="$2"; shift 2
  local out=""
  for pat in "$@"; do
    if [ "${pat#!}" != "$pat" ]; then
      grep -qF -- "${pat#!}" "$file" && out+="unexpected: ${pat#!}"$'\n'
    else
      grep -qF -- "$pat" "$file" || out+="missing: $pat"$'\n'
    fi
  done
  if [ -z "$out" ]; then pass=$((pass+1)); echo "PASS $name"
  else fail=$((fail+1)); echo "FAIL $name"; printf '%s' "$out" | sed 's/^/    /'; fi
}

before_e2e="$(sha256sum "$trx/e2e.trx" | cut -d' ' -f1)"
out="$("$root/scripts/ci/trim-missing-trx-attachments.sh" "$trx" 2>&1)"; rc=$?
check "co-located coverage stays attached with no publisher warnings" "$out" "$rc" 0 \
  'trx attachments: api.trx attached=1 skipped=0' 'trx attachments: e2e.trx attached=0 skipped=0' \
  '!Unable to archive' '!Skipping attachment'
check_file "relative attachment and result survive the pass" "$trx/api.trx" \
  'href="omarchy/coverage.cobertura.xml"' 'testName="ApiTest.Passes"' 'CollectorDataEntries'
after_e2e="$(sha256sum "$trx/e2e.trx" | cut -d' ' -f1)"
if [ "$before_e2e" = "$after_e2e" ]; then pass=$((pass+1)); echo "PASS E2E TRX byte-identical"
else fail=$((fail+1)); echo "FAIL E2E TRX byte-identical"; fi

rm -f "$coverage"
out="$("$root/scripts/ci/trim-missing-trx-attachments.sh" "$trx" 2>&1)"; rc=$?
check "missing coverage is skipped without a publisher warning" "$out" "$rc" 0 \
  'trx attachments: api.trx attached=0 skipped=1' '!Unable to archive' '!Skipping attachment'
check_file "missing attachment entry is dropped, results remain" "$trx/api.trx" \
  'testName="ApiTest.Passes"' '!CollectorDataEntries' '!coverage.cobertura.xml'

python3 - "$root/.github/workflows/ci.yml" > "$tmp/test-step.sh" <<'PY'
import sys
lines = open(sys.argv[1], encoding="utf-8").read().splitlines()
end = lines.index("      - name: Drop absent TRX coverage attachments")
start = max(i for i in range(end) if lines[i] == "        run: |")
print("\n".join(l[10:] for l in lines[start + 1:end] if l.startswith("          ")))
PY
count="$(grep -cF -- '--results-directory "$RESULTS_DIR"' "$tmp/test-step.sh" || true)"
check "both Api and Web test runs share the TRX results directory" "$count" 0 0 "2"
check_file "workflow drops absent attachments before publish" "$root/.github/workflows/ci.yml" \
  'scripts/ci/trim-missing-trx-attachments.sh' \
  'name: Drop absent TRX coverage attachments' \
  'COVERAGE_RESULTS_DIR: ${{ runner.temp }}/trx'
check_file "runbook documents expected coverage files" "$root/docs/runbooks/ci-github-actions.md" \
  'coverage.cobertura.xml' 'trim-missing-trx-attachments.sh' 'E2E'

mkdir -p "$tmp/cov-results/api-guid" "$tmp/cov-results/web-guid" "$tmp/gate-run"
cat > "$tmp/cov-results/api-guid/coverage.cobertura.xml" <<'XML'
<?xml version="1.0" encoding="utf-8"?>
<coverage>
  <packages>
    <package name="api">
      <classes>
        <class name="ArggonStores.Domain.Cart" filename="Cart.cs"><lines><line number="1" hits="1" /></lines></class>
        <class name="ArggonStores.Application.CartService" filename="CartService.cs"><lines><line number="1" hits="1" /></lines></class>
        <class name="ArggonStores.Infrastructure.Data.PosDbContext" filename="PosDbContext.cs"><lines><line number="1" hits="1" /></lines></class>
      </classes>
    </package>
  </packages>
</coverage>
XML
cat > "$tmp/cov-results/web-guid/coverage.cobertura.xml" <<'XML'
<?xml version="1.0" encoding="utf-8"?>
<coverage>
  <packages>
    <package name="web">
      <classes>
        <class name="ArggonStores.Web.Pages.Cart" filename="Cart.razor"><lines><line number="1" hits="1" /></lines></class>
      </classes>
    </package>
  </packages>
</coverage>
XML
python3 - "$root/.github/workflows/ci.yml" > "$tmp/gate.sh" <<'PY'
import sys
lines = open(sys.argv[1], encoding="utf-8").read().splitlines()
name = lines.index("      - name: Enforce coverage gate")
start = next(i for i in range(name, len(lines)) if lines[i] == "        run: |")
body = []
for l in lines[start + 1:]:
    if not l.startswith("          ") and l.strip():
        break
    body.append(l[10:] if l.strip() else "")
print("\n".join(body))
PY
(cd "$root" && COVERAGE_RESULTS_DIR="$tmp/cov-results" bash "$tmp/gate.sh") > "$tmp/gate.log" 2>&1; gate_rc=$?
check "gate still sees both Api and Web reports from the TRX results root" "$(cat "$tmp/gate.log")" "$gate_rc" 0 \
  'PASS: ArggonStores.Domain:' 'PASS: ArggonStores.Application:' 'PASS: ArggonStores.Infrastructure:' '!ERROR'

echo "coverage-trx-publish: $pass passed, $fail failed"
[ "$fail" = 0 ]
