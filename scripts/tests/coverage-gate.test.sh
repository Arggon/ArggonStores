#!/usr/bin/env bash
set -uo pipefail
root="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
gate="$root/scripts/ci/check-coverage-gate.py"
tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT

pass=0; fail=0
check() {
  local name="$1" out="$2" rc="$3" erc="$4"; shift 4
  local ok=1
  if [ "$erc" = "nz" ]; then
    [ "$rc" -ne 0 ] || ok=0
  else
    [ "$rc" = "$erc" ] || ok=0
  fi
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

write_report() {
  local dir="$1" dom_cov="$2" dom_tot="$3" app_cov="$4" app_tot="$5" inf_cov="$6" inf_tot="$7"
  mkdir -p "$dir"
  python3 - "$dir/coverage.cobertura.xml" "$dom_cov" "$dom_tot" "$app_cov" "$app_tot" "$inf_cov" "$inf_tot" <<'PY'
import sys

out_path = sys.argv[1]
specs = [
    ("ArggonStores.Domain.Cart", "Cart.cs", int(sys.argv[2]), int(sys.argv[3])),
    ("ArggonStores.Application.CartService", "CartService.cs", int(sys.argv[4]), int(sys.argv[5])),
    ("ArggonStores.Infrastructure.Data.PosDbContext", "PosDbContext.cs", int(sys.argv[6]), int(sys.argv[7])),
]

classes = []
for cls_name, filename, cov, tot in specs:
    if tot <= 0:
        continue
    lines = []
    for i in range(1, tot + 1):
        hits = 1 if i <= cov else 0
        lines.append(f'<line number="{i}" hits="{hits}" />')
    classes.append(f'<class name="{cls_name}" filename="{filename}"><lines>{"".join(lines)}</lines></class>')

xml = (
    '<?xml version="1.0" encoding="utf-8"?>\n'
    '<coverage><packages><package name="api"><classes>'
    + "".join(classes)
    + '</classes></package></packages></coverage>\n'
)
open(out_path, "w", encoding="utf-8").write(xml)
PY
}

mkdir -p "$tmp/pass/api" "$tmp/pass/web"
write_report "$tmp/pass/api" 70 100 50 100 85 100
cat > "$tmp/pass/web/coverage.cobertura.xml" <<'XML'
<?xml version="1.0" encoding="utf-8"?>
<coverage><packages><package name="web"><classes>
  <class name="ArggonStores.Web.Pages.Cart" filename="Cart.razor"><lines><line number="1" hits="1" /></lines></class>
</classes></package></packages></coverage>
XML
summary_file="$tmp/summary.md"
out="$(GITHUB_STEP_SUMMARY="$summary_file" python3 "$gate" --results-dir "$tmp/pass" 2>&1)"; rc=$?
check "passes when all three assemblies meet floors" "$out" "$rc" 0 \
  'PASS: ArggonStores.Domain: 70.00% (70/100) minimum 70%' \
  'PASS: ArggonStores.Application: 50.00% (50/100) minimum 50%' \
  'PASS: ArggonStores.Infrastructure: 85.00% (85/100) minimum 85%' \
  '!FAIL' '!ERROR'
summary_out="$(cat "$summary_file")"
check "writes step summary table for all three assemblies" "$summary_out" 0 0 \
  '| ArggonStores.Domain | 70.00% (70/100) | 70% | PASS |' \
  '| ArggonStores.Application | 50.00% (50/100) | 50% | PASS |' \
  '| ArggonStores.Infrastructure | 85.00% (85/100) | 85% | PASS |'

write_report "$tmp/fail-infra/api" 80 100 60 100 84 100
out="$(python3 "$gate" --results-dir "$tmp/fail-infra" 2>&1)"; rc=$?
check "fails when Infrastructure drops below floor" "$out" "$rc" nz \
  'PASS: ArggonStores.Domain:' \
  'PASS: ArggonStores.Application:' \
  'FAIL: ArggonStores.Infrastructure: 84.00% (84/100) minimum 85%'

write_report "$tmp/missing-infra/api" 80 100 60 100 0 0
out="$(python3 "$gate" --results-dir "$tmp/missing-infra" 2>&1)"; rc=$?
check "fails when Infrastructure has no measured lines" "$out" "$rc" nz \
  'ERROR: no lines measured for ArggonStores.Infrastructure'

mkdir -p "$tmp/empty"
out="$(python3 "$gate" --results-dir "$tmp/empty" 2>&1)"; rc=$?
check "fails when no coverage reports exist" "$out" "$rc" nz \
  'ERROR: no coverage.cobertura.xml reports found'

ci_out="$(cat "$root/.github/workflows/ci.yml")"
check "ci workflow invokes check-coverage-gate.py" "$ci_out" 0 0 \
  'python3 scripts/ci/check-coverage-gate.py --results-dir'

echo "coverage-gate: $pass passed, $fail failed"
[ "$fail" = 0 ]
