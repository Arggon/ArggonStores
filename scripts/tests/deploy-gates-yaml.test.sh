#!/usr/bin/env bash
# Static check of the deploy stage wiring in azure-pipelines.yml (prod deploy strategy runbook):
# the read-only gates run before the deploy step (which applies the migrations bundle), and the
# migrationDryRun runtime parameter maps to DRY_RUN=1. Bash + grep only.
set -uo pipefail
ROOT="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
Y="$ROOT/azure-pipelines.yml"; fail=0; pass=0
ok() { pass=$((pass+1)); echo "ok   $1"; }; ko() { fail=$((fail+1)); echo "FAIL $1"; }
line() { grep -n -- "$1" "$Y" | head -n 1 | cut -d: -f1; }
stage="$(line '^  - stage: deploy')"; pm="$(line 'name: pendingMigrations')"; to="$(line 'name: tableOwners')"; dp="$(line 'name: deployProd')"
[ -n "$stage" ] && [ -n "$pm" ] && [ -n "$to" ] && [ -n "$dp" ] && ok "deploy stage has pendingMigrations, tableOwners and deployProd" || ko "steps present"
[ -n "$pm" ] && [ -n "$dp" ] && [ "$stage" -lt "$pm" ] && [ "$pm" -lt "$to" ] && [ "$to" -lt "$dp" ] && ok "gates run in the deploy stage before the apply step" || ko "order"
sed -n "${pm:-1},${to:-1}p" "$Y" | grep -q 'arguments: list' && ok "dry-run gate runs apply-migrations.sh list (read-only)" || ko "list arguments"
sed -n "${to:-1},${dp:-1}p" "$Y" | grep -q 'scripts/deploy/check-table-owners.sh' && ok "owner gate runs check-table-owners.sh" || ko "owner script"
sed -n "${pm:-1},${to:-1}p" "$Y" | grep -q 'EXPECTED_PENDING: \$(EXPECTED_PENDING)' && sed -n "${pm:-1},${to:-1}p" "$Y" | grep -q 'EXPECTED_LAST_APPLIED: \$(EXPECTED_LAST_APPLIED)' && ok "dry-run gate gets the expected pending list and last applied ID" || ko "expected list env"
for n in pendingMigrations tableOwners; do
  s="$(line "name: $n")"; sed -n "$s,$((s+12))p" "$Y" | grep -q 'continueOnError: true' && ko "$n must fail the deploy (no continueOnError)" || ok "$n fails the deploy on error"
done
grep -q -- '- name: migrationDryRun' "$Y" && grep -A2 -- '- name: migrationDryRun' "$Y" | grep -q . && grep -A3 -- '- name: migrationDryRun' "$Y" | grep -q 'type: boolean' && ok "migrationDryRun is a runtime boolean parameter" || ko "parameter"
grep -A4 -- '- name: migrationDryRun' "$Y" | grep -q 'default: false' && ok "migrationDryRun defaults to false" || ko "default"
grep -B0 -A1 "if eq(parameters.migrationDryRun, true)" "$Y" | grep -q "DRY_RUN: '1'" && ok "migrationDryRun=true sets DRY_RUN=1 for deploy-prod.sh" || ko "DRY_RUN mapping"
cond="$(sed -n "${stage:-1},$((${stage:-1}+12))p" "$Y" | grep -m1 '^    condition:')"
echo "$cond" | grep -q "eq(variables\['Build.Reason'\], 'Manual')" && echo "$cond" | grep -q "eq(variables\['Build.SourceBranch'\], 'refs/heads/master')" && ok "deploy stage runs only on a manual master run" || ko "deploy condition must require Build.Reason Manual on refs/heads/master"
echo "$cond" | grep -Eq "IndividualCI|BatchedCI|ne\(variables\['Build.Reason'\]|or\(" && ko "deploy condition must not accept IndividualCI/BatchedCI (no deploy on merge)" || ok "deploy condition does not accept IndividualCI/BatchedCI"
echo "deploy-gates-yaml check: $pass passed, $fail failed"
[ "$fail" = 0 ]
