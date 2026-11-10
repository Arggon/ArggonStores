#!/usr/bin/env bash
# Hermetic tests for the zero-percent API rollout (docs/runbooks/public-origin.md "Zero-percent API
# rollout"): scripts/deploy/api-revision-rollout.sh on its own, and the deploy-prod.sh flow around
# it (current revision read before migrations, label smokes at 0%, traffic shift only on success,
# DRY_RUN never touches traffic). Fake az, dotnet, aspire, curl, npm and swa on PATH; no network,
# no Azure. aspire exits 0 here; the fake `dotnet publish` (the SPA publish right after the API
# smokes) exits 43, so 43 = every API smoke and the shift passed.
#   scripts/tests/api-revision-rollout.test.sh [repo-root]
# No `set -e`: every case runs, failures are listed, exit 1 if any failed. Needs bash and jq.
set -uo pipefail
ROOT="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
fail=0; pass=0
OLD=api--0000041; NEW=api--0000042
FQDN=api.ashypebble-004eaa31.brazilsouth.azurecontainerapps.io
LBL=api---rel.ashypebble-004eaa31.brazilsouth.azurecontainerapps.io
SWAH=lively-rock-0b3899b0f.7.azurestaticapps.net
D=api.arggonstores.com; C=api.arggonstores.com-acaenvzt-261110024134
LAST="$(cd "$ROOT/src/api/ArggonStores.Infrastructure/Migrations" && ls [0-9]*_*.cs | grep -v Designer | sed 's/\.cs$//' | sort | tail -n 1)"
OID="11111111-2222-3333-4444-555555555555"
payload="$(printf '{"oid":"%s","aud":"https://ossrdbms-aad.database.windows.net"}' "$OID" | base64 | tr -d '=\n' | tr '/+' '_-')"
TOKEN="eyJhbGciOiJSUzI1NiJ9.${payload}.sig"
mkdir -p "$T/bin" "$T/tmp"

# Fake az. Traffic state lives in $STATE (shifted after `ingress traffic set`). Knobs:
#   CURRENT (revision list at 100%), LATEST (new revision), PRE_NEW_W/PRE_OLD_W (weights after
#   deploy), POST_NEW_W/POST_OLD_W (after the shift), LABEL_ON (rel on the new revision: 1/0),
#   BOUND_HOSTS, BOUND_AFTER (hostname list once aspire ran), LIST_EXIT, SET_EXIT.
cat > "$T/bin/az" <<SH
#!/usr/bin/env bash
echo "az \$*" >> "\$LOG"
q="\$*"
shifted() { [ -e "\$STATE/shifted" ]; }
case "\$q" in
  "account get-access-token"*) echo "$TOKEN"; exit 0 ;;
  "postgres flexible-server microsoft-entra-admin list"*) echo arggonstores-prod-deploy; exit 0 ;;
  "account show"*) echo '{}'; exit 0 ;;
  "staticwebapp show"*) echo "$SWAH"; exit 0 ;;
  "containerapp hostname list"*)
    if [ -e "\$STATE/deployed" ] && [ -n "\${BOUND_AFTER+x}" ]; then printf '%s' "\$BOUND_AFTER"; else printf '%s' "\${BOUND_HOSTS:-}"; fi; exit 0 ;;
  "containerapp revision list"*) [ "\${LIST_EXIT:-0}" = 0 ] || exit "\$LIST_EXIT"; printf '%s\n' \${CURRENT-$OLD}; exit 0 ;;
  "containerapp revision label add"*) : > "\$STATE/labelled"; exit 0 ;;
  "containerapp ingress traffic set"*) [ "\${SET_EXIT:-0}" = 0 ] || exit "\$SET_EXIT"; : > "\$STATE/shifted"; exit 0 ;;
  "containerapp ingress traffic show"*)
    if [ "\${LABEL_ON:-1}" = 1 ] || [ -e "\$STATE/labelled" ]; then
      printf '[{"revisionName":"%s","weight":100},{"latestRevision":true,"weight":0,"label":"rel"}]\n' "\${CURRENT-$OLD}"
    else printf '[{"revisionName":"%s","weight":100},{"latestRevision":true,"weight":0}]\n' "\${CURRENT-$OLD}"; fi; exit 0 ;;
  "containerapp revision show"*"trafficWeight"*)
    case "\$q" in
      *"--revision \${LATEST-$NEW} "*) if shifted; then echo "\${POST_NEW_W-100}"; else echo "\${PRE_NEW_W-0}"; fi ;;
      *) if shifted; then echo "\${POST_OLD_W-0}"; else echo "\${PRE_OLD_W-100}"; fi ;;
    esac; exit 0 ;;
  "containerapp revision show"*) printf 'true\nHealthy\nProvisioned\nRunning\n'; exit 0 ;;
  "containerapp show"*"FallbackEnabled"*) echo ""; exit 0 ;;
  "containerapp show"*"[properties.latestRevisionName, properties.latestReadyRevisionName]"*) printf '%s\n%s\n' "\${LATEST-$NEW}" "\${LATEST-$NEW}"; exit 0 ;;
  "containerapp show"*"properties.latestRevisionName"*) echo "\${LATEST-$NEW}"; exit 0 ;;
  "containerapp show"*"ingress.fqdn"*) echo "$FQDN"; exit 0 ;;
  "containerapp show"*) echo '{}'; exit 0 ;;
  "containerapp job start"*) echo db-scripts-abc12; exit 0 ;;
  "containerapp job execution show"*) echo Succeeded; exit 0 ;;
  "containerapp job show"*) echo db-scripts; exit 0 ;;
