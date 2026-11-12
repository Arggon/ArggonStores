#!/usr/bin/env bash
# Static check of the deploy stage wiring in azure-pipelines.yml (prod deploy strategy runbook):
# the read-only gates run before the deploy step (which applies the migrations bundle), and the
# migrationDryRun runtime parameter maps to DRY_RUN=1. Bash + grep only.
set -uo pipefail
# ADO runs any "##vso[" or "##[" it sees on a step's stdout/stderr as a logging command (build
# 1533 executed a raw ##vso[task.complete] from a test name). So this suite runs itself as a
# child with all output captured, prints that output neutralized (##vso -> #\#vso, ##[ -> #\#[,
# any case), and fails (meta-test) if the raw output had any ##vso[ or ##[ at all. Tests still
# feed the real "##vso[" strings to the code under test; only what the harness prints changes.
if [ -z "${ADO_SAFE_HARNESS_CHILD:-}" ]; then
  _ado_f=(); [[ $- == *e* ]] && _ado_f+=(-e); [ -o pipefail ] && _ado_f+=(-o pipefail)
  _ado_cap="$(mktemp)"
  ADO_SAFE_HARNESS_CHILD=1 bash "${_ado_f[@]}" "${BASH_SOURCE[0]}" "$@" > "$_ado_cap" 2>&1 && _ado_rc=0 || _ado_rc=$?
  sed -e 's/##vso/#\\#vso/Ig' -e 's/##\[/#\\#[/g' "$_ado_cap"
  if grep -qiE '##vso\[|##\[' "$_ado_cap"; then
    echo "FAIL meta: this suite printed a raw ADO logging command prefix (shown neutralized above)"; _ado_rc=1
  else
    echo "ok   meta: no raw ##vso[ or ##[ in this suite's output" | sed -e 's/##vso/#\\#vso/g' -e 's/##\[/#\\#[/g'
  fi
  rm -f "$_ado_cap"; exit "$_ado_rc"
fi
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
ar="$(grep -A9 -E -- "- name: apiRevisionRollout$CR?\$" "$Y" | sed -n '/values:/,/- name:/p')"
grep -Eq "^      - 'labeled'$CR?\$" <<<"$ar" && grep -Eq "^      - 'cutover'$CR?\$" <<<"$ar" && grep -Eq "^      - 'off'$CR?\$" <<<"$ar" && [ "$(grep -cE "^      - " <<<"$ar")" = 3 ] && ok "apiRevisionRollout is a closed set (off, labeled, cutover)" || ko "apiRevisionRollout values"
# #1280 S7: the cutover takes no free-text input (no revision/commit parameters at all).
grep -qE -- "- name: api(Cutover|Held|New|Prev)(Revision|New|Prev|Commit)?$CR?\$" "$Y" && ko "no free-text cutover revision/commit parameter" || ok "cutover has no free-text revision/commit parameter"
grep -A4 -E -- "- name: apiTrafficShift$CR?\$" "$Y" | grep -q 'type: boolean' && grep -A4 -E -- "- name: apiTrafficShift$CR?\$" "$Y" | grep -Eq "default: false$CR?\$" && ok "apiTrafficShift is a boolean runtime parameter, default false" || ko "apiTrafficShift parameter/default"
dpb="$(sed -n "${dp:-1},\$p" "$Y" | sed -n '1,/^ *- \(task\|bash\|stage\|job\):/p')"
grep -q "API_REVISION_ROLLOUT: '\${{ parameters.apiRevisionRollout }}'" <<<"$dpb" && grep -q "API_TRAFFIC_SHIFT: '\${{ parameters.apiTrafficShift }}'" <<<"$dpb" && ok "deployProd maps API_REVISION_ROLLOUT / API_TRAFFIC_SHIFT from the parameters (quoted)" || ko "deployProd rollout env mapping"
grep -q 'API_REVISION_ROLLOUT: \$(API_REVISION_ROLLOUT)' "$Y" && ko "API_REVISION_ROLLOUT must not come from the variable group" || ok "API_REVISION_ROLLOUT never mapped from a (sticky) variable"
# #1280 S2: bake window + security-fix opt-in. Closed set / boolean, quoted, deployProd only, never a variable.
grep -A12 -E -- "- name: apiPrevBakeMinutes$CR?\$" "$Y" | grep -q 'type: string' && grep -A12 -E -- "- name: apiPrevBakeMinutes$CR?\$" "$Y" | grep -Eq "default: '10'$CR?\$" && ok "apiPrevBakeMinutes is a string runtime parameter, default 10" || ko "apiPrevBakeMinutes parameter/default"
[ "$(grep -A12 -E -- "- name: apiPrevBakeMinutes$CR?\$" "$Y" | sed -n '/values:/,/- name:/p' | grep -cE "^      - '(0|5|10|15)'$CR?\$")" = 4 ] && [ "$(grep -A12 -E -- "- name: apiPrevBakeMinutes$CR?\$" "$Y" | sed -n '/values:/,/- name:/p' | grep -cE "^      - ")" = 4 ] && ok "apiPrevBakeMinutes is a closed set (0, 5, 10, 15)" || ko "apiPrevBakeMinutes values"
grep -A4 -E -- "- name: apiSecurityFix$CR?\$" "$Y" | grep -q 'type: boolean' && grep -A4 -E -- "- name: apiSecurityFix$CR?\$" "$Y" | grep -Eq "default: false$CR?\$" && ok "apiSecurityFix is a boolean runtime parameter, default false" || ko "apiSecurityFix parameter/default"
grep -q "API_PREV_BAKE_MINUTES: '\${{ parameters.apiPrevBakeMinutes }}'" <<<"$dpb" && grep -q "API_SECURITY_FIX: '\${{ parameters.apiSecurityFix }}'" <<<"$dpb" && ok "deployProd maps API_PREV_BAKE_MINUTES / API_SECURITY_FIX from the parameters (quoted)" || ko "deployProd bake/security env mapping"
for v in API_REVISION_ROLLOUT API_TRAFFIC_SHIFT API_PREV_BAKE_MINUTES API_SECURITY_FIX; do
  c="$(grep -cE "^ *$v:" "$Y")"; grep -qE "^ *$v:" <<<"$dpb" && [ "$c" = 2 ] && ok "$v is mapped on deployProd and the releasePrechecks validator only" || ko "$v mapped outside deployProd (or not at all)"
  grep -qE "^ *$v: *\\\$\(" "$Y" && ko "$v must not come from the variable group" || ok "$v never mapped from a (sticky) variable"
