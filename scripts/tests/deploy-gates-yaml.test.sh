#!/usr/bin/env bash
set -uo pipefail

ROOT="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
fail=0; pass=0
ok() { pass=$((pass+1)); echo "ok   $1"; }
ko() { fail=$((fail+1)); echo "FAIL $1"; }

gate_pat='merchantagreement__(selfsignupenabled|published)[[:space:]]*[:=]|merchantagreement:(selfsignupenabled|published)[[:space:]]*[:=]'
gate_files=("$ROOT"/scripts/deploy/*.sh)
deploy_scripts=0
for _f in "${gate_files[@]}"; do
  [ -f "$_f" ] && deploy_scripts=$((deploy_scripts + 1))
done
[ "$deploy_scripts" -ge 4 ] && ok "the scan covers the $deploy_scripts scripts/deploy scripts" || ko "scripts/deploy has fewer than 4 scripts to scan"
while IFS= read -r -d '' _f; do
  gate_files+=("$_f")
done < <(find "$ROOT/.github/workflows" "$ROOT/aspire" "$ROOT/infra" -type f ! -path '*/bin/*' ! -path '*/obj/*' -print0 2>/dev/null)
grep -q 'DistributedApplication.CreateBuilder' "$ROOT/aspire/ArggonStores.AppHost/Program.cs" \
  && ok "the scan covers the AppHost" || ko "the AppHost is missing from the scan"
find "$ROOT/.github/workflows" -name '*.yml' | grep -q . && ok "the scan covers .github/workflows" || ko "no workflow to scan"
find "$ROOT/infra" -type f | grep -q . && ok "the scan covers infra/" || ko "infra/ has no files to scan"
[ -e "$ROOT/azure-pipelines.yml" ] && ko "azure-pipelines.yml is back" || ok "azure-pipelines.yml stays retired"

gate_assign=0
for _f in "${gate_files[@]}"; do
  [ -f "$_f" ] || continue
  if grep -vE '^[[:space:]]*(#|//)' "$_f" | grep -qiE "$gate_pat"; then
    echo "FAIL ${_f#"$ROOT"/} assigns MerchantAgreement__SelfSignupEnabled or MerchantAgreement__Published (any case)"
    gate_assign=1
  fi
done
[ "$gate_assign" = 0 ] && ok "no scripts/deploy/*.sh, workflow, AppHost or infra file sets or toggles MerchantAgreement__SelfSignupEnabled or MerchantAgreement__Published (any letter case, Security #1299 P2-2 / #1305; Reviewer I4)" \
  || ko "deploy scripts, workflows, the AppHost and infra must not set or toggle MerchantAgreement__SelfSignupEnabled or MerchantAgreement__Published in any letter case (Security #1299 P2-2 / #1305)"

echo "deploy-gates-yaml check: $pass passed, $fail failed"
[ "$fail" = 0 ]