esac
echo "UNEXPECTED az \$q" >> "\$LOG"; exit 9
SH
cat > "$T/bin/dotnet" <<'SH'
#!/usr/bin/env bash
echo "dotnet $*" >> "$LOG"
case "$1 $2 $3" in
  "ef migrations list") printf '%s\n' "$LIST_STDOUT"; exit 0 ;;
  "publish "*) echo "SPA_PUBLISH" >> "$LOG"; exit 43 ;;
esac
exit 0
SH
printf '#!/usr/bin/env bash\necho "ASPIRE_DEPLOY $*" >> "$LOG"\nenv | grep -E "^Parameters__(api-previous-revision|api-custom-domain)=" | sed "s/^/ASPIRE_ENV /" >> "$LOG"\n: > "$STATE/deployed"\nexit 0\n' > "$T/bin/aspire"
for t in npm swa; do printf '#!/usr/bin/env bash\necho "%s $*" >> "$LOG"\n' "$t" > "$T/bin/$t"; done
# Fake curl: answers each smoke by URL. LABEL_FAIL=1 makes every request to the label host fail,
# POST_SHIFT_FAIL=1 makes FQDN health fail once traffic has shifted.
cat > "$T/bin/curl" <<'SH'
#!/usr/bin/env bash
out=""; dump=""; prev=""; hdr=0; url=""; origin=""; method=GET; wcode=0
for a in "$@"; do
  [ "$prev" = "-o" ] && out="$a"; [ "$prev" = "-D" ] && dump="$a"; [ "$prev" = "-X" ] && method="$a"
  [ "$prev" = "-w" ] && wcode=1
  [ "$prev" = "-H" ] && [ "$a" = "@-" ] && hdr=1
  [ "$prev" = "-H" ] && case "$a" in Origin:*) origin="${a#Origin: }" ;; esac
  case "$a" in https://*) url="$a" ;; esac
  prev="$a"
done
echo "curl $method $url" >> "$LOG"
[ "$hdr" = 1 ] && cat >/dev/null
host="${url#https://}"; host="${host%%/*}"; path="/${url#https://*/}"
if { [ "${LABEL_FAIL:-}" = 1 ] && [ "$host" = "$LBL_HOST" ]; } \
   || { [ "${POST_SHIFT_FAIL:-}" = 1 ] && [ -e "$STATE/shifted" ] && [ "$host" = "$FQDN_HOST" ]; }; then
  [ "$wcode" = 1 ] && printf '503'; exit 22