done
grep -nE ': *\$\{\{ *parameters\.(apiRevisionRollout|apiTrafficShift|apiPrevBakeMinutes|apiSecurityFix) *\}\}' "$Y" | grep -q . && ko "unquoted API rollout parameter insertion" || ok "API rollout parameter insertions are quoted"
awk '/inlineScript: \||- bash: \|/{s=1; i=match($0,/[^ ]/); next} s && match($0,/[^ ]/) && RSTART<=i {s=0} s' "$Y" | grep -qE '\$\{\{ *parameters\.api' && ko "API rollout parameter interpolated into a script" || ok "no API rollout parameter is interpolated into a script body"
# #1280 S6: migrateOnly + any rollout parameter -> a fixed-text warning step (no parameter value in it).
mw="$(line 'name: migrateOnlyRolloutWarning')"
[ -n "$mw" ] && sed -n "$((mw-2)),$((mw-1))p" "$Y" | grep -q "if and(eq(parameters.migrateOnly, true), or(ne(parameters.apiRevisionRollout, 'off'), eq(parameters.apiTrafficShift, true), ne(parameters.apiPrevBakeMinutes, '10'), eq(parameters.apiSecurityFix, true)))" && ok "migrateOnly + rollout parameters inserts the warning step" || ko "migrateOnly rollout warning insertion"
[ -n "$mw" ] && sed -n "$((mw-1))p" "$Y" | grep -q 'task.logissue type=warning\]migrateOnly=true ignores apiRevisionRollout' && ! sed -n "$((mw-1))p" "$Y" | grep -q '\${{' && ok "migrateOnly rollout warning is fixed text" || ko "migrateOnly rollout warning text"
[ -n "$mw" ] && [ "$mw" -lt "$dp" ] && ok "migrateOnly rollout warning runs before deployProd" || ko "migrateOnly rollout warning order"
# Architect (#1280): a hold (labeled, no shift) publishes no SPA. The SWA publish lives only in
# publish-spa.sh, which deploy-prod.sh runs only after the hold exit (and, on a rollout, after the
# shift). Security S7: no workstation cutover script, and the SWA token never on a command line.
DP="$ROOT/scripts/deploy/deploy-prod.sh"; PS="$ROOT/scripts/deploy/publish-spa.sh"
grep -qE 'swa deploy|staticwebapp secrets|dotnet publish src/blazor' "$DP" && ko "deploy-prod.sh must not publish the SPA itself (publish-spa.sh only)" || ok "deploy-prod.sh has no inline SPA publish"
hx="$(grep -n 'Publish WASM POS: SKIPPED' "$DP" | head -1 | cut -d: -f1)"; px="$(grep -n 'scripts/deploy/publish-spa.sh' "$DP" | grep -v '^[0-9]*: *#' | head -1 | cut -d: -f1)"
[ -n "$hx" ] && [ -n "$px" ] && [ "$hx" -lt "$px" ] && sed -n "$((hx-2)),$((hx+3))p" "$DP" | grep -q 'if \[ "$API_ROLLOUT" = 1 \] && \[ "$API_SHIFT" = 0 \]' && sed -n "$hx,$((hx+3))p" "$DP" | grep -q 'exit 0' \
  && ok "labeled + no shift exits before the only SPA publish step" || ko "hold must exit before publish-spa.sh"
sx="$(grep -n 'api-revision-rollout.sh shift' "$DP" | grep -v '^[0-9]*: *#' | head -1 | cut -d: -f1)"
[ -n "$sx" ] && [ "$sx" -lt "$px" ] && ok "deploy-prod.sh: the shift precedes the SPA publish" || ko "shift before SPA publish"
[ ! -e "$ROOT/scripts/deploy/api-cutover.sh" ] && ! grep -rq 'api-cutover.sh' "$ROOT/scripts/deploy" && ok "no workstation cutover script (api-cutover.sh removed)" || ko "workstation cutover path still present"
grep -qE -- '--deployment-token' "$PS" "$DP" && ko "SWA token must not be passed on a command line" || ok "SWA token never on a command line (--deployment-token absent)"
grep -q 'SWA_CLI_DEPLOYMENT_TOKEN="$token" swa deploy' "$PS" && ok "SWA token reaches swa through its environment" || ko "SWA token env"
# Security N3: the SWA token is registered as an ADO secret right after it is fetched, and is never
# echoed or printed anywhere else (the setsecret logging command is consumed by the agent).
tf="$(grep -n '^token="\$(az staticwebapp secrets list' "$PS" | cut -d: -f1)"
ts="$(grep -n "task.setsecret\]%s" "$PS" | cut -d: -f1)"
sw="$(grep -n 'swa deploy' "$PS" | head -1 | cut -d: -f1)"
[ -n "$tf" ] && [ -n "$ts" ] && [ "$ts" -gt "$tf" ] && [ "$ts" -le "$((tf+6))" ] && [ "$ts" -lt "$sw" ] && sed -n "${ts}p" "$PS" | grep -q 'if \[ "${TF_BUILD:-}" = True \]; then printf' \
  && ok "SWA token registered with task.setsecret right after it is fetched (TF_BUILD only)" || ko "SWA token setsecret"
grep -vE '^[[:space:]]*#' "$PS" | grep -E '\$\{?token' | grep -vE '^token="\$\(az staticwebapp secrets list|^\[ -n "\$token" \] \|\||task\.setsecret\]%s.*"\$token"|^SWA_CLI_DEPLOYMENT_TOKEN="\$token" swa deploy' | grep -q . \
  && ko "publish-spa.sh uses the SWA token outside fetch / check / setsecret / swa env" || ok "SWA token never echoed, printed or passed anywhere else"
grep -qE '^[^#]*set -[a-wyz]*x' "$PS" "$DP" && ko "set -x would trace the SWA token" || ok "no set -x in publish-spa.sh / deploy-prod.sh"
# Release prep: migrateOnly / migrationTarget / migrationCommandTimeout.
for n in migrateOnly:boolean:false migrationTarget:string:latest migrationCommandTimeout:string:default; do
  IFS=: read -r pn pt pd <<<"$n"
  # The CI checkout is CRLF (.gitattributes eol=crlf): allow an optional CR before end of line.
  grep -A4 -E -- "- name: $pn$CR?\$" "$Y" | grep -q "type: $pt" && grep -A4 -E -- "- name: $pn$CR?\$" "$Y" | grep -Eq "default: $pd$CR?\$" && ok "$pn is a $pt runtime parameter, default $pd" || ko "$pn parameter/default"
done
mo="$(line 'name: migrateOnlyApply')"
# The releasePrechecks job also has a runParameters step; use the deploy job's
# insertion (the one immediately after the migrateOnly/target/timeout ${{ if }}).
rp="$(awk '/if or\(eq\(parameters.migrateOnly, true\)/{n=NR} n && /name: runParameters/{print n+2; exit}' "$Y")"
[ -n "$mo" ] && [ -n "$rp" ] && [ "$rp" -lt "$pm" ] && [ "$to" -lt "$mo" ] && [ "$mo" -lt "$dp" ] && ok "order: run-parameter check < gates < migrateOnly apply < deployProd" || ko "release-prep step order"
sed -n "$((rp-2)),$((rp-1))p" "$Y" | grep -q "if or(eq(parameters.migrateOnly, true), ne(parameters.migrationTarget, 'latest'), ne(parameters.migrationCommandTimeout, 'default'), ne(parameters.validateStage, 'notSet'))" && ok "run-parameter check is inserted only when a value differs from its default" || ko "run-parameter check insertion"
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
# Read the tail into a variable first: under pipefail, `sed -n "$s,\$p" | grep -m1` was flaky
# (ADO 1530) because grep -m1 can exit before sed's last write, sed dies of SIGPIPE (141) and
# the check fails although the YAML is right. Same assertion, no early-exit reader on a pipe.
for s in "$mo" "$dp"; do
  tail_="$(sed -n "$s,\$p" "$Y")"; dflt="$(grep -m1 -A1 "if eq(parameters.migrationCommandTimeout, 'default')" <<<"$tail_")"
  grep -q 'MIGRATION_COMMAND_TIMEOUT: $(DEPLOY_MIGRATION_COMMAND_TIMEOUT)' <<<"$dflt" && ok "default timeout keeps DEPLOY_MIGRATION_COMMAND_TIMEOUT (line $s)" || ko "default timeout mapping (line $s)"
