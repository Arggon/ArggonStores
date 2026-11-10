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
# #1280 zero-percent API rollout (Architect H1/H2): queue-time parameters, default off, mapped on deployProd.
CR=$'\r'
grep -A6 -E -- "- name: apiRevisionRollout$CR?\$" "$Y" | grep -q 'type: string' && grep -A6 -E -- "- name: apiRevisionRollout$CR?\$" "$Y" | grep -Eq "default: 'off'$CR?\$" && ok "apiRevisionRollout is a string runtime parameter, default off" || ko "apiRevisionRollout parameter/default"
grep -A8 -E -- "- name: apiRevisionRollout$CR?\$" "$Y" | grep -Eq "^      - 'labeled'$CR?\$" && [ "$(grep -A8 -E -- "- name: apiRevisionRollout$CR?\$" "$Y" | grep -cE "^      - '")" = 2 ] && ok "apiRevisionRollout is a closed set (off, labeled)" || ko "apiRevisionRollout values"
grep -A4 -E -- "- name: apiTrafficShift$CR?\$" "$Y" | grep -q 'type: boolean' && grep -A4 -E -- "- name: apiTrafficShift$CR?\$" "$Y" | grep -Eq "default: false$CR?\$" && ok "apiTrafficShift is a boolean runtime parameter, default false" || ko "apiTrafficShift parameter/default"
dpb="$(sed -n "${dp:-1},\$p" "$Y" | sed -n '1,/^ *- \(task\|bash\|stage\|job\):/p')"
grep -q "API_REVISION_ROLLOUT: '\${{ parameters.apiRevisionRollout }}'" <<<"$dpb" && grep -q "API_TRAFFIC_SHIFT: '\${{ parameters.apiTrafficShift }}'" <<<"$dpb" && ok "deployProd maps API_REVISION_ROLLOUT / API_TRAFFIC_SHIFT from the parameters (quoted)" || ko "deployProd rollout env mapping"
grep -q 'API_REVISION_ROLLOUT: \$(API_REVISION_ROLLOUT)' "$Y" && ko "API_REVISION_ROLLOUT must not come from the variable group" || ok "API_REVISION_ROLLOUT never mapped from a (sticky) variable"
# Release prep: migrateOnly / migrationTarget / migrationCommandTimeout.
for n in migrateOnly:boolean:false migrationTarget:string:latest migrationCommandTimeout:string:default; do
  IFS=: read -r pn pt pd <<<"$n"
  # The CI checkout is CRLF (.gitattributes eol=crlf): allow an optional CR before end of line.
  grep -A4 -E -- "- name: $pn$CR?\$" "$Y" | grep -q "type: $pt" && grep -A4 -E -- "- name: $pn$CR?\$" "$Y" | grep -Eq "default: $pd$CR?\$" && ok "$pn is a $pt runtime parameter, default $pd" || ko "$pn parameter/default"
done
mo="$(line 'name: migrateOnlyApply')"; rp="$(line 'name: runParameters')"
[ -n "$mo" ] && [ -n "$rp" ] && [ "$rp" -lt "$pm" ] && [ "$to" -lt "$mo" ] && [ "$mo" -lt "$dp" ] && ok "order: run-parameter check < gates < migrateOnly apply < deployProd" || ko "release-prep step order"
sed -n "$((rp-2)),$((rp-1))p" "$Y" | grep -q "if or(eq(parameters.migrateOnly, true), ne(parameters.migrationTarget, 'latest'), ne(parameters.migrationCommandTimeout, 'default'))" && ok "run-parameter check is inserted only when a value differs from its default" || ko "run-parameter check insertion"
sed -n "$((mo-2)),$((mo-1))p" "$Y" | grep -q 'if eq(parameters.migrateOnly, true)' && ok "migrateOnly apply step is inserted only when migrateOnly=true" || ko "migrateOnly apply insertion"
blk="$(sed -n "${mo:-1},$((${dp:-1}-1))p" "$Y")"
grep -q 'apply-migrations.sh apply' <<<"$blk" && grep -q 'apply-migrations.sh verify' <<<"$blk" && ok "migrateOnly apply step applies then verifies" || ko "migrateOnly apply/verify"
grep -qE 'aspire|deploy-prod\.sh' <<<"$blk" && ko "migrateOnly step must not run aspire deploy / deploy-prod.sh" || ok "migrateOnly step never runs aspire deploy"
grep -q "MIGRATION_TARGET: '\${{ parameters.migrationTarget }}'" <<<"$blk" && ok "migrationTarget reaches the step only through env" || ko "migrationTarget env"
sed -n "${pm:-1},${to:-1}p" "$Y" | grep -q "MIGRATION_TARGET: '\${{ parameters.migrationTarget }}'" && ok "pending-list gate gets the target (wave gate, #1278 H2)" || ko "pending-list gate target env"
# #1278 H1: string parameters inserted into env are quoted scalars.
grep -nE ': *\$\{\{ *parameters\.(migrationTarget|migrationCommandTimeout) *\}\}' "$Y" | grep -q . && ko "unquoted migrationTarget/migrationCommandTimeout insertion in env" || ok "migrationTarget/migrationCommandTimeout env insertions are quoted"
# No parameter value may be interpolated into a script body (inlineScript / bash) anywhere.
awk '/inlineScript: \||- bash: \|/{s=1; i=match($0,/[^ ]/); next} s && match($0,/[^ ]/) && RSTART<=i {s=0} s' "$Y" | grep -qE '\$\{\{ *parameters\.(migrationTarget|migrationCommandTimeout)' && ko "parameter interpolated into a script" || ok "no release-prep parameter is interpolated into a script body"
grep -qE -- '- bash: .*\$\{\{ *parameters\.' "$Y" && ko "parameter in a one-line bash step" || ok "no parameter in a one-line bash step"
sed -n "${dp:-1},$((${dp:-1}+6))p" "$Y" | grep -A1 'if eq(parameters.migrateOnly, true)' | grep -q 'condition: false' && ok "deployProd (aspire deploy) is skipped when migrateOnly=true" || ko "deployProd skip"
[ "$(grep -c 'deploy-prod.sh' <(grep -v '^ *#' "$Y"))" = 1 ] && ok "deploy-prod.sh runs only in deployProd" || ko "deploy-prod.sh referenced outside deployProd"
for s in "$mo" "$dp"; do
  sed -n "$s,\$p" "$Y" | grep -m1 -A1 "if eq(parameters.migrationCommandTimeout, 'default')" | grep -q 'MIGRATION_COMMAND_TIMEOUT: $(DEPLOY_MIGRATION_COMMAND_TIMEOUT)' && ok "default timeout keeps DEPLOY_MIGRATION_COMMAND_TIMEOUT (line $s)" || ko "default timeout mapping (line $s)"
done
echo "deploy-gates-yaml check: $pass passed, $fail failed"
[ "$fail" = 0 ]