fi
body=""; code=200
case "$method $path" in
  "OPTIONS /") printf 'HTTP/1.1 204 No Content\r\nAccess-Control-Allow-Origin: %s\r\n\r\n' "$origin"; exit 0 ;;
  "POST /api/auth/login") printf '{"accessToken":"tok"}'; exit 0 ;;
  "POST /api/stores/register") code=201 ;;
  "POST /api/webhooks/mercadopago"*) code=403 ;;
  "GET /api/products"*) if [ "$hdr" = 1 ]; then body='{"items":[]}'; else code=401; fi ;;
  "GET /health/ready") body='{"status":"Healthy","entries":{"mercado_pago":{"status":"Healthy"}}}' ;;
  "GET /api/stores/settings/mercadopago/oauth/callback") code=302 ;;
  *) body='Healthy' ;;
esac
[ -n "$out" ] && [ "$out" != /dev/null ] && printf '%s' "$body" > "$out"
if [ -n "$dump" ]; then
  if [ "$code" = 302 ]; then printf 'HTTP/1.1 302 Found\r\nLocation: https://x/inventory/store-settings?oauth=error\r\n\r\n' > "$dump"
  else printf 'HTTP/1.1 %s OK\r\nStrict-Transport-Security: max-age=31536000; includeSubDomains\r\n\r\n' "$code" > "$dump"; fi
fi
if [ "$wcode" = 1 ]; then printf '%s' "$code"; elif [ -z "$out" ]; then printf '%s' "$body"; fi
exit 0
SH
chmod +x "$T/bin/"*

ok() { pass=$((pass+1)); echo "ok   $1"; }
ko() { fail=$((fail+1)); echo "FAIL $1"; sed 's/^/     /' "$T/out"; }
check() { # name expected-exit actual-exit [grep-must] [grep-must-not]
  local good=1
  [ "$2" = "$3" ] || good=0
  [ -z "${4:-}" ] || grep -qE -- "$4" "$T/out" || good=0
  [ -z "${5:-}" ] || ! grep -qE -- "$5" "$T/out" || good=0
  [ $good = 1 ] && ok "$1" || ko "$1 (exit $3, want $2)"
}
reset() { : > "$T/log"; rm -rf "$T/state"; mkdir -p "$T/state"; }
# The helper on its own.
rr() { reset; (cd "$ROOT" && env -i PATH="$T/bin:/usr/bin:/bin" LOG="$T/log" STATE="$T/state" AZURE_RESOURCE_GROUP=rg "${@:2}" \
  bash scripts/deploy/api-revision-rollout.sh $1) >"$T/stdout" 2>&1; local rc=$?; cat "$T/stdout" "$T/log" > "$T/out"; echo $rc; }
# The whole deploy-prod.sh run (explicit local deploy, migrations acknowledged + verified).
dp() { reset; (cd "$ROOT" && env -i PATH="$T/bin:/usr/bin:/bin" LOG="$T/log" STATE="$T/state" TMPDIR="$T/tmp" \
  LBL_HOST="$LBL" FQDN_HOST="$FQDN" LIST_STDOUT="$LAST" DEPLOY_ENV=local MIGRATIONS_APPLIED=yes SMOKE_POLL_SECONDS=0 \
  AZURE_RESOURCE_GROUP=rg AZURE_SUBSCRIPTION_ID=s AZURE_LOCATION=l MERCADOPAGO_REDIRECT_URI= \
  JWT_SECRET=j MERCADOPAGO_CLIENT_ID=a MERCADOPAGO_CLIENT_SECRET=b MERCADOPAGO_PLATFORM_ACCESS_TOKEN=c MERCADOPAGO_WEBHOOK_SECRET=d ADMIN_USERNAME=e ADMIN_PASSWORD=f ADMIN_ROLE=g \
  "$@" bash scripts/deploy/deploy-prod.sh) >"$T/stdout" 2>&1; local rc=$?; cat "$T/stdout" "$T/log" > "$T/out"; echo $rc; }