done
# Security P3-1: the commit guard runs on EVERY prod run: an unconditional step right after the
# deploy checkout, before any DB or Azure step (migrateOnly included), and again in deploy-prod.sh.
# The releasePrechecks job also has a runCommit step; pin the deploy job's (the one after
# `deployment: deploy`), same first-match fix as runParameters.
deploy_job="$(line '- deployment: deploy')"
co="$(sed -n "${deploy_job:-1},\$p" "$Y" | grep -n -m1 -- '- checkout: self' | cut -d: -f1)"; co=$(( ${deploy_job:-1} + ${co:-1} - 1 ))
rc_="$(awk -v s="${deploy_job:-0}" 'NR>=s && /name: runCommit/{print NR; exit}' "$Y")"
[ -n "$rc_" ] && sed -n "$((rc_-1))p" "$Y" | grep -Eq -- "- bash: scripts/deploy/check-run-commit.sh$CR?\$" && ok "runCommit step runs scripts/deploy/check-run-commit.sh" || ko "runCommit step"
first_az="$(sed -n "${deploy_job:-1},\$p" "$Y" | grep -n -m1 'task: AzureCLI@2' | cut -d: -f1)"; first_az=$(( ${deploy_job:-1} + ${first_az:-1} - 1 ))
[ -n "$rc_" ] && [ -n "$deploy_job" ] && [ "$co" -lt "$rc_" ] && [ "$rc_" -lt "$first_az" ] && [ "$rc_" -lt "$pm" ] && [ "$rc_" -lt "$(line 'name: migrateOnlyApply')" ] && [ "$rc_" -lt "$dp" ] \
  && ok "runCommit runs after the checkout and before every AzureCLI step (gates, migrateOnly apply, deployProd)" || ko "runCommit order"
[ -n "$rc_" ] && ! sed -n "$((rc_-3)),$((rc_-2))p" "$Y" | grep -q '\${{ *if' && ! sed -n "$rc_,$((rc_+3))p" "$Y" | grep -qE 'condition:|continueOnError' \
  && ok "runCommit is unconditional (every prod run, any rollout mode, migrateOnly too)" || ko "runCommit must not be conditional"
DPS="$ROOT/scripts/deploy/deploy-prod.sh"
grep -Eq '^if \[ "\$DEPLOY_IS_PROD" = 1 \] \|\| \[ "\$API_ROLLOUT" = 1 \]; then' "$DPS" && grep -q 'RUN_COMMIT="$(bash scripts/deploy/check-run-commit.sh)" || exit 1' "$DPS" \
  && ok "deploy-prod.sh runs the commit guard on every prod run and every labeled/cutover run" || ko "deploy-prod.sh commit guard condition"
gl="$(grep -n 'check-run-commit.sh)" || exit 1' "$DPS" | cut -d: -f1)"; hl="$(grep -n 'az containerapp hostname list' "$DPS" | head -1 | cut -d: -f1)"
[ -n "$gl" ] && [ -n "$hl" ] && [ "$gl" -lt "$hl" ] && ! sed -n "1,${gl}p" "$DPS" | grep -vE '^\s*#' | grep -qE 'az containerapp (update|ingress traffic set|revision (deactivate|label)|job start)|az rest|apply-migrations|aspire deploy|swa deploy' \
  && ok "deploy-prod.sh: commit guard precedes every Azure change, DB call and aspire deploy" || ko "deploy-prod.sh commit guard order"
# Architect H6 / Security P3-2: the fallback's az rest api-version is the deploy Bicep's. aspire deploy
# generates that Bicep from Aspire.Hosting.Azure.AppContainers; a package bump must re-check the pin.
RR="$ROOT/scripts/deploy/api-revision-rollout.sh"
grep -Eq '^ACA_API_VERSION=2025-10-02-preview$' "$RR" && ok "rollout helper pins ACA_API_VERSION=2025-10-02-preview" || ko "ACA_API_VERSION pin"
grep -Eq '<PackageVersion Include="Aspire.Hosting.Azure.AppContainers" Version="13.5.0" />' "$ROOT/Directory.Packages.props" \
  && ok "Aspire.Hosting.Azure.AppContainers is 13.5.0 (its Bicep writes containerApps@2025-10-02-preview; bump -> re-check ACA_API_VERSION)" || ko "Aspire.Hosting.Azure.AppContainers changed: re-check ACA_API_VERSION against the generated api-containerapp.module.bicep"
dll="${NUGET_PACKAGES:-$HOME/.nuget/packages}/aspire.hosting.azure.appcontainers/13.5.0/lib/net8.0/Aspire.Hosting.Azure.AppContainers.dll"
if [ -f "$dll" ] && command -v strings >/dev/null; then
  strings -el "$dll" | grep -x '2025-10-02-preview' >/dev/null && ok "the restored Aspire.Hosting.Azure.AppContainers 13.5.0 carries api-version 2025-10-02-preview" || ko "restored Aspire package lacks 2025-10-02-preview"
fi
ver="$(grep -o 'ACA_API_VERSION=[0-9a-z-]*' "$RR" | head -1 | cut -d= -f2)"
for f in docs/runbooks/public-origin.md docs/runbooks/api-revision-rollout-dev-rehearsal.md; do
  grep -q -- "$ver" "$ROOT/$f" && ! grep -q '2024-03-01' "$ROOT/$f" && ok "$f names the pinned api-version ($ver), no stale 2024-03-01" || ko "$f api-version reference"