# Order checks read the shims' call log only (one line per az/curl/aspire call, in call order).
first() { grep -nE -- "$1" "$T/log" | head -1 | cut -d: -f1; }
lastl() { grep -nE -- "$1" "$T/log" | tail -1 | cut -d: -f1; }
SET='^az containerapp ingress traffic set'

# --- api-revision-rollout.sh
rc=$(rr current); check "helper current: the one revision at 100%" 0 "$rc" "^$OLD\$"
grep -q 'revision list -g rg -n api --query \[?properties.active && properties.trafficWeight==`100`\].name -o tsv' "$T/out" && ok "helper current: read-only revision list" || ko "helper current: revision list query"
rc=$(rr current "CURRENT=$OLD api--0000040"); check "helper current: two revisions at 100% -> fails" 1 "$rc" 'has 2 active revisions at 100%'
rc=$(rr current CURRENT=); check "helper current: none at 100% -> fails" 1 "$rc" 'has 0 active revisions'
rc=$(rr current 'CURRENT=web--1'); check "helper current: unexpected name shape -> fails" 1 "$rc" 'unexpected shape'
rc=$(rr current LIST_EXIT=3); check "helper current: az error -> fails" 1 "$rc" 'Could not list the revisions'
rc=$(rr "label $OLD"); check "helper label: split 100/0 with rel on the new revision -> prints it" 0 "$rc" "^$NEW\$" 'label add|traffic set'
rc=$(rr "label $OLD" LABEL_ON=0); check "helper label: missing label -> label add on the new revision only" 0 "$rc" "revision label add -g rg -n api --label rel --revision $NEW --yes" 'traffic set'
rc=$(rr "label $OLD" PRE_NEW_W=100 PRE_OLD_W=0); check "helper label: new revision already at 100% -> fails, no change" 1 "$rc" 'not split previous=100 / new=0' '^az containerapp (revision label add|ingress traffic set)'
rc=$(rr "label $OLD" LATEST=$OLD); check "helper label: no new revision -> fails" 1 "$rc" 'created no new api revision' 'traffic set'
rc=$(rr "label bad;name"); check "helper label: invalid previous revision -> usage error" 2 "$rc" 'not an api revision name' 'az '
rc=$(rr "shift $NEW $OLD"); check "helper shift: rel=100, previous=0, verified" 0 "$rc" "ingress traffic set -g rg -n api --label-weight rel=100 --revision-weight $OLD=0 -o none"
rc=$(rr "shift $NEW $OLD" POST_NEW_W=50 POST_OLD_W=50); check "helper shift: weights not 100/0 afterwards -> fails with the rollback command" 1 "$rc" "--revision-weight $OLD=100 $NEW=0"
rc=$(rr "shift $NEW $OLD" SET_EXIT=1); check "helper shift: az error -> fails with the rollback command" 1 "$rc" 'Traffic shift to .* failed'
rc=$(rr "shift $NEW $NEW"); check "helper shift: same revision twice -> usage error" 2 "$rc" 'same' 'traffic set'
rc=$(rr nope); check "helper: unknown command -> usage" 2 "$rc" 'usage'

# --- deploy-prod.sh flow
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=True); check "flow: label smokes pass -> traffic shifted, SPA publish reached" 43 "$rc" "Traffic shifted: $NEW=100%, $OLD=0%"
check "flow: AppHost gets api-previous-revision = the revision at 100% before the deploy" 43 "$rc" "^ASPIRE_ENV Parameters__api-previous-revision=$OLD\$"
[ "$(first 'revision list')" -lt "$(first 'ASPIRE_DEPLOY')" ] && ok "flow: current revision read before aspire deploy" || ko "flow: current revision read before aspire deploy"
check "flow: API smokes hit the label URL" 43 "$rc" "^curl POST https://$LBL/api/auth/login\$"
for p in /health/ready /health/live /api/stores/register /api/products /api/webhooks/mercadopago /api/stores/settings/mercadopago/oauth/callback /health; do
  n="$(first "^curl [A-Z]+ https://$LBL$p")"; s="$(first "$SET")"
  [ -n "$n" ] && [ -n "$s" ] && [ "$n" -lt "$s" ] && ok "flow: $p smoked on the label URL before the shift" || ko "flow: $p on the label URL before the shift"