done
grep -vE '^\s*#' "$RR" | grep -q 'az containerapp show[^|]*--query properties.configuration.ingress[^.]' && ko "fallback must not GET the ingress with az containerapp show" || ok "fallback GET is az rest at the pinned version (show only for the H6 field check)"
# N4 / P3-2 / Reviewer: no unbounded wait loop in the helper or the rehearsal doc.
RH="$ROOT/docs/runbooks/api-revision-rollout-dev-rehearsal.md"
grep -nE '^\s*(until |while true|while :)' "$RH" | grep -q . && ko "rehearsal doc has an unbounded wait loop (until/while true)" || ok "rehearsal doc: no unbounded wait loop"
grep -vE '^\s*#' "$RR" | grep -nE '^\s*(until |while true)' | grep -q . && ko "rollout helper has an unbounded loop" || ok "rollout helper: only the capped wait loop"
grep -q 'rest_of() { jq' "$RH" && ko "rehearsal doc still defines its own rest_of (secret values could print)" || ok "rehearsal doc uses the helper's drop-entry (secrets by name, nothing printed)"
# Architect M1 / Reviewer 5847502466: DROP_ENTRY_REVERIFIED is a per-run operator ack only, never
# from the pipeline, a variable group or a file; and no message invites a blind re-run.
grep -q 'DROP_ENTRY_REVERIFIED' "$Y" && ko "DROP_ENTRY_REVERIFIED must never appear in azure-pipelines.yml" || ok "DROP_ENTRY_REVERIFIED never set or mapped by the pipeline"
# Architect P-1 / H-a, Security P3-C/P3-D: the ack and DROP_ENTRY_BEFORE/_SHA are read only in the
# drop-entry prologue (CI-marker + tty guard, then the exact-<prev> case), never later, never sourced.
rd="$(grep -vE '^\s*#' "$RR" | grep -nE '\$\{DROP_ENTRY_(REVERIFIED|BEFORE|BEFORE_SHA):-' | cut -d: -f1 | tr '\n' ' ')"
[ "$(wc -w <<<"$rd")" = 3 ] && ! grep -vE '^\s*#' "$RR" | grep -qE '^\s*(source|\.) ' \
  && ok "rollout helper reads the ack and DROP_ENTRY_BEFORE/_SHA in 3 prologue lines only, sources no file" || ko "DROP_ENTRY_REVERIFIED read path"
g="$(grep -n 'for v in TF_BUILD CI GITHUB_ACTIONS AGENT_ID BUILD_BUILDID SYSTEM_TEAMFOUNDATIONCOLLECTIONURI; do' "$RR" | cut -d: -f1)"; c="$(grep -n 'case "${DROP_ENTRY_REVERIFIED:-}" in' "$RR" | cut -d: -f1)"
[ -n "$g" ] && [ -n "$c" ] && [ "$g" -lt "$c" ] && sed -n "$g,${c}p" "$RR" | grep -q '\[ -t 0 \]' && sed -n "$((c+1)),$((c+3))p" "$RR" | grep -q '"$prev") reverified=1' \
  && ok "ack refused under every CI marker and without a tty before the exact-<prev> case" || ko "DROP_ENTRY_REVERIFIED TF_BUILD refusal"
grep -viE '^\s*#' "$RR" | grep -qiE 're-run(ning)? (drop-entry )?(is )?safe|\(re-run safe\)' && ko "rollout helper still says a re-run is safe" || ok "rollout helper never says a re-run is safe"
for f in docs/runbooks/public-origin.md docs/runbooks/api-revision-rollout-dev-rehearsal.md; do
  ! grep -qiE 're-run(ning)? (drop-entry )?(is )?safe|Re-run safe' "$ROOT/$f" && ! grep 'DROP_ENTRY_REVERIFIED=yes' "$ROOT/$f" | grep -qvE 'rc=2|refused' && grep -q 'DROP_ENTRY_REVERIFIED=<prev>' "$ROOT/$f" && grep -q 'DROP_ENTRY_BEFORE_SHA' "$ROOT/$f" && grep -q 'hostname list' "$ROOT/$f" && grep -q 'If-Match' "$ROOT/$f" \
    && ok "$f: documents DROP_ENTRY_REVERIFIED=<prev> + BEFORE vars, the out-of-band baselines and no-If-Match, no 're-run safe'" || ko "$f: M1/P3-B docs"
done
# Security P2-1 / Architect H3: the kept before-state is shared by path and sha256 only (never
# attached), and the runbooks say when it is deleted and to clean ~/drop-entry-keep after the bake.
for f in docs/runbooks/public-origin.md docs/runbooks/api-revision-rollout-dev-rehearsal.md; do
  ! grep -iE 'attach' "$ROOT/$f" | grep -qviE 'never attach' && grep -q 'share only' "$ROOT/$f" && grep -q 'Before-state deleted' "$ROOT/$f" && grep -q 'rm -f --' "$ROOT/$f" && grep -q 'drop-entry-keep/drop-entry-\*.json\|drop-entry-keep/drop-entry-api--r1-\*.json' "$ROOT/$f" \
    && ok "$f: kept before-state shared by path + sha256 only (never attached), deleted once done, ~/drop-entry-keep cleaned after the bake" || ko "$f: P2-1/H3 docs"
done
# Architect M3 / Security P3-2: both runbooks say the salt is in the file, so low-entropy values stay guessable.
for f in docs/runbooks/public-origin.md docs/runbooks/api-revision-rollout-dev-rehearsal.md; do
  tr -d '\r' < "$ROOT/$f" | tr '\n' ' ' | tr -s ' ' | grep -q 'The salt is stored in the file, so low-entropy values (ports, booleans, replica counts, image tags, revision names) stay guessable from it: that is why the file is mode 600, never shared and deleted when done' \
    && ok "$f: says the salt is in the file (low-entropy values guessable), hence 600 / never shared / deleted" || ko "$f: M3 salt sentence"
done
# Security P3-E: the step 2 app.yaml (and app-r3.yaml) live in a mktemp -d dir (chmod 700, trap), not the cwd.
grep -q 'APPDIR="$(mktemp -d)"' "$RH" && grep -q 'chmod 700 "$APPDIR"' "$RH" && grep -q "trap 'rm -rf \"\$APPDIR\"' EXIT" "$RH" && ! grep -qE '(^|[ >])app(-r3)?\.yaml' <(tr -d '\r' < "$RH" | grep -v 'APPDIR/app') \
  && ok "rehearsal (Security P3-E): app.yaml / app-r3.yaml only under a mktemp -d dir with chmod 700 and a trap" || ko "rehearsal P3-E app.yaml temp dir"
grep -q 'secretref:rehearsal-dummy' "$RH" && grep -q 'DUMMY_SECRET' "$RH" && ok "rehearsal (Security P3-A): dummy secret referenced by an env var, checked before/after" || ko "rehearsal P3-A dummy secret"
# #1298 follow-up + #1306 P3-1/L1/L4/L5: 7d else-branch wording, and the wrapper uses an
# exact long-option allowlist, refuses attached -g/-u and unlisted --*, and anchors az rest.
W="$(tr -d '\r' < "$RH" | sed -n "/<<'WRAP'\$/,/^WRAP\$/p")"
tr -d '\r' < "$RH" | grep -q 'Stop here, do not run the rest of 7d' \
  && ok "rehearsal 7d else-branch: says stop here, do not run the rest of 7d" || ko "rehearsal 7d else-branch wording"
printf '%s\n' "$W" | grep -Fq -- '-g?*|-u?*' \
  && printf '%s\n' "$W" | grep -Fq -- '--*) no "$@"' \
  && printf '%s\n' "$W" | grep -Fq 'account|login|logout' \
  && printf '%s\n' "$W" | grep -Fq 'subscriptions/[^/]+/resourceGroups/' \
  && printf '%s\n' "$W" | grep -Fq 'case "$a" in @*) no "$@"' \
  && printf '%s\n' "$W" | grep -Fq 'cmd=${a,,}' \
  && printf '%s\n' "$W" | grep -Fq '"${a,,}" = rest' \
  && printf '%s\n' "$W" | grep -Fq 'pos="$pos ${a,,}"' \
  && printf '%s\n' "$W" | grep -Fq 'case "$pos " in " containerapp revision deactivate "*)' \
  && printf '%s\n' "$W" | grep -Fq '[ "$skip" = body ] || no "$@"' \
  && printf '%s\n' "$W" | grep -Fq -- '--*=@*) no "$@"' \
  && printf '%s\n' "$W" | grep -Fq "%2e" \
  && printf '%s\n' "$W" | grep -Fq '%2f' \
  && printf '%s\n' "$W" | grep -Fq "'/./'" \
  && printf '%s\n' "$W" | grep -Fq "'/../'" \
  && ok "rehearsal 7d wrapper: allowlists exact long flags, refuses attached -g/-u and unlisted --*, account|login|logout, anchors az rest to ARM /providers/, refuses any argv token starting with @ except one --body value (M1), withholds deactivate on positional tokens (N3), lowercases command tokens (L5), and refuses rest URL dot-segments/%2e/%2f/backslash (L4)" || ko "rehearsal 7d wrapper pins"
# G7 releasePrechecksOnly: slim production job, mutually exclusive with deploy.
grep -A6 -E -- "- name: releasePrechecksOnly$CR?\$" "$Y" | grep -q 'type: boolean' \
  && grep -A6 -E -- "- name: releasePrechecksOnly$CR?\$" "$Y" | grep -Eq "default: false$CR?\$" \
  && ok "releasePrechecksOnly is a boolean runtime parameter, default false" || ko "releasePrechecksOnly parameter/default"
grep -A10 -E -- "- name: releasePrechecksPhase$CR?\$" "$Y" | grep -q 'type: string' \
  && grep -A10 -E -- "- name: releasePrechecksPhase$CR?\$" "$Y" | grep -Eq "default: 'dayB'$CR?\$" \
  && ok "releasePrechecksPhase is a string runtime parameter, default dayB" || ko "releasePrechecksPhase parameter/default"
ph="$(grep -A12 -E -- "- name: releasePrechecksPhase$CR?\$" "$Y" | sed -n '/values:/,/^- name:\|^trigger:/p')"
grep -Eq "^      - 'dayA'$CR?\$" <<<"$ph" && grep -Eq "^      - 'dayB'$CR?\$" <<<"$ph" && grep -Eq "^      - 'dayA-post'$CR?\$" <<<"$ph" \
  && grep -Eq "^      - 'dayB-post'$CR?\$" <<<"$ph" && grep -Eq "^      - 'dayC-w3t-verify'$CR?\$" <<<"$ph" && grep -Eq "^      - 'dayB-validate'$CR?\$" <<<"$ph" \
  && [ "$(grep -cE "^      - " <<<"$ph")" = 6 ] && ok "releasePrechecksPhase is a closed set (dayA, dayB, dayA-post, dayB-post, dayC-w3t-verify, dayB-validate)" || ko "releasePrechecksPhase values"
# PR-2 validateStage: string, closed values, placeholder default notSet (ADO needs a default for CI/PR runs;
# the wrapper and check-run-parameters.sh refuse notSet for dayB-validate, so it is never a usable stage).
vs="$(grep -A12 -E -- "- name: validateStage$CR?\$" "$Y" | tr -d '\r')"
vsv="$(sed -n '/values:/,/^  - name:\|^trigger:/p' <<<"$vs" | grep -E '^      - ')"
grep -q 'type: string' <<<"$vs" && grep -qx "    default: 'notSet'" <<<"$vs" \
  && [ "$vsv" = "$(printf "      - '%s'\n" notSet dayB-preW3 dayB-postW3 dayC-run0)" ] \
  && ok "validateStage: string, values exactly notSet|dayB-preW3|dayB-postW3|dayC-run0, default the refused placeholder notSet" || ko "validateStage parameter"
[ "$(grep -cF "scripts/deploy/run-release-prechecks.sh --validate-stage '\${{ parameters.validateStage }}'" "$Y")" = 1 ] \
  && [ "$(grep -c 'run-release-prechecks.sh' "$Y")" = 1 ] \
  && ok "validateStage reaches the wrapper only as one literal, quoted argv value (closed value list)" || ko "validateStage argv"
[ "$(grep -cF "VALIDATE_STAGE: '\${{ parameters.validateStage }}'" "$Y")" = 2 ] \
  && grep -qF "ne(parameters.validateStage, 'notSet')) }}:" "$Y" \
  && ok "validateStage is checked by check-run-parameters.sh on the prechecks job and on deploy/migrateOnly runs" || ko "validateStage parameter check wiring"
# check 15 (exclusive lock on production): a later run must not cancel a waiting release run.
# ADO accepts only lockBehavior: sequential | runLatest (build 1529 rejected 'sequence').
# Exactly one top-level key, its value in that enum and equal to sequential, no stage/job override.
lock_ok() { # $1 = YAML text
  local vals
  vals="$(grep -E '^lockBehavior:' <<<"$1" | sed -E "s/^lockBehavior:[[:space:]]*//; s/[[:space:]]*$CR?\$//")"
  [ "$(grep -c . <<<"$vals")" = 1 ] || return 1
  case "$vals" in sequential|runLatest) ;; *) return 1 ;; esac
  [ "$vals" = sequential ] || return 1
  ! grep -qE '^[[:space:]]+lockBehavior:' <<<"$1"
}
_yml="$(cat "$Y")"
lock_ok "$_yml" && ok "top-level lockBehavior: sequential (check 15; documented enum sequential|runLatest), set once, not overridden per stage/job" || ko "top-level lockBehavior must be exactly 'sequential'"
for _bad in sequence runLatest "'sequential'" "sequential x"; do
  lock_ok "${_yml/lockBehavior: sequential/lockBehavior: $_bad}" && ko "lockBehavior check accepted '$_bad'" || ok "lockBehavior check rejects '$_bad'"
done
lock_ok "${_yml/lockBehavior: sequential/lockBehavior: sequential$'\n'lockBehavior: sequential}" && ko "lockBehavior check accepted a duplicate key" || ok "lockBehavior check rejects a duplicate top-level key"
lock_ok "${_yml/stages:/stages:$'\n'  lockBehavior: runLatest}" && ko "lockBehavior check accepted a nested override" || ok "lockBehavior check rejects a nested (stage/job) override"
lock_ok "${_yml/lockBehavior: sequential/}" && ko "lockBehavior check accepted a missing key" || ok "lockBehavior check rejects a missing key"
unset _yml _bad
# Architect M1: the runbook documents how sequential really behaves (a, b, c).
_mbd="$(tr -d '\r' < "$ROOT/docs/runbooks/migrate-before-deploy.md" | tr '\n' ' ' | tr -s ' ')"
grep -qF '### lockBehavior: sequential (check 15)' "$ROOT/docs/runbooks/migrate-before-deploy.md" \
  && grep -qF '(a) Approval comes before the lock.** ADO evaluates the environment approval (check 2) **before** the exclusive lock (check 15).' <<<"$_mbd" \
  && grep -qF "starts by itself when the lock frees, whatever the previous run's result.** **Never approve the next run (dayA-post, and above all W3) until the previous run has FINISHED and is GO.**" <<<"$_mbd" \
  && ok "runbook M1(a): approval before the lock; never approve the next run until the previous one finished and is GO" || ko "runbook M1(a)"