done
[ "$(lastl "https://$LBL")" -lt "$(first "$SET")" ] && ok "flow: no label-URL request after the shift" || ko "flow: label requests after the shift"
[ "$(first "^curl GET https://$FQDN/health/ready")" -gt "$(first "$SET")" ] && ok "flow: public FQDN smoked only after the shift" || ko "flow: FQDN smoked before the shift"
check "flow: OAuth callback + webhook re-smoked on the FQDN after the shift" 43 "$rc" "^curl POST https://$FQDN/api/webhooks/mercadopago\$"
check "flow: ingress never disabled, no revision deactivated" 43 "$rc" '' 'ingress disable|revision deactivate|revision-mode|UNEXPECTED az'
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=True LABEL_FAIL=1); check "flow: label smoke fails -> exit non-zero, traffic NOT shifted" 22 "$rc" 'traffic NOT shifted, api--0000041 keeps 100%' "$SET|SPA_PUBLISH"
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=True PRE_NEW_W=100 PRE_OLD_W=0); check "flow: new revision got traffic at deploy -> stops before any smoke or shift" 1 "$rc" 'not split previous=100 / new=0' "$SET|https://$LBL/api"
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=True LABEL_ON=0); check "flow: label missing after deploy -> added, then smoke + shift" 43 "$rc" "revision label add .*--revision $NEW"
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=True POST_SHIFT_FAIL=1); check "flow: public smoke fails after the shift -> exit non-zero with the rollback command" 22 "$rc" "Roll back now: az containerapp ingress traffic set -g rg -n api --revision-weight $OLD=100 $NEW=0" 'SPA_PUBLISH'
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=True "CURRENT=$OLD api--0000040"); check "flow: current revision ambiguous -> stops before migrations and aspire" 1 "$rc" 'has 2 active revisions' 'ASPIRE_DEPLOY|migrations list'
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=True DRY_RUN=1); check "flow: DRY_RUN reads the current revision but never changes traffic" 0 "$rc" "DRY RUN: a real run would add the new api revision at 0% \\(label rel\\) beside $OLD" '^az containerapp (ingress traffic set|revision label add)|ASPIRE_DEPLOY'
rc=$(dp API_REVISION_ROLLOUT=yes); check "flow: unknown API_REVISION_ROLLOUT -> stops before anything changes" 1 "$rc" "API_REVISION_ROLLOUT must be 'labeled' or 'off'" 'ASPIRE_DEPLOY|revision list'
for off in "" off '$(API_REVISION_ROLLOUT)'; do
  rc=$(dp "API_REVISION_ROLLOUT=$off"); check "flow: rollout '$off' -> direct: no revision lookup, no traffic change, smokes on the FQDN" 43 "$rc" "^curl POST https://$FQDN/api/auth/login\$" "api-previous-revision|^az containerapp (revision list|ingress traffic|revision label add)|https://$LBL"
done
# #1268 guard + binding: hostname list before the deploy, after it and after the shift.
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=True BOUND_HOSTS=$D API_CUSTOM_DOMAIN=$D API_CUSTOM_DOMAIN_CERTIFICATE=$C); check "flow + custom domain: binding kept, checked after deploy and after the shift" 43 "$rc" "Custom domain $D still bound after the traffic shift"
[ "$(grep -c 'containerapp hostname list' "$T/log")" = 3 ] && ok "flow + custom domain: hostname list before, after deploy, after the shift" || ko "flow + custom domain: hostname list count"
check "flow + custom domain: AppHost still gets the domain" 43 "$rc" "^ASPIRE_ENV Parameters__api-custom-domain=$D\$"
[ "$(first "^curl GET https://$D/health/live")" -gt "$(first "$SET")" ] && ok "flow + custom domain: custom domain smoked after the shift" || ko "flow + custom domain: custom domain smoked before the shift"
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=True BOUND_HOSTS=$D BOUND_AFTER= API_CUSTOM_DOMAIN=$D API_CUSTOM_DOMAIN_CERTIFICATE=$C); check "flow + custom domain: binding gone after deploy -> fails before any smoke" 1 "$rc" "$D is no longer bound" "$SET|https://$LBL/api"
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=True BOUND_HOSTS=$D); check "flow: #1268 guard still stops a deploy that would drop the binding" 1 "$rc" "would REMOVE: $D" 'ASPIRE_DEPLOY|revision list'