grep -qF '(b) Every approved waiting run executes, in order, stale or duplicate ones included.**' <<<"$_mbd" \
  && grep -qF 'Cancel any queued run you no longer want before approving anything.**' <<<"$_mbd" \
  && grep -qF "it does **not** check that a run is on the release commit, so it won't stop a stale run." <<<"$_mbd" \
  && ok "runbook M1(b): every approved waiting run executes (stale too); cancel first; check-run-commit.sh doesn't catch stale runs" || ko "runbook M1(b)"
grep -qF '(c) It covers the whole pipeline**, not only the release checks: normal master deploys and `migrateOnly` runs' <<<"$_mbd" \
  && ok "runbook M1(c): sequential covers the whole pipeline (normal deploys and migrateOnly runs)" || ko "runbook M1(c)"
# #1313 Architect M1 / Security P2-1: the Day C section (dayB-post / dayC-w3t-verify) states the
# approval rules, the only-runner rule and STOP on any NO-GO; no "manual equivalent" anywhere.
_dc="$(tr -d '\r' < "$ROOT/docs/runbooks/migrate-before-deploy.md" | sed -n '/^### dayB-post (Day C, after W4\/M57)/,/^## If the migration step fails/p' | tr '\n' ' ' | tr -s ' ')"
[ -n "$_dc" ] && grep -qF '**Never approve the W4 stage until `dayC-w3t-verify` is GO** (rc 0 at the W3T head).' <<<"$_dc" \
  && ok "runbook #1313 M1(a): never approve W4 until dayC-w3t-verify is GO" || ko "runbook #1313 M1(a)"
grep -qF '**Never approve the Day C app deploy (~07:58) until the `dayB-post` run at M57 is GO.** Re-run `dayB-post` after cutover (L330, above).' <<<"$_dc" \
  && ok "runbook #1313 M1(b): never approve the Day C app deploy until dayB-post at M57 is GO; re-run after cutover" || ko "runbook #1313 M1(b)"
grep -qF '#### Day C approval rules Approval comes before the lock, so a queued run must never be approved early; see [lockBehavior: sequential (check 15)](#lockbehavior-sequential-check-15).' <<<"$_dc" \
  && ok "runbook #1313 M1(c): the approval rules link to lockBehavior: sequential (check 15)" || ko "runbook #1313 M1(c)"
grep -qF '`releasePrechecksPhase=dayB-post` and `releasePrechecksPhase=dayC-w3t-verify` are the **only** allowed runners of these checks against prod. The Day C fence below runs the same bytes and is for rehearsal or clone databases only; it is never run against prod. There is no manual fallback' <<<"$_dc" \
  && ok "runbook #1313 M1(d)/P2-1: the pipeline phases are the only runners against prod; the fence is rehearsal/clone-only" || ko "runbook #1313 M1(d)"
grep -qF 'Any NO-GO from `dayB-post` or `dayC-w3t-verify` means **STOP: Day C is NO-GO**. Escalate to Data and Security. This includes a pipeline-only failure' <<<"$_dc" \
  && grep -qF 'and d3 baseline drift or an L-line count failure, even when the L325 lines look fine. **No same-day edits:**' <<<"$_dc" \
  && ok "runbook #1313 M1(e): any NO-GO (pipeline-only, d3 or L-line drift) is STOP, Day C NO-GO, escalate; no same-day edits" || ko "runbook #1313 M1(e)"
! grep -qiF 'manual equivalent' "$ROOT/docs/runbooks/migrate-before-deploy.md" \
  && grep -qF 'This fence is rehearsal/clone-only and is never run against prod; a failed or unavailable pipeline phase is Day C **NO-GO**, with no manual fallback.' <<<"$(tr -d '\r' < "$ROOT/docs/runbooks/migrate-before-deploy.md" | tr '\n' ' ' | tr -s ' ')" \
  && ok "runbook #1313 P2-1: no 'manual equivalent' wording; the Day C fence paragraph says rehearsal/clone-only, no manual fallback" || ko "runbook #1313 P2-1 fence wording"
# #1313 Architect M3: the dayB-validate section states the Day B approval rules, including the
# dayB-postW3 rule, and links them to lockBehavior: sequential (check 15), like the Day C rules.
_dbv="$(tr -d '\r' < "$ROOT/docs/runbooks/migrate-before-deploy.md" | sed -n '/^### dayB-validate (Day B before W3/,/^## If the migration step fails/p' | tr '\n' ' ' | tr -s ' ')"
[ -n "$_dbv" ] && grep -qF '#### Day B approval rules Approval comes before the lock, so a queued run must never be approved early; see [lockBehavior: sequential (check 15)](#lockbehavior-sequential-check-15).' <<<"$_dbv" \
  && ok "runbook #1313 M3(a): the Day B approval rules link to lockBehavior: sequential (check 15)" || ko "runbook #1313 M3(a)"
grep -qF '**Never approve the next Day B wave after the VB1 slot (the fill-trigger run / W4, per the Day B queue order) until `dayB-postW3` is GO.**' <<<"$_dbv" \
  && ok "runbook #1313 M3(b): never approve the next Day B wave after the VB1 slot until dayB-postW3 is GO" || ko "runbook #1313 M3(b)"
grep -qF '**Never approve W3 until `dayB-preW3` is GO**' <<<"$_dbv" \
  && grep -qF '**Never approve W3T until `dayC-run0` is GO.**' <<<"$_dbv" \
  && ok "runbook #1313 M3(c): the preW3/run0 next-wave rules are kept alongside the dayB-postW3 rule" || ko "runbook #1313 M3(c)"
grep -qF 'd3 S02/S05 pin mismatch; STOP, escalate to Data and Security' <<<"$_dbv" \
  && ok "runbook #1313 (Architect note): the dayB-validate d3 STOP text escalates instead of asking for a re-pin" || ko "runbook #1313 d3 escalate"
# #1313 N6/N7: the AzureCLI displayName and the G7 intro phase list name dayB-validate.
grep -q "displayName: 'Gate: release checks as the migrator (read-only; prechecks dayA/dayB, dayA-post, dayB-post, dayC-w3t-verify or dayB-validate)'" "$Y" \
  && ok "azure-pipelines.yml: the releasePrechecks AzureCLI displayName names dayB-validate (N6)" || ko "N6 displayName"
_rb="$(tr -d '\r' < "$ROOT/docs/runbooks/migrate-before-deploy.md" | tr '\n' ' ' | tr -s ' ')"
grep -qF '`releasePrechecksPhase`' <<<"$_rb" && grep -qF '`dayA`, `dayB`, `dayA-post`, `dayB-post`, `dayC-w3t-verify` or `dayB-validate`, default `dayB`' <<<"$_rb" \
  && ok "runbook G7 intro phase list includes dayB-validate (N7)" || ko "N7 G7 intro list"
grep -qF 'requires `releasePrechecksPhase` to be `dayA`, `dayB`, `dayA-post`, `dayB-post`, `dayC-w3t-verify` or `dayB-validate`' <<<"$_rb" \
  && ok "runbook G7 check-run-parameters phase list includes dayB-validate (N7)" || ko "N7 params phase list"
unset _dbv _rb
unset _dc
unset _mbd
rp_if="$(line 'if eq(parameters.releasePrechecksOnly, true)')"
dp_if="$(line 'if ne(parameters.releasePrechecksOnly, true)')"
rp_job="$(line '- deployment: releasePrechecks')"
[ -n "$rp_if" ] && [ -n "$dp_if" ] && [ -n "$rp_job" ] && [ "$rp_if" -lt "$rp_job" ] && [ "$rp_job" -lt "$dp_if" ] && [ "$dp_if" -lt "$(line '- deployment: deploy')" ] \
  && ok "releasePrechecks and deploy jobs are mutually exclusive template branches" || ko "job mutual exclusion"
blk="$(sed -n "${rp_if},${dp_if}p" "$Y")"
grep -q 'environment: production' <<<"$blk" && ok "releasePrechecks uses the production environment" || ko "prechecks environment"
grep -q 'vmImage: ubuntu-24.04' <<<"$blk" && ok "releasePrechecks runs on Microsoft-hosted ubuntu-24.04" || ko "prechecks pool"
grep -q 'azureSubscription: arggonstores-prod-azure' <<<"$blk" && ok "releasePrechecks uses arggonstores-prod-azure" || ko "prechecks service connection"
grep -q 'scripts/deploy/run-release-prechecks.sh' <<<"$blk" && ok "releasePrechecks runs run-release-prechecks.sh" || ko "prechecks script"
grep -q 'scripts/deploy/check-run-parameters.sh' <<<"$blk" && ok "releasePrechecks always validates run parameters" || ko "prechecks parameter check"
# releasePrechecks also has its own unconditional runCommit after checkout, before its AzureCLI.
pre_co="$(awk -v s="${rp_job:-0}" 'NR>=s && /- checkout: self/{print NR; exit}' "$Y")"
pre_rc="$(awk -v s="${rp_job:-0}" 'NR>=s && /name: runCommit/{print NR; exit}' "$Y")"
pre_az="$(awk -v s="${rp_job:-0}" 'NR>=s && /task: AzureCLI@2/{print NR; exit}' "$Y")"
[ -n "$pre_co" ] && [ -n "$pre_rc" ] && [ "$pre_co" -lt "$pre_rc" ] && [ "$pre_rc" -lt "$pre_az" ] && [ "$pre_rc" -lt "$dp_if" ] \
  && ! sed -n "$((pre_rc-3)),$((pre_rc-2))p" "$Y" | grep -q '\${{ *if' && ok "releasePrechecks runCommit is after checkout and before its AzureCLI" || ko "prechecks runCommit order"
grep -q "RELEASE_PRECHECKS_PHASE: '\${{ parameters.releasePrechecksPhase }}'" <<<"$blk" && ok "phase reaches the job only through quoted env" || ko "phase env"
echo "$blk" | grep -qE 'deploy-prod\.sh|apply-migrations\.sh|UseDotNet@2|Aspire.Cli|containerapp job start' \
  && ko "releasePrechecks job must not migrate, deploy, or start db-scripts" || ok "releasePrechecks job has no migrate, deploy or db-scripts steps"
grep -nE ': *\$\{\{ *parameters\.releasePrechecksPhase *\}\}' "$Y" | grep -q . && ko "unquoted releasePrechecksPhase insertion" || ok "releasePrechecksPhase env insertions are quoted"
awk '/inlineScript: \||- bash: \|/{s=1; i=match($0,/[^ ]/); next} s && match($0,/[^ ]/) && RSTART<=i {s=0} s' "$Y" \
  | grep -vF "run-release-prechecks.sh --validate-stage '\${{ parameters.validateStage }}'" \
  | grep -qE '\$\{\{ *parameters\.(releasePrechecks|validateStage)' && ko "releasePrechecks parameter interpolated into a script" || ok "no releasePrechecks parameter is interpolated into a script body"
# Queue-time EXPECTED_PENDING / EXPECTED_LAST_APPLIED are migrate/deploy only (G7 / Security P3-1 / P3-6).
# The releasePrechecks job must not map them. EXPECTED_MIGRATOR* pins on the prechecks
# step are hardcoded literals, not those queue-time variables. The regex also catches
# quoted keys and a space before the colon (valid YAML; the old unanchored "KEY:" form missed them).
pending_re='^[[:space:]]*['\''"]?EXPECTED_(PENDING|LAST_APPLIED)['\''"]?[[:space:]]*:'
! grep -qE "$pending_re" <<<"$blk"   && ok "releasePrechecks job maps no EXPECTED_PENDING / EXPECTED_LAST_APPLIED"   || ko "releasePrechecks job must not map EXPECTED_PENDING or EXPECTED_LAST_APPLIED"
# Security P3-6: negative fixtures planted inside the releasePrechecks job (step env).
_p36_insert="$(grep -n "EXPECTED_API_LOGIN:" <<<"$blk" | head -1 | cut -d: -f1)"
[ -n "$_p36_insert" ] && ok "P3-6 plant anchor is the releasePrechecks EXPECTED_API_LOGIN pin" || ko "P3-6 plant anchor missing EXPECTED_API_LOGIN in releasePrechecks"
_p36_check() {
  local label="$1" line="$2" planted
  planted="$(awk -v n="$_p36_insert" -v pl="$line" 'NR==n{print; print pl; next}1' <<<"$blk")"
  grep -qE "$pending_re" <<<"$planted" \
    && ok "P3-6 regex catches $label in releasePrechecks" \
    || ko "P3-6 regex missed $label in releasePrechecks"
}
_p36_check "quoted-single 'EXPECTED_PENDING':" "                      'EXPECTED_PENDING': \$(EXPECTED_PENDING)"
_p36_check "quoted-double-with-space \"EXPECTED_LAST_APPLIED\" :" "                      \"EXPECTED_LAST_APPLIED\" : \$(EXPECTED_LAST_APPLIED)"
_p36_check "plain EXPECTED_PENDING:" "                      EXPECTED_PENDING: \$(EXPECTED_PENDING)"
unset -f _p36_check
unset _p36_insert
# dayA-post: the four new kit pins are quoted literals on the releasePrechecks step only.
grep -q "POST_SQL_FILE: 'scripts/db/release-postchecks.sql'" <<<"$blk" && grep -q "POST_PIN_FILE: 'scripts/db/release-postchecks.sha256'" <<<"$blk" \
  && grep -q "GA_SQL_FILE: 'scripts/db/grant-assertions.sql'" <<<"$blk" && grep -q "GA_PIN_FILE: 'scripts/db/grant-assertions.sha256'" <<<"$blk" \
  && [ "$(grep -cE '^[[:space:]]+(POST|GA)_(SQL|PIN)_FILE:' "$Y")" = 4 ] \
  && ok "releasePrechecks step env pins POST_/GA_ SQL and pin files (dayA-post), and nothing else maps them" || ko "dayA-post env pins"