# Architect M1: labeled alone holds at 0% (no shift); the shift is a separate opt-in.
rc=$(dp API_REVISION_ROLLOUT=labeled); check "hold: labeled without apiTrafficShift -> label smokes, no traffic change, SPA publish reached" 43 "$rc" "HOLDING at 0% \\($NEW at 0% behind label rel, $OLD keeps 100%\\)" "$SET|Traffic shifted"
check "hold: prints the separate cutover command and the undo" 43 "$rc" "Cutover \\(separate go/no-go, not done by this run\\): AZURE_RESOURCE_GROUP=rg scripts/deploy/api-revision-rollout.sh shift $NEW $OLD"
check "hold: API smokes ran on the label URL" 43 "$rc" "^curl POST https://$LBL/api/auth/login\$"
check "hold: the public FQDN is not re-smoked as the new code (no shift)" 43 "$rc" '' "^curl GET https://$FQDN/health/ready\$"
check "hold: ingress never disabled, no revision deactivated" 43 "$rc" '' 'ingress disable|revision deactivate|revision-mode|UNEXPECTED az'
rc=$(dp API_REVISION_ROLLOUT=labeled LABEL_FAIL=1); check "hold: label smoke fails -> exit non-zero, traffic NOT shifted" 22 "$rc" 'traffic NOT shifted, api--0000041 keeps 100%' "$SET|SPA_PUBLISH|HOLDING"
for f in False false '$(API_TRAFFIC_SHIFT)' ''; do
  rc=$(dp API_REVISION_ROLLOUT=labeled "API_TRAFFIC_SHIFT=$f"); check "hold: API_TRAFFIC_SHIFT '$f' = no shift" 43 "$rc" 'HOLDING at 0%' "$SET"
done
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=true); check "shift: lowercase true also opts in" 43 "$rc" "Traffic shifted: $NEW=100%, $OLD=0%"
rc=$(dp API_REVISION_ROLLOUT=labeled BOUND_HOSTS=$D API_CUSTOM_DOMAIN=$D API_CUSTOM_DOMAIN_CERTIFICATE=$C); check "hold + custom domain: binding checked after deploy, still serving on the old revision" 43 "$rc" 'HOLDING at 0%' "$SET"
[ "$(grep -c 'containerapp hostname list' "$T/log")" = 2 ] && ok "hold + custom domain: hostname list before and after deploy (no shift)" || ko "hold + custom domain: hostname list count"
rc=$(dp API_REVISION_ROLLOUT=labeled DRY_RUN=1); check "hold: DRY_RUN plan says hold" 0 "$rc" "after the label smokes: hold at 0% \\($OLD keeps 100%\\)" '^az containerapp (ingress traffic set|revision label add)|ASPIRE_DEPLOY'
for off in "" off; do
  rc=$(dp "API_REVISION_ROLLOUT=$off" API_TRAFFIC_SHIFT=True); check "shift without labeled ('$off') -> stops before anything changes" 1 "$rc" 'API_TRAFFIC_SHIFT=true needs API_REVISION_ROLLOUT=labeled' 'ASPIRE_DEPLOY|revision list|migrations list'
done
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=yes); check "invalid API_TRAFFIC_SHIFT -> stops before anything changes" 1 "$rc" 'API_TRAFFIC_SHIFT must be true or false' 'ASPIRE_DEPLOY|revision list'
echo "api-revision-rollout harness: $pass passed, $fail failed"
[ "$fail" = 0 ]