# dayB-post / dayC-w3t-verify: the CAR, W3T and VALIDATE pins are quoted literals on the releasePrechecks step only.
grep -q "CAR_SQL_FILE: 'scripts/db/dayc/check-app-role@3e4ad07a-strict-followup.sql'" <<<"$blk" && grep -q "CAR_PIN_FILE: 'scripts/db/dayc/check-app-role@3e4ad07a-strict-followup.sha256'" <<<"$blk" \
  && grep -q "W3T_SQL_FILE: 'scripts/db/dayc/w3t-verify-1036.sql'" <<<"$blk" && grep -q "W3T_PIN_FILE: 'scripts/db/dayc/w3t-verify-1036.sha256'" <<<"$blk" \
  && grep -q "VALIDATE_SQL_FILE: 'scripts/db/dayc/validate-prechecks.sql'" <<<"$blk" && grep -q "VALIDATE_PIN_FILE: 'scripts/db/dayc/validate-prechecks.sha256'" <<<"$blk" \
  && [ "$(grep -cE '^[[:space:]]+(CAR|W3T|VALIDATE)_(SQL|PIN)_FILE:' "$Y")" = 6 ] \
  && ! grep -qE '^[[:space:]]+(D3_DAYB_POST_API_LOGIN|PINNED_[A-Z0-9_]+|RO_STATEMENT_TIMEOUT):' "$Y" \
  && ok "releasePrechecks step env pins CAR_/W3T_/VALIDATE_ SQL and pin files, nothing else maps them, no constant has an env seam" || ko "dayB-post/dayC env pins"
grep -q "PG_SERVER: 'postgres-cl-arggonstores'" <<<"$blk"   && grep -q "PG_DATABASE: 'stores'" <<<"$blk"   && grep -q "AZURE_RESOURCE_GROUP: 'ArggonStoresProd'" <<<"$blk"   && grep -q "PGSSLMODE: 'verify-full'" <<<"$blk"   && grep -q "PGSSLROOTCERT: 'system'" <<<"$blk"   && grep -q "AZ: 'az'" <<<"$blk" && grep -q "PSQL: 'psql'" <<<"$blk"   && ok "releasePrechecks step env pins host, db, ssl, tools and the resource group"   || ko "releasePrechecks step env pins"
! grep -qE 'PG_SERVER: *\$\(PG_SERVER\)|PG_DATABASE: *\$\(PG_DATABASE\)' <<<"$blk"   && ok "releasePrechecks host/db pins are literals (not variable-group mappings)"   || ko "releasePrechecks host/db must not come from the variable group"
# Day C admin step / Legal #1299 condition 3 / Security #1299 P2-2: never call public
# self-signup, never set or toggle either gate key (any letter case, even briefly),
# and never record draft agreement acceptances. #1305 renames the switch to
# MerchantAgreement__Published; the old SelfSignupEnabled key must not be set either.
# Mentions in comments or the login-failure message are allowed; an assignment
# (Name= / Name = / colon form) in any executable line is not.
# Reviewer I4: scan scripts/deploy/*.sh, azure-pipelines.yml, AppHost and infra
# (a helper, pipeline, or bicep/env assignment must not flip either key either).
# [:=] also catches YAML/JSON "Key: value" forms in those extra trees.
grep -vE '^[[:space:]]*#' "$DPS" | grep -qE 'https://.*/api/stores/register'   && ko "deploy-prod.sh must not POST /api/stores/register"   || ok "deploy-prod.sh does not POST /api/stores/register"
gate_assign=0
gate_pat='merchantagreement__(selfsignupenabled|published)[[:space:]]*[:=]|merchantagreement:(selfsignupenabled|published)[[:space:]]*[:=]'
gate_files=("$ROOT/scripts/deploy/"*.sh "$ROOT/azure-pipelines.yml")
while IFS= read -r -d '' _f; do
  gate_files+=("$_f")
done < <(find "$ROOT/aspire" "$ROOT/infra" -type f ! -path '*/bin/*' ! -path '*/obj/*' -print0 2>/dev/null)
for _f in "${gate_files[@]}"; do
  [ -f "$_f" ] || continue
  if grep -vE '^[[:space:]]*(#|//)' "$_f" | grep -qiE "$gate_pat"; then
    echo "FAIL ${_f#"$ROOT"/} assigns MerchantAgreement__SelfSignupEnabled or MerchantAgreement__Published (any case)"
    gate_assign=1
  fi
done
[ "$gate_assign" = 0 ] && ok "no scripts/deploy/*.sh, azure-pipelines.yml, AppHost or infra sets or toggles MerchantAgreement__SelfSignupEnabled or MerchantAgreement__Published (any letter case, Security #1299 P2-2 / #1305; Reviewer I4)"   || ko "deploy scripts, azure-pipelines.yml, AppHost and infra must not set or toggle MerchantAgreement__SelfSignupEnabled or MerchantAgreement__Published in any letter case (Security #1299 P2-2 / #1305)"
grep -vE '^[[:space:]]*#' "$DPS" | grep -qE 'acceptTerms|acceptDpa|RecordSignupAcceptance'   && ko "deploy-prod.sh must not send acceptTerms/acceptDpa or record agreement acceptances"   || ok "deploy-prod.sh does not record Merchant Agreement / Terms / DPA acceptances (Legal #1299 condition 3)"
# Reviewer L2 / Security P3-1, P3-3: password off the command line; temp file unlinked on any exit.
grep -q -- '--data-binary @-' "$DPS" && ! grep -vE '^[[:space:]]*#' "$DPS" | grep -qE -- '--arg p "\$ADMIN_PASSWORD"|curl .*-d "\$body"|curl .*--data "\$body"'   && grep -q 'password:env.ADMIN_PASSWORD' "$DPS"   && ok "login sends the admin password via jq env + --data-binary @- (never on the command line)"   || ko "login must use jq env.ADMIN_PASSWORD and --data-binary @-, not --arg p or curl -d \"$body\""
grep -q 'mktemp "$_login_dir/deploy-admin-login.XXXXXX"' "$DPS" && grep -q "trap '_login_cleanup' EXIT" "$DPS"   && grep -q 'rm -f "${_login_file:-}"' "$DPS" && grep -q 'Admin login request failed (curl rc' "$DPS"   && grep -q -- '--connect-timeout 5 --max-time 15' "$DPS"   && ok "login temp file is unlinked by an EXIT trap and on curl failure; login curl has --connect-timeout and --max-time"   || ko "login temp file must have an EXIT trap and be removed when curl fails; login curl must have --connect-timeout and --max-time"

echo "deploy-gates-yaml check: $pass passed, $fail failed"
[ "$fail" = 0 ]
