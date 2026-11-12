#!/usr/bin/env bash
# Hermetic tests for the zero-percent API rollout (docs/runbooks/public-origin.md "Zero-percent API
# rollout"): scripts/deploy/api-revision-rollout.sh on its own, and the deploy-prod.sh flow around
# it (current revision read before migrations, label smokes at 0%, traffic shift only on success,
# DRY_RUN never touches traffic), and the Day C pipeline cutover (API_REVISION_ROLLOUT=cutover). Fake az, dotnet, aspire,
# curl, npm, swa and sleep on PATH; no network, no Azure. aspire exits 0 here; the fake `dotnet
# publish` (the SPA publish) exits 43 unless SPA_OK=1, so 43 = every API smoke (and the shift)
# passed and the SPA publish was reached.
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
HEAD_SHA="$(git -C "$ROOT" rev-parse HEAD)"
# drop-entry (ingress fallback): the app as `az rest` GET returns it after a shift + failed retire.
# Has a secret VALUE so the tests can prove it never reaches the output or the PATCH body.
APP_ID=/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg/providers/Microsoft.App/containerApps/api
APP_JSON0='{"id":"'$APP_ID'","properties":{"provisioningState":"Succeeded","latestRevisionName":"'$NEW'","configuration":{"activeRevisionsMode":"Multiple","secrets":[{"name":"jwt-secret","value":"SEKRET-VALUE-123"}],"registries":[{"server":"x.azurecr.io","identity":"/id/x"}],"ingress":{"external":true,"targetPort":8080,"transport":"Auto","customDomains":[{"name":"api.arggonstores.com","bindingType":"SniEnabled","certificateId":"/certs/c"}],"traffic":[{"revisionName":"'$NEW'","weight":100},{"revisionName":"'$OLD'","weight":0},{"latestRevision":true,"weight":0}]}},"template":{"containers":[{"name":"api","image":"img:1","env":[{"name":"ARGGON_RELEASE_COMMIT","value":"'$HEAD_SHA'"}]}]}}}'
HOSTS0='[{"name":"api.arggonstores.com","bindingType":"SniEnabled","certificateId":"/certs/c"}]'

# Fake az. Traffic state lives in $STATE (shifted after `ingress traffic set`, labelled after
# `revision label add`). Knobs: CURRENT (revision list at 100%), ACTIVE (active revisions; default
# current + new), LATEST (new revision), LATEST_NAME (containerapp show latestRevisionName; default
# LATEST), PRE_NEW_W/PRE_OLD_W (weights after deploy), POST_NEW_W/POST_OLD_W (after the shift),
# LABEL_AT (where rel is before any label add: latest = the AppHost's latestRevision entry, name =
# pinned to the new revision, other = pinned to api--0000043, none), NEW_HEALTH, HELD_COMMIT
# (ARGGON_RELEASE_COMMIT on a revision; default this checkout's HEAD), SERVING_REV/SERVING_W (one
# more revision with that weight), DEACT_STDIN (deactivate reads stdin), BOUND_HOSTS,
# BOUND_AFTER (hostname list once aspire ran), LIST_EXIT, SET_EXIT, DEACT_EXIT.
cat > "$T/bin/az" <<SH
#!/usr/bin/env bash
echo "az \$*" >> "\$LOG"
q="\$*"
shifted() { [ -e "\$STATE/shifted" ]; }
case "\$q" in
  "rest "*) exec "\$(dirname "\$0")/az-rest" "\$@" ;;
  "account get-access-token"*) echo "$TOKEN"; exit 0 ;;
  "postgres flexible-server microsoft-entra-admin list"*) echo arggonstores-prod-deploy; exit 0 ;;
  "account show"*) echo '{}'; exit 0 ;;
  "staticwebapp secrets list"*) echo fake-swa-key; exit 0 ;;
  "staticwebapp show"*) echo "$SWAH"; exit 0 ;;
  "staticwebapp hostname list"*) exit 0 ;;
  "containerapp hostname list"*"-o json"*) printf '%s' "\${HOSTS_JSON-[]}"; exit 0 ;;
  "containerapp hostname list"*)
    if [ -e "\$STATE/deployed" ] && [ -n "\${BOUND_AFTER+x}" ]; then printf '%s' "\$BOUND_AFTER"; else printf '%s' "\${BOUND_HOSTS:-}"; fi; exit 0 ;;
  "containerapp revision list"*"trafficWeight"*) [ "\${LIST_EXIT:-0}" = 0 ] || exit "\$LIST_EXIT"; printf '%s\n' \${CURRENT-$OLD}; exit 0 ;;
  "containerapp revision list"*) printf '%s\n' \${ACTIVE-\${CURRENT-$OLD} \${LATEST-$NEW}} | { if [ -s "\$STATE/deact" ] && [ -n "\${DEACT_TRACK:-}" ]; then grep -vxF -f "\$STATE/deact"; else cat; fi; }; exit 0 ;;
  "containerapp revision label add"*) : > "\$STATE/labelled"; exit 0 ;;
  "containerapp revision label remove"*) rm -f "\$STATE/labelled"; exit 0 ;;
  "containerapp revision deactivate"*)
    # DEACT_STDIN=1: this az reads stdin (Security N1); anything it gets is logged as ATE.
    if [ -n "\${DEACT_STDIN:-}" ] && IFS= read -r -t 1 eaten; then echo "ATE \$eaten" >> "\$LOG"; fi
    [ "\${DEACT_EXIT:-0}" = 0 ] || exit "\$DEACT_EXIT"
    [ -n "\${DEACT_NOOP:-}" ] || printf '%s\n' "\${q##*--revision }" | cut -d' ' -f1 >> "\$STATE/deact"; exit 0 ;;
  "containerapp ingress traffic set"*) [ "\${SET_EXIT:-0}" = 0 ] || exit "\$SET_EXIT"; : > "\$STATE/shifted"; exit 0 ;;
  "containerapp ingress traffic show"*)
    at="\${LABEL_AT:-latest}"; [ -e "\$STATE/labelled" ] && at=name
    case "\$at" in
      latest) printf '[{"revisionName":"%s","weight":100},{"latestRevision":true,"weight":0,"label":"rel"}]\n' "\${CURRENT-$OLD}" ;;
      name) printf '[{"revisionName":"%s","weight":100},{"latestRevision":true,"weight":0},{"revisionName":"%s","weight":0,"label":"rel"}]\n' "\${CURRENT-$OLD}" "\${LATEST-$NEW}" ;;
      other) printf '[{"revisionName":"%s","weight":100},{"latestRevision":true,"weight":0},{"revisionName":"api--0000043","weight":0,"label":"rel"}]\n' "\${CURRENT-$OLD}" ;;
      *) printf '[{"revisionName":"%s","weight":100},{"latestRevision":true,"weight":0}]\n' "\${CURRENT-$OLD}" ;;
    esac; exit 0 ;;
  "containerapp revision show"*"ARGGON_RELEASE_COMMIT"*) echo "\${HELD_COMMIT-$HEAD_SHA}"; exit 0 ;;
  "containerapp revision show"*"trafficWeight"*)
    case "\$q" in
      *"--revision \${SERVING_REV:-none} "*) echo "\${SERVING_W-0}" ;;
      *"--revision \${LATEST-$NEW} "*) if shifted; then echo "\${POST_NEW_W-100}"; else echo "\${PRE_NEW_W-0}"; fi ;;
      *) if shifted; then echo "\${POST_OLD_W-0}"; else echo "\${PRE_OLD_W-100}"; fi ;;
    esac; exit 0 ;;
  "containerapp revision show"*) printf 'true\n%s\nProvisioned\nRunning\n' "\${NEW_HEALTH:-Healthy}"; exit 0 ;;
  "containerapp show"*"FallbackEnabled"*) echo ""; exit 0 ;;
  "containerapp show"*"[properties.latestRevisionName, properties.latestReadyRevisionName]"*) printf '%s\n%s\n' "\${LATEST-$NEW}" "\${LATEST-$NEW}"; exit 0 ;;
  "containerapp show"*"properties.latestRevisionName"*) echo "\${LATEST_NAME-\${LATEST-$NEW}}"; exit 0 ;;
  "containerapp show"*"ingress.fqdn"*) echo "$FQDN"; exit 0 ;;
  "containerapp show -g rg -n api --query id -o tsv") echo "\${APP_ID-$APP_ID}"; exit 0 ;;
  "containerapp show -g rg -n api -o json") if [ -n "\${SHOW_JSON:-}" ]; then printf '%s' "\$SHOW_JSON"; else printf '%s' "\${APP_JSON:-\$APP_JSON0}" | jq '.properties.configuration.secrets |= map({name})'; fi; exit 0 ;;
  "containerapp show"*) echo '{}'; exit 0 ;;
  "containerapp job start"*) echo db-scripts-abc12; exit 0 ;;
  "containerapp job execution show"*) echo Succeeded; exit 0 ;;
  "containerapp job show"*) echo db-scripts; exit 0 ;;
esac
echo "UNEXPECTED az \$q" >> "\$LOG"; exit 9
SH
# Fake `az rest` for drop-entry. App state in $STATE/app.json (from APP_JSON, default APP_JSON0).
# PROV: provisioningState answers in turn (space-separated, the last repeats; default Succeeded).
# GET_EXIT/PATCH_EXIT: fail that call. PATCH_SIDE: the PATCH also changes something else
# (domains, template, secret, revision). The PATCH body is kept in $STATE/patch.json.
cat > "$T/bin/az-rest" <<'SH'
#!/usr/bin/env bash
m=""; q=""; body=""; p=""
for a in "$@"; do case "$p" in --method) m="$a" ;; --query) q="$a" ;; --body) body="${a#@}" ;; esac; p="$a"; done
app="$STATE/app.json"; [ -e "$app" ] || printf '%s' "${APP_JSON:-$APP_JSON0}" > "$app"
case "$m" in
  get)
    if [ "$q" = properties.provisioningState ]; then
      n="$(cat "$STATE/provn" 2>/dev/null || echo 0)"; echo $((n+1)) > "$STATE/provn"
      set -- ${PROV:-Succeeded}; i=$((n+1)); [ "$i" -le "$#" ] || i=$#; echo "${!i}"; exit 0
    fi
    [ "${GET_EXIT:-0}" = 0 ] || exit "$GET_EXIT"; cat "$app"; exit 0 ;;
  patch)
    cp "$body" "$STATE/patch.json"; [ "${PATCH_EXIT:-0}" = 0 ] || exit "$PATCH_EXIT"
    # PATCH_APPLIED_EXIT: ARM applies the PATCH but az rest still returns this error (Architect M1).
    jq --slurpfile b "$body" '.properties.configuration.ingress = $b[0].properties.configuration.ingress' "$app" > "$app.n"
    case "${PATCH_SIDE:-}" in
      domains) jq '.properties.configuration.ingress.customDomains = []' "$app.n" > "$app" ;;
      template) jq '.properties.template.containers[0].image = "img:2"' "$app.n" > "$app" ;;
      secret) jq '.properties.configuration.secrets += [{"name":"other"}]' "$app.n" > "$app" ;;
      *) mv "$app.n" "$app" ;;
    esac; [ -z "${PATCH_APPLIED_EXIT:-}" ] || exit "$PATCH_APPLIED_EXIT"; exit 0 ;;
esac
echo "UNEXPECTED az rest $*" >> "$LOG"; exit 9
SH
cat > "$T/bin/dotnet" <<'SH'
#!/usr/bin/env bash
echo "dotnet $*" >> "$LOG"
case "$1 $2 $3" in
  "ef migrations list") printf '%s\n' "$LIST_STDOUT"; exit 0 ;;
  "publish "*) echo "SPA_PUBLISH" >> "$LOG"
    [ "${SPA_OK:-}" = 1 ] || exit 43
    o=""; p=""; for a in "$@"; do [ "$p" = "-o" ] && o="$a"; p="$a"; done; mkdir -p "$o/wwwroot"; exit 0 ;;
esac
exit 0
SH
printf '#!/usr/bin/env bash\necho "ASPIRE_DEPLOY $*" >> "$LOG"\nenv | grep -E "^Parameters__(api-previous-revision|api-release-commit|api-custom-domain)=" | sed "s/^/ASPIRE_ENV /" >> "$LOG"\n: > "$STATE/deployed"\nexit 0\n' > "$T/bin/aspire"
for t in npm sleep; do printf '#!/usr/bin/env bash\necho "%s $*" >> "$LOG"\n' "$t" > "$T/bin/$t"; done
# Fake swa: logs its argv and whether the deployment token came through the environment.
printf '#!/usr/bin/env bash\necho "swa $* TOKEN_ENV=${SWA_CLI_DEPLOYMENT_TOKEN:+set}" >> "$LOG"\n' > "$T/bin/swa"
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
  "POST /api/auth/login")
    if [ "${LOGIN_CURL_FAIL:-}" = 1 ]; then
      [ -n "$out" ] && [ "$out" != /dev/null ] && printf '%s' '{"partial":"should-be-deleted"}' > "$out"
      exit 7
    fi
    if [ "${LOGIN_FAIL:-}" = 1 ]; then code=401; body=""
    elif [ "${LOGIN_NO_TOKEN:-}" = 1 ]; then code=200; body='{"ok":true,"decoy":"NO_TOKEN_DECOY"}'
    else code=200; body='{"accessToken":"tok"}'; fi ;;
  "POST /api/webhooks/mercadopago"*) code=403 ;;
  "GET /api/products"*) if [ "$hdr" = 1 ]; then body='{"items":[]}'; else code=401; fi ;;
  "GET /appsettings.json") body='{}' ;;
  "GET /appsettings.Production.json") body="{\"ApiBaseUrl\":\"${SPA_EXPECT:-https://$FQDN_HOST/}\"}" ;;
  "GET /") body='<meta name="arggon-canonical-redirect" content="on" /><div id="app">' ;;
  "GET /health/ready") body='{"status":"Healthy","entries":{"mercado_pago":{"status":"Healthy"}}}' ;;
  "GET /api/stores/settings/mercadopago/oauth/callback") code=302 ;;
  *) body='Healthy' ;;
esac
[ -n "$out" ] && [ "$out" != /dev/null ] && printf '%s' "$body" > "$out"
if [ -n "$dump" ]; then
  if [ "$dump" = "-" ]; then
    # publish-spa's CSP gate reads the served headers from stdout (-D -).
    printf "HTTP/1.1 %s OK\r\nStrict-Transport-Security: max-age=31536000; includeSubDomains\r\nContent-Security-Policy: default-src 'self'; connect-src 'self' https://%s https://api.arggonstores.com https://*.azurecontainerapps.io\r\n\r\n" "$code" "$FQDN_HOST"
  elif [ "$code" = 302 ]; then printf 'HTTP/1.1 302 Found\r\nLocation: https://x/inventory/store-settings?oauth=error\r\n\r\n' > "$dump"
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
# _x: run a command with stdin not a tty, or (PTY=1) under a real pseudo-terminal from util-linux
# script(1). drop-entry has no tty override (Security P3-D), so the ack tests need a real pty.
_x() {
  if [ "${PTY:-0}" = 1 ]; then
    command -v script >/dev/null || { echo "script(1) (util-linux) is required for the PTY=1 tests"; return 99; }
    script -qec "$(printf '%q ' "$@")" /dev/null </dev/null | tr -d '\r'; return "${PIPESTATUS[0]}"
  fi
  "$@" </dev/null
}
# A successful acked re-run deletes the kept file (Architect H3); rr/rk put run 1's copy back
# before each case. Defined before rr/rk so their first calls find it (no-op until kept_of sets KB).
kb_back() { [ -z "${KB:-}" ] || [ -e "$KB" ] || [ ! -f "$T/kb.bak" ] || cp -p "$T/kb.bak" "$KB"; }
# The helper on its own.
rr() { reset; kb_back; (cd "$ROOT" && _x env -i PATH="$T/bin:/usr/bin:/bin" LOG="$T/log" STATE="$T/state" AZURE_RESOURCE_GROUP=rg APP_JSON0="$APP_JSON0" DROP_ENTRY_KEEP_DIR="$T/keep" "${@:2}" \
  bash scripts/deploy/api-revision-rollout.sh $1) >"$T/stdout" 2>&1; local rc=$?; cat "$T/stdout" "$T/log" > "$T/out"; echo $rc; }
# rk: like rr, but keeps $STATE (a re-run against the state the previous run left).
rk() { : > "$T/log"; kb_back; (cd "$ROOT" && _x env -i PATH="$T/bin:/usr/bin:/bin" LOG="$T/log" STATE="$T/state" AZURE_RESOURCE_GROUP=rg APP_JSON0="$APP_JSON0" DROP_ENTRY_KEEP_DIR="$T/keep" "${@:2}" \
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
rc=$(rr "label $OLD" LABEL_AT=name); check "helper label: rel already pinned to the new revision by name -> prints it, no change" 0 "$rc" "^$NEW\$" 'label add|traffic set'
rc=$(rr "label $OLD"); check "helper label (S1): rel on the AppHost's latestRevision entry -> pinned to the new revision by name" 0 "$rc" "revision label add -g rg -n api --label rel --revision $NEW --yes" 'traffic set'
rc=$(rr "label $OLD" LABEL_AT=none); check "helper label: missing label -> label add on the new revision only" 0 "$rc" "revision label add -g rg -n api --label rel --revision $NEW --yes" 'traffic set'
rc=$(rr "label $OLD" LABEL_AT=other); check "helper label: rel on another revision -> moved to the new revision by name" 0 "$rc" "revision label add -g rg -n api --label rel --revision $NEW --yes" 'traffic set'
rc=$(rr "label $OLD" PRE_NEW_W=100 PRE_OLD_W=0); check "helper label: new revision already at 100% -> fails, no change" 1 "$rc" 'not split previous=100 / new=0' '^az containerapp (revision label add|ingress traffic set)'
rc=$(rr "label $OLD" LATEST=$OLD); check "helper label: no new revision -> fails" 1 "$rc" 'created no new api revision' 'traffic set'
rc=$(rr "label bad;name"); check "helper label: invalid previous revision -> usage error" 2 "$rc" 'not an api revision name' 'az '
rc=$(rr "shift $NEW $OLD" LABEL_AT=name); check "helper shift (S1): by revision name, new=100 previous=0, verified" 0 "$rc" "ingress traffic set -g rg -n api --revision-weight $NEW=100 $OLD=0 -o none" 'label-weight|revision deactivate'
check "helper shift: printed rollback names the previous revision" 0 "$rc" "rollback: az containerapp ingress traffic set -g rg -n api --revision-weight $OLD=100 $NEW=0"
rc=$(rr "shift $NEW $OLD" LABEL_AT=name POST_NEW_W=50 POST_OLD_W=50); check "helper shift: weights not 100/0 afterwards -> fails with the rollback command" 1 "$rc" "--revision-weight $OLD=100 $NEW=0"
rc=$(rr "shift $NEW $OLD" LABEL_AT=name SET_EXIT=1); check "helper shift: az error -> fails with the rollback command" 1 "$rc" 'Traffic shift to .* failed'
# Security S1: a revision created during a hold (config edit, az containerapp update) must not take traffic.
rc=$(rr "shift $NEW $OLD" LABEL_AT=name LATEST_NAME=api--0000043); check "helper shift (S1): revision created during the hold -> refuses, no traffic set" 1 "$rc" 'latest api revision is now api--0000043, not api--0000042' "$SET"
rc=$(rr "shift $NEW $OLD"); check "helper shift (S1): rel still on latestRevision (not pinned) -> refuses, no traffic set" 1 "$rc" 'label rel is not pinned to api--0000042 alone \(label on: latest\)' "$SET"
rc=$(rr "shift $NEW $OLD" LABEL_AT=other); check "helper shift (S1): rel pinned to another revision -> refuses, no traffic set" 1 "$rc" 'label on: api--0000043' "$SET"
rc=$(rr "shift $NEW $OLD" LABEL_AT=none); check "helper shift (S1): no rel label -> refuses, no traffic set" 1 "$rc" 'label on: nothing' "$SET"
rc=$(rr "shift $NEW $OLD" LABEL_AT=name NEW_HEALTH=Unhealthy); check "helper shift (S1): new revision not Healthy -> refuses, no traffic set" 1 "$rc" 'not active and Healthy' "$SET"
rc=$(rr "shift $NEW $OLD" LABEL_AT=name PRE_NEW_W=10 PRE_OLD_W=90); check "helper shift (S1): split changed during the hold -> refuses, no traffic set" 1 "$rc" 'split is not previous=100 / new=0' "$SET"
# Security S2: after the shift only new + previous stay active.
rc=$(rr "shift $NEW $OLD" LABEL_AT=name "ACTIVE=api--0000039 api--0000040 $OLD $NEW"); check "helper shift (S2): older active revisions deactivated after the shift" 0 "$rc" "revision deactivate -g rg -n api --revision api--0000040 -o none"
grep -q -- "--revision api--0000039 -o none" "$T/out" && ! grep -qE -- "deactivate .*--revision ($OLD|$NEW) " "$T/out" && [ "$(first 'revision deactivate')" -gt "$(first "$SET")" ] \
  && ok "helper shift (S2): deactivates every other active revision, never new or previous, only after the shift" || ko "helper shift (S2): deactivation set/order"
rc=$(rr "shift $NEW $OLD" LABEL_AT=name "ACTIVE=api--0000040 $OLD $NEW" DEACT_EXIT=1); check "helper shift (S2): deactivation fails -> exit 3 (shifted, clean-up incomplete)" 3 "$rc" 'Could not deactivate older revision api--0000040'
rc=$(rr "shift $NEW $OLD" LABEL_AT=name "ACTIVE=api--0000040 $OLD $NEW" SERVING_REV=api--0000040 SERVING_W=5); check "helper shift (S9): another active revision still serving -> not deactivated, exit 3" 3 "$rc" 'Not deactivating api--0000040: it has 5% traffic' 'revision deactivate'
rc=$(rr "shift $NEW $OLD" LABEL_AT=name "ACTIVE=api--0000040 $OLD $NEW" SERVING_REV=api--0000040 SERVING_W=); check "helper shift (S9): unreadable weight -> not deactivated" 3 "$rc" 'Not deactivating api--0000040: it has unknown% traffic' 'revision deactivate'
rc=$(rr "shift $NEW $OLD" LABEL_AT=name "ACTIVE=$(printf '%s\n' '*' "$OLD" "$NEW")"); check "helper shift (S9): a glob-like name is never expanded, only skipped" 3 "$rc" 'unexpected name shape' 'revision deactivate'
rc=$(rr "shift $NEW $OLD" LABEL_AT=name "ACTIVE=api--0000039 api--0000040 $OLD $NEW" DEACT_STDIN=1); check "helper shift (N1): an az that reads stdin can't swallow the remaining names" 0 "$rc" 'Deactivated older revision api--0000040' '^ATE '
grep -q 'Deactivated older revision api--0000039' "$T/out" && [ "$(grep -c '^az containerapp revision deactivate' "$T/log")" = 2 ] && ok "helper shift (N1): both older revisions deactivated" || ko "helper shift (N1): deactivation count"
rc=$(rr held LABEL_AT=name); check "helper held: prints the revision rel is pinned to by name" 0 "$rc" "^$NEW\$"
rc=$(rr held); check "helper held: rel on latestRevision (not pinned) -> fails" 1 "$rc" 'No held revision'
rc=$(rr held LABEL_AT=none); check "helper held: no rel -> fails" 1 "$rc" 'No held revision'
rc=$(rr "commit-of $NEW"); check "helper commit-of: prints the recorded release commit" 0 "$rc" "^$HEAD_SHA\$"
rc=$(rr "commit-of $NEW" HELD_COMMIT=); check "helper commit-of: no recorded commit -> fails" 1 "$rc" 'no recorded release commit'
rc=$(rr "commit-of $NEW" HELD_COMMIT=abc123); check "helper commit-of: short or bad sha -> fails" 1 "$rc" 'no recorded release commit'
rc=$(rr current "ACTIVE=api--0000040 $OLD $NEW"); check "helper current (S2): more than two active revisions -> warning" 0 "$rc" 'has 3 active revisions \(want at most 2'
rc=$(rr current "ACTIVE=$OLD"); check "helper current: one or two active revisions -> no warning" 0 "$rc" "^$OLD\$" 'active revisions \(want at most 2'
rc=$(rr "retire $OLD $NEW" STATE_SHIFTED=1); check "helper retire: before the shift (prev still 100%) -> refuses" 1 "$rc" 'Not retiring' 'revision deactivate'
rc=$(rr "abort $NEW $OLD" LABEL_AT=name); check "helper abort (S4): hold ended -> rel removed, new revision deactivated, traffic unchanged" 0 "$rc" "revision deactivate -g rg -n api --revision $NEW -o none" "$SET"
rc=$(rr "abort $NEW $OLD" PRE_NEW_W=100 PRE_OLD_W=0); check "helper abort: new revision has traffic -> refuses" 1 "$rc" 'Not aborting' 'revision deactivate'
rc=$(rr "shift $NEW $NEW"); check "helper shift: same revision twice -> usage error" 2 "$rc" 'same' 'traffic set'
rc=$(rr nope); check "helper: unknown command -> usage" 2 "$rc" 'usage'
# Architect M1: a non-default AZ is a rehearsal-only seam: refused under every CI marker and outside
# rg-arggon-rehearsal-*, before any az call.
for v in TF_BUILD CI GITHUB_ACTIONS AGENT_ID BUILD_BUILDID SYSTEM_TEAMFOUNDATIONCOLLECTIONURI; do
  rc=$(rr current "AZ=$T/bin/az" AZURE_RESOURCE_GROUP=rg-arggon-rehearsal-1280 "$v=True"); check "helper (M1): AZ=<wrapper> with $v set -> exit 2, no az call" 2 "$rc" "AZ is set to something other than az; refused because $v is set" '^az '
done
rc=$(rr current "AZ=$T/bin/az" AZURE_RESOURCE_GROUP=ArggonStoresProd); check "helper (M1): AZ=<wrapper> with AZURE_RESOURCE_GROUP=ArggonStoresProd -> exit 2, no az call" 2 "$rc" 'not a rehearsal resource group \(rg-arggon-rehearsal-\*\)' '^az '
rc=$(rr "drop-entry $OLD $NEW" "AZ=$T/bin/az"); check "helper (M1): AZ=<wrapper> on drop-entry with RG rg -> exit 2, no az call" 2 "$rc" 'not a rehearsal resource group' '^az '
rc=$(rr current "AZ=$T/bin/az" AZURE_RESOURCE_GROUP=rg-arggon-rehearsal-1280); check "helper (M1): AZ=<wrapper> in rg-arggon-rehearsal-* with no CI marker -> allowed" 0 "$rc" "^$OLD\$"
rc=$(rr current AZ=az TF_BUILD=True); check "helper (M1): AZ=az (the default) is never refused" 0 "$rc" "^$OLD\$"
# Architect M1 / #1298 follow-up: rehearsal 7d's az-nodeact wrapper, extracted from the runbook,
# refuses any call outside rg-arggon-rehearsal-1280 and withholds only the deactivate; the RG is
# checked before the restore. Each guard has a positive and a negative case.
RHB="$ROOT/docs/runbooks/api-revision-rollout-dev-rehearsal.md"
tr -d '\r' < "$RHB" | sed -n "/<<'WRAP'\$/,/^WRAP\$/p" | sed '1d;$d' > "$T/az-nodeact"; chmod +x "$T/az-nodeact"
mkdir -p "$T/bin-real"; printf '#!/usr/bin/env bash\necho "REAL $*" >> "%s/wraplog"\n' "$T" > "$T/bin-real/az"; chmod +x "$T/bin-real/az"
wr() { : > "$T/wraplog"; PATH="$T/bin-real:/usr/bin:/bin" bash "$T/az-nodeact" "$@" 2>"$T/wraperr"; echo $?; }
wrefuses() { # desc, args...
  local desc="$1"; shift
  [ -s "$T/az-nodeact" ] && [ "$(wr "$@")" = 97 ] && [ ! -s "$T/wraplog" ] && ok "rehearsal 7d wrapper refuses: $desc" || ko "rehearsal 7d wrapper refuses: $desc"
}
wallows() { # desc, args...
  local desc="$1"; shift
  [ "$(wr "$@")" = 0 ] && [ -s "$T/wraplog" ] && ok "rehearsal 7d wrapper allows: $desc" || ko "rehearsal 7d wrapper allows: $desc"
}
RR=rg-arggon-rehearsal-1280; RU="https://management.azure.com/subscriptions/0/resourceGroups"
GOOD="$RU/$RR/providers/Microsoft.App/containerApps/api?api-version=x"
# --- -g / --resource-group forms (negative unless exactly one space-form -g $RR)
wrefuses "other -g" containerapp show -g ArggonStoresProd -n api
wrefuses "near-miss -g name" containerapp show -g "${RR}x" -n api
wrefuses "two -g (rehearsal then prod)" containerapp ingress traffic set -g "$RR" -g ArggonStoresProd -n api
wrefuses "two -g (prod first, then rehearsal; Reviewer #1306 N2)" containerapp ingress traffic set -g ArggonStoresProd -g "$RR" -n api
wrefuses "--resource-group space form even with rehearsal RG" containerapp show --resource-group "$RR" -n api
wrefuses "--resource-group=X plus rehearsal -g" containerapp show --resource-group=ArggonStoresProd -g "$RR" -n api
wrefuses "--resource-group= rehearsal RG" containerapp show --resource-group="$RR" -n api
wrefuses "abbreviated --resource-g plus rehearsal -g" containerapp show --resource-g ArggonStoresProd -g "$RR" -n api
wrefuses "abbreviated --resource-grou=X plus rehearsal -g" containerapp show --resource-grou=ArggonStoresProd -g "$RR" -n api
wrefuses "-g=X plus rehearsal -g" containerapp show -g=ArggonStoresProd -g "$RR" -n api
wrefuses "-g= rehearsal RG" containerapp show -g="$RR" -n api
wallows "exactly one -g rehearsal RG" containerapp show -g "$RR" -n api --query id -o tsv
# --- --subscription forms (always refused)
wrefuses "--subscription space form plus rehearsal -g" containerapp show -g "$RR" -n api --subscription other
wrefuses "--subscription= form plus rehearsal -g" containerapp show --subscription=other -g "$RR" -n api
wrefuses "abbreviated --sub plus rehearsal -g" containerapp show -g "$RR" -n api --sub other
wrefuses "--subscription without -g" containerapp show --subscription other -n api
# Security #1306 P3-1 / Reviewer L1: unique-prefix, attached, --ids, and unlisted
# long-option forms that az 2.91 would accept after a decoy space-form -g $RR.
wrefuses "attached -gPROD after decoy rehearsal -g" containerapp show -g "$RR" -gArggonStoresProd -n api
wrefuses "attached -gPROD before rehearsal -g" containerapp show -gArggonStoresProd -g "$RR" -n api
wrefuses "--resource space form after decoy rehearsal -g" containerapp show -g "$RR" --resource ArggonStoresProd -n api
wrefuses "--resource= after decoy rehearsal -g" containerapp show -g "$RR" --resource=ArggonStoresProd -n api
wrefuses "--resource- after decoy rehearsal -g" containerapp show -g "$RR" --resource- ArggonStoresProd -n api
wrefuses "--resourc after decoy rehearsal -g" containerapp show -g "$RR" --resourc ArggonStoresProd -n api
wrefuses "--re after decoy rehearsal -g" containerapp show -g "$RR" --re ArggonStoresProd -n api
wrefuses "--resource PROD then rehearsal -g (reverse order, still refused)" containerapp show --resource ArggonStoresProd -g "$RR" -n api
wrefuses "--ids prod ARM id after decoy rehearsal -g" containerapp show -g "$RR" --ids /subscriptions/0/resourceGroups/ArggonStoresProd/providers/Microsoft.App/containerApps/api
wrefuses "--su subscription after decoy rehearsal -g" containerapp show -g "$RR" -n api --su 11111111-1111-1111-1111-111111111111
wrefuses "--s unlisted abbreviation after decoy rehearsal -g" containerapp show -g "$RR" -n api --s other
wrefuses "attached -u prod URL after a rehearsal --url" rest --method get --url "$GOOD" -uhttps://management.azure.com/subscriptions/0/resourceGroups/ArggonStoresProd/providers/Microsoft.App/containerApps/api
wrefuses "unlisted long option --only-show-errors" containerapp show --only-show-errors -g "$RR" -n api
# --- account / login / logout, with and without -g
wrefuses "account show (no -g)" account show
wrefuses "account show with rehearsal -g" account show -g "$RR"
wrefuses "account list with rehearsal -g" account list -g "$RR"
wrefuses "account get-access-token with rehearsal -g" account get-access-token -g "$RR"
wrefuses "account set --subscription" account set --subscription other
wrefuses "login (no -g)" login
wrefuses "login with rehearsal -g" login -g "$RR"
wrefuses "logout (no -g)" logout
wrefuses "logout with rehearsal -g" logout -g "$RR"
wrefuses "global flag then account (az --output json account show -g R)" --output json account show -g "$RR"
# --- az rest: exact subcommand token + anchored --url (not a substring)
wrefuses "az rest URL in another RG" rest --method get --url "$RU/ArggonStoresProd/providers/Microsoft.App/containerApps/api"
wrefuses "az rest substring URL smuggling /resourceGroups/\$R/ in the query" rest --method get --url "$RU/ArggonStoresProd/x?y=/resourceGroups/$RR/providers/x"
wrefuses "az rest --url on a non-ARM host that contains the RG path" rest --method get --url "https://evil.example/resourceGroups/$RR/providers/x"
wrefuses "az rest URL in the rehearsal RG but missing /providers/" rest --method get --url "$RU/$RR"
wrefuses "az rest with no --url" rest --method get
wrefuses "flags first, then rest, with a prod URL (real rest cannot slip past)" --only-show-errors rest --method get --url "$RU/ArggonStoresProd/providers/Microsoft.App/containerApps/api"
wrefuses "az rest --url= prod (equals form)" rest --method get --url="$RU/ArggonStoresProd/providers/Microsoft.App/containerApps/api"
wrefuses "az rest --uri prod" rest --method get --uri "$RU/ArggonStoresProd/providers/Microsoft.App/containerApps/api"
wrefuses "az rest good URL plus -g prod" rest --method get --url "$GOOD" -g ArggonStoresProd
wallows "az rest --url anchored to the rehearsal RG /providers/" rest --method patch --url "$GOOD"
wallows "az rest --url= equals form, rehearsal RG" rest --method get --url="$GOOD"
wallows "az rest --uri space form, rehearsal RG" rest --method get --uri "$GOOD"
wallows "az rest -u rehearsal RG" rest --method get -u "$GOOD"
wallows "flags first, then rest, with a rehearsal URL" --output json rest --method get --url "$GOOD"
# unrelated args that only contain the substring "rest" must not be treated as az rest
wallows "containerapp show --query restore (substring rest is not the subcommand)" containerapp show -g "$RR" -n api --query restore
wallows "containerapp show -n interest (token is not rest)" containerapp show -g "$RR" -n interest
# Reviewer L2: cases that fail if the URL ^ anchor, /providers/ required, exact
# 'rest' token, or dangling-option check is removed.
wrefuses "az rest URL smuggled after a non-ARM host (anchor ^)" rest --method get --url "https://evil.example/?x=https://management.azure.com/subscriptions/0/resourceGroups/$RR/providers/x"
wrefuses "az rest URL in the rehearsal RG with a path segment but missing /providers/" rest --method get --url "$RU/$RR/x"
wallows "containerapp restore (token restore is not rest)" containerapp restore -g "$RR" -n api
wrefuses "dangling --output after rehearsal -g" containerapp show -g "$RR" -n api --output
# Security #1306 P3-3: az (knack) expands a standalone @file argument before
# parsing, so a decoy -g $RR plus @file containing --resource-group=PROD,
# -gPROD, --ids=... or --subscription=... would reach az. Refuse any argv
# token that starts with @ (including option values; -g @file and --url @file
# already fail and must keep failing).
ATDIR="$T/atfiles"; mkdir -p "$ATDIR"
printf '%s\n' '--resource-group=ArggonStoresProd' > "$ATDIR/rg"
printf '%s\n' '-gArggonStoresProd' > "$ATDIR/gattached"
printf '%s\n' '--ids=/subscriptions/0/resourceGroups/ArggonStoresProd/providers/Microsoft.App/containerApps/api' > "$ATDIR/ids"
printf '%s\n' '--subscription=11111111-1111-1111-1111-111111111111' > "$ATDIR/sub"
wrefuses "standalone @file with --resource-group=PROD after decoy rehearsal -g" containerapp show -g "$RR" -n api @"$ATDIR/rg"
wrefuses "standalone @file with -gPROD after decoy rehearsal -g" containerapp show -g "$RR" -n api @"$ATDIR/gattached"
wrefuses "standalone @file with --ids=PROD after decoy rehearsal -g" containerapp show -g "$RR" -n api @"$ATDIR/ids"
wrefuses "standalone @file with --subscription= after decoy rehearsal -g" containerapp show -g "$RR" -n api @"$ATDIR/sub"
wrefuses "-g @file as the option value" containerapp show -g @"$ATDIR/rg" -n api
wrefuses "--url @file as the option value" rest --method get --url @"$ATDIR/rg"
wallows "legit command with no @ token still passes" containerapp show -g "$RR" -n api --query id -o tsv
# Reviewer #1306 M1: the helper's own PATCH sends --body @<file>; that one @ value
# (and --body=@<file>) must reach az. An @ token anywhere else stays refused.
printf '%s\n' '{"properties":{}}' > "$ATDIR/patch.json"
[ "$(wr rest --method patch --url "$GOOD" --body @"$ATDIR/patch.json" -o none)" = 0 ] \
  && grep -Fqx "REAL rest --method patch --url $GOOD --body @$ATDIR/patch.json -o none" "$T/wraplog" \
  && ok "rehearsal 7d wrapper allows: the helper's exact PATCH argv (rest --method patch --url <rehearsal> --body @file -o none)" \
  || ko "rehearsal 7d wrapper allows: the helper's exact PATCH argv (rest --method patch --url <rehearsal> --body @file -o none)"
grep -Fq -- '--body @"$tmp/patch.json" -o none' "$ROOT/scripts/deploy/api-revision-rollout.sh" \
  && ok "helper still sends the PATCH as rest --method patch --url ... --body @\"\$tmp/patch.json\" -o none (the argv pinned above)" \
  || ko "helper PATCH argv changed: update the M1 wrapper test"
wallows "--body=@file equals form" rest --method patch --url "$GOOD" --body=@"$ATDIR/patch.json" -o none
wrefuses "--url @x (only --body may take @)" rest --method patch --url @x --body @"$ATDIR/patch.json"
wrefuses "--resource-group @x" containerapp show --resource-group @x -g "$RR" -n api
wrefuses "-o @x" rest --method patch --url "$GOOD" -o @x
wrefuses "--query @x" containerapp show -g "$RR" -n api --query @x
wrefuses "--query=@x (equals form, not --body)" containerapp show -g "$RR" -n api --query=@x
wrefuses "--headers=@x (equals form, not --body)" rest --method patch --url "$GOOD" --headers=@x
wrefuses "--method @x" rest --method @x --url "$GOOD"
wrefuses "standalone @file after a valid --body @file" rest --method patch --url "$GOOD" --body @"$ATDIR/patch.json" @"$ATDIR/rg"
wrefuses "--body given twice" rest --method patch --url "$GOOD" --body @"$ATDIR/patch.json" --body @"$ATDIR/rg"
wrefuses "--body and --body= given together" rest --method patch --url "$GOOD" --body @"$ATDIR/patch.json" --body=@"$ATDIR/rg"
wrefuses "--body @file with a prod URL (the URL anchor still applies)" rest --method patch --url "$RU/ArggonStoresProd/providers/Microsoft.App/containerApps/api" --body @"$ATDIR/patch.json"
wrefuses "dangling --body" rest --method patch --url "$GOOD" --body
# Mutation M1: a copy without the --body allowance refuses the helper's PATCH (rc 97),
# so the positive above is what proves the allowance. The worktree runbook is not mutated.
cp -p "$T/az-nodeact" "$T/az-nodeact-mut-m1"
if grep -Fq '[ "$skip" = body ] || no "$@"' "$T/az-nodeact-mut-m1"; then
  sed -i 's/\[ "\$skip" = body \] || no "\$@"/no "$@"/' "$T/az-nodeact-mut-m1"
  : > "$T/wraplog"
  if [ "$(PATH="$T/bin-real:/usr/bin:/bin" bash "$T/az-nodeact-mut-m1" rest --method patch --url "$GOOD" --body @"$ATDIR/patch.json" -o none 2>/dev/null; echo $?)" = 97 ] && [ ! -s "$T/wraplog" ]; then
    ok "rehearsal 7d wrapper M1 mutation: without the --body allowance the helper's PATCH is refused (rc 97)"
  else
    ko "rehearsal 7d wrapper M1 mutation: without the --body allowance the helper's PATCH must be refused"
  fi
else
  ko "rehearsal 7d wrapper M1 mutation: extracted wrapper lacks the --body allowance to remove"
fi
# Mutation: a copy of the wrapper with only the @-token check removed must let
# the standalone @file cases through to az. The worktree runbook is not mutated.
cp -p "$T/az-nodeact" "$T/az-nodeact-mut"
if grep -Fq 'case "$a" in @*) no "$@" ;; esac' "$T/az-nodeact-mut"; then
  sed -i '/case "\$a" in @\*) no "\$@" ;; esac/d' "$T/az-nodeact-mut"
  wr_mut() { : > "$T/wraplog"; PATH="$T/bin-real:/usr/bin:/bin" bash "$T/az-nodeact-mut" "$@" 2>"$T/wraperr"; echo $?; }
  mut_ok=1
  for f in rg gattached ids sub; do
    if [ "$(wr_mut containerapp show -g "$RR" -n api @"$ATDIR/$f")" != 0 ] || [ ! -s "$T/wraplog" ]; then
      mut_ok=0
    fi
  done
  # -g @file / --url @file must still fail on the mutated copy via the existing RG/URL checks.
  [ "$(wr_mut containerapp show -g @"$ATDIR/rg" -n api)" = 97 ] && [ ! -s "$T/wraplog" ] || mut_ok=0
  [ "$(wr_mut rest --method get --url @"$ATDIR/rg")" = 97 ] && [ ! -s "$T/wraplog" ] || mut_ok=0
  [ "$mut_ok" = 1 ] && ok "rehearsal 7d wrapper P3-3 mutation: removing the @-token check lets standalone @file through to az (option-value @file still refused)" || ko "rehearsal 7d wrapper P3-3 mutation: removing the @-token check must let standalone @file through to az"
else
  ko "rehearsal 7d wrapper P3-3 mutation: extracted wrapper lacks the @-token check to remove"
fi
# Reviewer #1306 L4: refuse rest URLs with /./, /../, trailing /. or /.. (including
# before ?/#), %2e/%2f in any case, or a backslash. urllib3 would otherwise
# normalize a rehearsal-looking path onto another RG. A legit URL still passes.
DOTSMUGGLE="$RU/$RR/providers/../../ArggonStoresProd/providers/Microsoft.App/containerApps/api"
wrefuses "az rest URL with /../ leaving the rehearsal RG (urllib3-normalized prod path)" rest --method patch --url "$DOTSMUGGLE"
wrefuses "az rest URL with /./ in the path" rest --method get --url "$RU/$RR/providers/./Microsoft.App/containerApps/api?api-version=x"
wrefuses "az rest URL with trailing /.. segment" rest --method get --url "$RU/$RR/providers/Microsoft.App/containerApps/api/.."
wrefuses "az rest URL with trailing /. segment" rest --method get --url "$RU/$RR/providers/Microsoft.App/containerApps/api/."
wrefuses "az rest URL with trailing /.. before query" rest --method get --url "$RU/$RR/providers/Microsoft.App/containerApps/api/..?api-version=x"
wrefuses "az rest URL with trailing /. before query" rest --method get --url "$RU/$RR/providers/Microsoft.App/containerApps/api/.?api-version=x"
wrefuses "az rest URL with %2e%2e encoded dot segments" rest --method get --url "$RU/$RR/providers/%2e%2e/ArggonStoresProd/providers/Microsoft.App/containerApps/api"
wrefuses "az rest URL with %2E uppercase encoded dots" rest --method get --url "$RU/$RR/providers/%2E%2E/ArggonStoresProd/providers/Microsoft.App/containerApps/api"
wrefuses "az rest URL with mixed-case %2F slash encoding" rest --method get --url "$RU/$RR%2Fproviders%2f../ArggonStoresProd/providers/Microsoft.App/containerApps/api"
wrefuses "az rest URL with backslash" rest --method get --url "${GOOD}\\x"
# Reviewer #1306 N1: passes the /providers/ anchor and has no /../, so only the %2f check catches it.
wrefuses "az rest URL with ..%2f encoded slashes only (%2f check alone)" rest --method get --url "$RU/$RR/providers/..%2f..%2fArggonStoresProd/providers/x"
wallows "az rest legit rehearsal URL still passes after L4 checks" rest --method patch --url "$GOOD"
# Mutation L4: a copy with only the dot-segment/encoding/backslash check removed
# must let the /../ smuggle through to az (the rehearsal-RG anchor still matches).
# The worktree runbook is not mutated.
cp -p "$T/az-nodeact" "$T/az-nodeact-mut-l4"
if grep -Fq 'ul=${url,,}; up=${url%%[?#]*}' "$T/az-nodeact-mut-l4"; then
  sed -i '/ul=${url,,}/d; /%2e\*/d' "$T/az-nodeact-mut-l4"
  wr_mut_l4() { : > "$T/wraplog"; PATH="$T/bin-real:/usr/bin:/bin" bash "$T/az-nodeact-mut-l4" "$@" 2>"$T/wraperr"; echo $?; }
  if [ "$(wr_mut_l4 rest --method patch --url "$DOTSMUGGLE")" = 0 ] && [ -s "$T/wraplog" ] \
    && [ "$(wr rest --method patch --url "$DOTSMUGGLE")" = 97 ] && [ ! -s "$T/wraplog" ]; then
    ok "rehearsal 7d wrapper L4 mutation: removing the dot-segment check lets /../ smuggle through to az (real wrapper still refuses)"
  else
    ko "rehearsal 7d wrapper L4 mutation: removing the dot-segment check must let /../ smuggle through to az"
  fi
else
  ko "rehearsal 7d wrapper L4 mutation: extracted wrapper lacks the L4 check to remove"
fi
# Reviewer #1306 L5: command tokens are classified in lowercase, matching az (knack).
# Mixed-case blocked forms are refused or withheld the same as lowercase; a
# mixed-case allowed read still reaches az.
wrefuses "ACCOUNT show with rehearsal -g (case-insensitive cmd)" ACCOUNT show -g "$RR"
wrefuses "Login with rehearsal -g (case-insensitive cmd)" Login -g "$RR"
wrefuses "REST --url prod (case-insensitive rest token)" REST --method get --url "$RU/ArggonStoresProd/providers/Microsoft.App/containerApps/api"
wallows "REST --url rehearsal RG (mixed-case allowed read)" REST --method get --url "$GOOD"
wallows "Containerapp show mixed-case allowed read" Containerapp show -g "$RR" -n api --query id -o tsv
wdeact() { # desc, args...
  local desc="$1"; shift
  [ "$(wr "$@")" = 1 ] && [ ! -s "$T/wraplog" ] && grep -q 'deactivate withheld' "$T/wraperr" \
    && ok "rehearsal 7d wrapper withholds deactivate: $desc" || ko "rehearsal 7d wrapper withholds deactivate: $desc"
}
wdeact "revision Deactivate" containerapp revision Deactivate -g "$RR" -n api --revision api--r1 -o none
wdeact "Containerapp revision deactivate" Containerapp revision deactivate -g "$RR" -n api --revision api--r1 -o none
wdeact "revision Deactivate mixed tokens" containerapp Revision Deactivate -g "$RR" -n api --revision api--r1 -o none
# Reviewer #1306 N3: a leading option must not hide the deactivate (positional-token match).
wdeact "leading -o none" -o none containerapp revision deactivate -g "$RR" -n api --revision api--r1
wdeact "leading -n api" -n api containerapp revision deactivate -g "$RR" --revision api--r1 -o none
wdeact "leading --output json, mixed case" --output json Containerapp Revision Deactivate -g "$RR" -n api --revision api--r1
wdeact "options between the command tokens" containerapp -o none revision -g "$RR" deactivate -n api --revision api--r1
wrefuses "leading --only-show-errors then deactivate (unlisted option, refused before az)" --only-show-errors containerapp revision deactivate -g "$RR" -n api --revision api--r1
wallows "leading -o none with revision list --query deactivate (not the deactivate command)" -o none containerapp revision list -g "$RR" -n api --query deactivate
# Mutation L5: a copy with lowercasing removed must let the mixed-case blocked
# forms through to az. The worktree runbook is not mutated.
cp -p "$T/az-nodeact" "$T/az-nodeact-mut-l5"
if grep -Fq 'cmd=${a,,}' "$T/az-nodeact-mut-l5" && grep -Fq 'pos="$pos ${a,,}"' "$T/az-nodeact-mut-l5"; then
  sed -i 's/cmd=${a,,}/cmd=$a/; s/\[ "${a,,}" = rest \]/[ "$a" = rest ]/; s/pos="$pos ${a,,}"/pos="$pos $a"/' "$T/az-nodeact-mut-l5"
  wr_mut_l5() { : > "$T/wraplog"; PATH="$T/bin-real:/usr/bin:/bin" bash "$T/az-nodeact-mut-l5" "$@" 2>"$T/wraperr"; echo $?; }
  mut5=1
  if [ "$(wr_mut_l5 ACCOUNT show -g "$RR")" != 0 ] || [ ! -s "$T/wraplog" ]; then mut5=0; fi
  if [ "$(wr_mut_l5 REST --method get --url "$RU/ArggonStoresProd/providers/Microsoft.App/containerApps/api" -g "$RR")" != 0 ] || [ ! -s "$T/wraplog" ]; then mut5=0; fi
  if [ "$(wr_mut_l5 containerapp revision Deactivate -g "$RR" -n api --revision api--r1 -o none)" != 0 ] || [ ! -s "$T/wraplog" ]; then mut5=0; fi
  # The real wrapper still blocks the same forms.
  [ "$(wr ACCOUNT show -g "$RR")" = 97 ] && [ ! -s "$T/wraplog" ] || mut5=0
  [ "$(wr containerapp revision Deactivate -g "$RR" -n api --revision api--r1 -o none)" = 1 ] && [ ! -s "$T/wraplog" ] || mut5=0
  [ "$mut5" = 1 ] && ok "rehearsal 7d wrapper L5 mutation: removing lowercase classification lets ACCOUNT/REST/Deactivate through to az (real wrapper still blocks)" || ko "rehearsal 7d wrapper L5 mutation: removing lowercase classification must let mixed-case blocked forms through to az"
else
  ko "rehearsal 7d wrapper L5 mutation: extracted wrapper lacks the L5 lowercase classification to remove"
fi
# pass-through + deactivate withhold (existing M1 positives)
[ "$(wr containerapp show -g $RR -n api --query id -o tsv)" = 0 ] && grep -q "^REAL containerapp show -g $RR" "$T/wraplog" \
  && [ "$(wr rest --method patch --url "$GOOD")" = 0 ] && grep -q '^REAL rest --method patch' "$T/wraplog" \
  && [ "$(wr containerapp revision deactivate -g $RR -n api --revision api--r1 -o none)" = 1 ] && ! grep -q deactivate "$T/wraplog" && grep -q 'deactivate withheld' "$T/wraperr" \
  && ok "rehearsal 7d (M1): az-nodeact passes rehearsal-RG calls to az and withholds only the deactivate" || ko "rehearsal 7d (M1): az-nodeact pass-through"
c="$(tr -d '\r' < "$RHB" | grep -n 'if \[ "\$RG" = rg-arggon-rehearsal-1280 \] && \[ "\${AZURE_RESOURCE_GROUP:-}" = "\$RG" \]; then' | head -1 | cut -d: -f1)"; a="$(tr -d '\r' < "$RHB" | grep -n 'revision activate -g "\$RG" -n api --revision api--r1' | head -1 | cut -d: -f1)"
[ -n "$c" ] && [ -n "$a" ] && [ "$c" -lt "$a" ] && [ "$((a - c))" = 1 ] && ok "rehearsal 7d (M1): the rehearsal RG is checked right before (and gates) the restore" || ko "rehearsal 7d (M1): RG check before the restore"
tr -d '\r' < "$RHB" | grep -q 'Stop here, do not run the rest of 7d' \
  && ok "rehearsal 7d: else-branch says to stop here and not run the rest of 7d" || ko "rehearsal 7d: else-branch wording"

# --- drop-entry: the ingress fallback (Architect H3/H6/N4, Security P3-2, Reviewer nits).
DE="drop-entry $OLD $NEW"; DW=(PRE_NEW_W=100 PRE_OLD_W=0 "HOSTS_JSON=$HOSTS0" DEACT_TRACK=1)
PATCH='^az rest --method patch'
URL="https://management.azure.com$APP_ID?api-version=2025-10-02-preview"; URLRE="${URL//\?/\\?}"
rc=$(rr "$DE" "${DW[@]}"); check "drop-entry: entry asserted, PATCHed out, verified, then deactivated" 0 "$rc" "Dropped the traffic entry of $OLD and deactivated it \\($NEW keeps 100%\\)"
check "drop-entry (H6): GET and PATCH use the deploy Bicep's api-version (2025-10-02-preview)" 0 "$rc" "^az rest --method patch --url $URLRE --body @"
[ "$(grep -c "^az rest --method get --url $URL" "$T/log")" -ge 2 ] && ! grep -E '^az rest' "$T/log" | grep -vq "api-version=2025-10-02-preview" && ok "drop-entry (H6): every az rest call is at the pinned api-version" || ko "drop-entry (H6): az rest api-version"
jq -e --arg o "$OLD" '(.properties | keys) == ["configuration"] and (.properties.configuration | keys) == ["ingress"] and ([.properties.configuration.ingress.traffic[] | select(.revisionName == $o)] | length) == 0 and (.properties.configuration.ingress.customDomains | length) == 1 and (.properties.configuration.ingress.traffic | length) == 2' "$T/state/patch.json" >/dev/null \
  && ok "drop-entry: PATCH body = the GET's ingress minus that one entry (customDomains kept)" || ko "drop-entry: PATCH body"
grep -q SEKRET "$T/out" "$T/state/patch.json" && ko "drop-entry (Reviewer): a secret value reached the output or the PATCH body" || ok "drop-entry (Reviewer): secret values never in the output or the PATCH body"
[ "$(first "$PATCH")" -lt "$(first 'revision deactivate')" ] && ok "drop-entry: PATCH before deactivate" || ko "drop-entry: order"
mkdir -p "$T/tmp/de"; rc=$(rr "$DE" "${DW[@]}" TMPDIR="$T/tmp/de"); [ "$rc" = 0 ] && [ -z "$(ls -A "$T/tmp/de")" ] && ok "drop-entry (P3-2): temp dir cleaned up (trap)" || ko "drop-entry (P3-2): temp dir left behind"
grep -q 'tmp="$(mktemp -d)"; chmod 700 "$tmp"; trap '"'"'rm -rf "$tmp"'"'"' EXIT' "$ROOT/scripts/deploy/api-revision-rollout.sh" && ok "drop-entry (P3-2): mktemp -d + chmod 700 + trap cleanup" || ko "drop-entry (P3-2): temp dir handling"
# Security P3-B: no If-Match between GET and PATCH -> the no-parallel-changes warning, before any az rest.
rc=$(rr "$DE" "${DW[@]}"); check "drop-entry (P3-B): warns that no parallel deploy or ingress edit may run" 0 "$rc" 'WARNING: no other deploy, pipeline run or ingress/traffic edit on Container App api may run while drop-entry runs \(the GET and the PATCH use no If-Match/ETag'
w="$(grep -n 'WARNING: no other deploy' "$T/stdout" | head -1 | cut -d: -f1)"; [ "$w" = 1 ] && ok "drop-entry (P3-B): the warning is the first thing printed (before the GET/PATCH)" || ko "drop-entry (P3-B): warning order"
# Architect R2: customDomains cross-checked against az containerapp show again after the PATCH, and shown.
check "drop-entry (R2): customDomains shown before and after (names only)" 0 "$rc" '^customDomains before: api.arggonstores.com \| after: api.arggonstores.com$'
[ "$(grep -c '^az containerapp show -g rg -n api -o json' "$T/log")" = 2 ] && [ "$(lastl '^az containerapp show -g rg -n api -o json')" -gt "$(first "$PATCH")" ] && ok "drop-entry (R2): az containerapp show re-read after the PATCH" || ko "drop-entry (R2): show after the PATCH"
# M1/N4: re-run after a PATCH -> no second PATCH; re-checks, deactivate only with the ack.
APP_DONE="$(jq -c --arg o "$OLD" '.properties.configuration.ingress.traffic |= map(select(.revisionName != $o))' <<<"$APP_JSON0")"
# Architect P-1 / Security P3-C: run 1 keeps its secret-stripped before-state (mode 600, 700 dir,
# outside the temp dir) BEFORE the PATCH and prints only its path and sha256.
kept_of() { KB="$(sed -n 's/.*DROP_ENTRY_BEFORE=\([^ ]*\) DROP_ENTRY_BEFORE_SHA=.*/\1/p' "$T/stdout")"; KS="$(sed -n 's/.*DROP_ENTRY_BEFORE_SHA=\([0-9a-f]*\).*/\1/p' "$T/stdout")"; ACK=("DROP_ENTRY_REVERIFIED=$OLD" "DROP_ENTRY_BEFORE=$KB" "DROP_ENTRY_BEFORE_SHA=$KS"); [ ! -f "$KB" ] || cp -p "$KB" "$T/kb.bak"; }
mkdir -p "$T/tmp/k1"; rc=$(rr "$DE" "${DW[@]}" PATCH_EXIT=1 TMPDIR="$T/tmp/k1"); kept_of
[ "$rc" = 1 ] && [ -f "$KB" ] && [ "$(dirname "$KB")" = "$T/keep" ] && [ -z "$(ls -A "$T/tmp/k1")" ] && grep -q "^az rest --method patch" "$T/log" \
  && ok "drop-entry (P-1/P3-C): run 1 writes the before-state file before the PATCH, outside the trap-cleaned temp dir (kept even when the PATCH fails)" || ko "drop-entry (P-1/P3-C): kept before-state file"
[ "$(stat -c %a "$KB")" = 600 ] && [ "$(stat -c %a "$T/keep")" = 700 ] && ok "drop-entry (P-1/P3-C): before-state file mode 600 in a mode-700 dir" || ko "drop-entry (P-1/P3-C): file/dir mode"
[ "$(sha256sum "$KB" | cut -d' ' -f1)" = "$KS" ] && ok "drop-entry (P-1/P3-C): printed sha256 = the file's sha256" || ko "drop-entry (P-1/P3-C): printed sha256"
jq -e --arg o "$OLD" --arg n "$NEW" --arg i "$APP_ID" '.schema == 2 and .prev == $o and .new == $n and .subscription == "00000000-0000-0000-0000-000000000000" and .resourceGroup == "rg" and .appId == $i and (.salt | test("^[0-9a-f]{64}$"))
    and (.rest_of.configuration.ingress.targetPort | test("^sha256:[0-9a-f]{64}$")) and (.hosts | length == 1) and (.traffic | length == 2)
    and ([del(.schema, .prev, .new, .apiVersion, .subscription, .resourceGroup, .appId, .salt) | paths(scalars) as $p | getpath($p) | tostring | test("^sha256:[0-9a-f]{64}$") | not] | any | not)' "$KB" >/dev/null \
  && ! grep -qwE "SEKRET|img:1|$HEAD_SHA|8080|api.arggonstores.com|/certs/c|x.azurecr.io" "$KB" && ok "drop-entry (P2-1/P-1): every leaf hashed (sha256:<hex>, structure and field names kept), header = schema 2, prev/new, subscription, RG, app id, salt; no literal value" || ko "drop-entry (P2-1/P-1): file content"
! grep -qE "SEKRET|img:1|$HEAD_SHA|targetPort" "$T/out" && ok "drop-entry (P-1/P3-C): file content never printed (path and sha256 only)" || ko "drop-entry (P-1/P3-C): file content printed"
rc=$(rr "$DE" "${DW[@]}" "DROP_ENTRY_KEEP_DIR=$T/keep-open" PATCH_EXIT=1); mkdir -p "$T/keep-open"; chmod 755 "$T/keep-open"
rc=$(rr "$DE" "${DW[@]}" "DROP_ENTRY_KEEP_DIR=$T/keep-open"); check "drop-entry (P-1/P3-C): keep dir not mode 700 -> stops before the PATCH" 1 "$rc" 'must be a directory you own with mode 700. PATCH not sent' "$PATCH|revision deactivate"
# Security P2-1: seeded literals (plain env value, probe header, KEDA scale-rule metadata) never reach the kept file.
LIT="$(jq -c '.properties.template.containers[0].env += [{"name":"CONN","value":"Host=h;Password=FAKESECRET_LITERALENV"}]
  | .properties.template.containers[0].probes = [{"type":"Liveness","httpGet":{"path":"/health","port":8080,"httpHeaders":[{"name":"Authorization","value":"Bearer FAKESECRET_PROBEHDR"}]}}]
  | .properties.template.scale = {"minReplicas":1,"maxReplicas":3,"rules":[{"name":"q","custom":{"type":"azure-servicebus","metadata":{"queueName":"FAKESECRET_SCALEMETA","messageCount":"5"}}}]}' <<<"$APP_JSON0")"
rc=$(rr "$DE" "${DW[@]}" "APP_JSON=$LIT" DEACT_EXIT=1); kept_of; LB="$KB"; LS="$KS"
[ "$rc" = 1 ] && [ -f "$LB" ] && ! grep -qE 'FAKESECRET|LITERALENV|PROBEHDR|SCALEMETA|Bearer|Password|servicebus' "$LB" && ! grep -q FAKESECRET "$T/out" \
  && jq -e '.rest_of.template.containers[0].env[1].value | test("^sha256:[0-9a-f]{64}$")' "$LB" >/dev/null \
  && jq -e '.rest_of.template.containers[0].probes[0].httpGet.httpHeaders[0].value | test("^sha256:")' "$LB" >/dev/null \
  && jq -e '.rest_of.template.scale.rules[0].custom.metadata.queueName | test("^sha256:")' "$LB" >/dev/null \
  && ok "drop-entry (P2-1): seeded env value, probe header and scale-rule metadata never reach the kept file (each leaf is a sha256) or the output" || ko "drop-entry (P2-1): a literal reached the kept file"
APP_LIT_DONE="$(jq -c --arg o "$OLD" '.properties.configuration.ingress.traffic |= map(select(.revisionName != $o))' <<<"$LIT")"
A="$(jq -c '.properties.template.containers[0].probes[0].httpGet.httpHeaders[0].value = "Bearer FAKESECRET_OTHER"' <<<"$APP_LIT_DONE")"
rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$A" "DROP_ENTRY_REVERIFIED=$OLD" "DROP_ENTRY_BEFORE=$LB" "DROP_ENTRY_BEFORE_SHA=$LS"); check "drop-entry (P2-1): hashed leaves still diff by field: a changed probe header -> STOP naming the field, no value, no deactivate" 1 "$rc" 'STOP: .*rest_of.template.containers.0.probes.0.httpGet.httpHeaders.0.value' "revision deactivate|FAKESECRET|Bearer"
rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$APP_LIT_DONE" "DROP_ENTRY_REVERIFIED=$OLD" "DROP_ENTRY_BEFORE=$LB" "DROP_ENTRY_BEFORE_SHA=$LS"); check "drop-entry (P2-1): unchanged literals hash the same with the kept salt -> verified, deactivates" 0 "$rc" 'before-state verified' "FAKESECRET"
grep -q 'salt="$(head -c 32 /dev/urandom' "$ROOT/scripts/deploy/api-revision-rollout.sh" && ok "drop-entry (P2-1): per-file random salt for the leaf hashes" || ko "drop-entry (P2-1): salt"
# Architect H2 / Security P3-2: no keep dir inside a git work tree or under /workspace (realpath resolved).
git init -q "$T/repo" 2>/dev/null; rc=$(rr "$DE" "${DW[@]}" "DROP_ENTRY_KEEP_DIR=$T/repo/keep"); check "drop-entry (H2): keep dir inside a git work tree -> refused before the PATCH" 1 "$rc" 'is inside a git repository \(work tree, .git or bare repo\).*PATCH not sent' "$PATCH|revision deactivate"
mkdir -p "$T/repo/sub"; ln -sfn "$T/repo/sub" "$T/via-link"; rc=$(rr "$DE" "${DW[@]}" "DROP_ENTRY_KEEP_DIR=$T/via-link/keep"); check "drop-entry (H2): keep dir reached through a symlinked parent into a work tree -> refused (realpath)" 1 "$rc" "-> $T/repo/sub/keep\\) is inside a git repository" "$PATCH|revision deactivate"
# Architect M2 / Security P3-1 (Reviewer L3: always run, not gated on a writable /workspace):
# inside .git, with GIT_CEILING_DIRECTORIES, a bare repo, a .git in a parent that git
# doesn't report, and any git error: all refused before the PATCH (fail closed).
rc=$(rr "$DE" "${DW[@]}" "DROP_ENTRY_KEEP_DIR=$T/repo/.git/kk"); check "drop-entry (M2): keep dir inside <repo>/.git/ -> refused" 1 "$rc" 'is inside a git repository \(work tree, .git or bare repo\).*PATCH not sent' "$PATCH|revision deactivate"
rc=$(rr "$DE" "${DW[@]}" "DROP_ENTRY_KEEP_DIR=$T/repo/ceil" "GIT_CEILING_DIRECTORIES=$T/repo" GIT_DISCOVERY_ACROSS_FILESYSTEM=0); check "drop-entry (M2): repo dir with GIT_CEILING_DIRECTORIES=<repo> set -> still refused" 1 "$rc" 'is inside a git repository \(work tree, .git or bare repo\).*PATCH not sent' "$PATCH|revision deactivate"
git init -q --bare "$T/bare.git" 2>/dev/null; rc=$(rr "$DE" "${DW[@]}" "DROP_ENTRY_KEEP_DIR=$T/bare.git/kk"); check "drop-entry (M2): keep dir inside a bare repo (no .git entry; git rev-parse --git-dir finds it) -> refused" 1 "$rc" 'is inside a git repository \(work tree, .git or bare repo\).*PATCH not sent' "$PATCH|revision deactivate"
mkdir -p "$T/bin-git-no" "$T/bin-git-err"
printf '#!/usr/bin/env bash\necho "fatal: not a git repository (or any of the parent directories): .git" >&2; exit 128\n' > "$T/bin-git-no/git"
printf '#!/usr/bin/env bash\necho "fatal: detected dubious ownership in repository" >&2; exit 128\n' > "$T/bin-git-err/git"; chmod +x "$T/bin-git-no/git" "$T/bin-git-err/git"
rc=$(rr "$DE" "${DW[@]}" "DROP_ENTRY_KEEP_DIR=$T/repo/walk" "PATH=$T/bin-git-no:$T/bin:/usr/bin:/bin"); check "drop-entry (M2): git says 'not a git repository' but a parent holds .git -> refused by the parent walk" 1 "$rc" 'is inside a git repository \(work tree, .git or bare repo\).*PATCH not sent' "$PATCH|revision deactivate"
rc=$(rr "$DE" "${DW[@]}" "DROP_ENTRY_KEEP_DIR=$T/keep-gerr" "PATH=$T/bin-git-err:$T/bin:/usr/bin:/bin"); check "drop-entry (M2): git error (dubious ownership) -> refused, fail closed" 1 "$rc" 'git could not tell whether the keep dir .* is inside a git repository \(git exit 128\); refused \(fail closed\). PATCH not sent' "$PATCH|revision deactivate"
rc=$(rr "$DE" "${DW[@]}" "DROP_ENTRY_KEEP_DIR=$T/keep-gno" "PATH=$T/bin-git-no:$T/bin:/usr/bin:/bin"); check "drop-entry (M2): control: outside any repo and git says 'not a git repository' -> accepted" 0 "$rc" 'Before-state deleted'
# Security P3-4 (Reviewer L3: always run): a relative DROP_ENTRY_KEEP_DIR still prints an absolute DROP_ENTRY_BEFORE.
REL="$(realpath -m --relative-to="$ROOT" "$T/keep-rel")"; rc=$(rr "$DE" "${DW[@]}" "DROP_ENTRY_KEEP_DIR=$REL" DEACT_EXIT=1)
check "drop-entry (P3-4): relative DROP_ENTRY_KEEP_DIR ($REL) -> DROP_ENTRY_BEFORE printed as an absolute path" 1 "$rc" "DROP_ENTRY_BEFORE=$T/keep-rel/drop-entry-$OLD-"
if [ -d /workspace ] && [ -w /workspace ] && WS="$(mktemp -d /workspace/.drop-entry-keep-test.XXXXXX 2>/dev/null)"; then
  ln -sfn "$WS" "$T/ws-link"; rc=$(rr "$DE" "${DW[@]}" "DROP_ENTRY_KEEP_DIR=$T/ws-link/keep"); rm -rf -- "$WS"
  check "drop-entry (H2): keep dir that resolves under /workspace -> refused before the PATCH" 1 "$rc" "-> /workspace/.* is under /workspace.*PATCH not sent" "$PATCH|revision deactivate"
else ok "drop-entry (H2): /workspace not writable here; the under-/workspace refusal is covered by the static check below"; fi
grep -qF 'case "$keep_real/" in /workspace/*) err' "$ROOT/scripts/deploy/api-revision-rollout.sh" && grep -qF 'keep_real="$(realpath -e -- "$keep_dir"' "$ROOT/scripts/deploy/api-revision-rollout.sh" \
  && ok "drop-entry (H2): the /workspace check runs on the resolved realpath" || ko "drop-entry (H2): /workspace realpath check"
# Reviewer nit: the run-1 file is created exclusively (noclobber): a symlink planted at its name after
# the existence check (fake date records the name; fake sha256sum plants it while the state is
# hashed) makes the write fail, and nothing is written through the link.
mkdir -p "$T/bin-race"
printf '#!/usr/bin/env bash\necho "%s" > "$STATE/kname"; echo 20260101T000000Z\n' '$PPID' > "$T/bin-race/date"
cat > "$T/bin-race/sha256sum" <<'SH'
#!/usr/bin/env bash
case "${1:-}" in */kept.json) [ -e "$STATE/planted" ] || { ln -s "$VICTIM" "$KEEP/drop-entry-$PREV-20260101T000000Z-$(cat "$STATE/kname").json"; : > "$STATE/planted"; } ;; esac
exec /usr/bin/sha256sum "$@"
SH
chmod +x "$T/bin-race/"*; rm -f "$T/victim"
rc=$(rr "$DE" "${DW[@]}" "PATH=$T/bin-race:$T/bin:/usr/bin:/bin" "VICTIM=$T/victim" "KEEP=$T/keep" "PREV=$OLD"); check "drop-entry (Reviewer nit): symlink planted at the run-1 name after the check -> exclusive create fails, no PATCH" 1 "$rc" 'Could not create the before-state file .* exclusively. PATCH not sent' "$PATCH|revision deactivate"
[ -e "$T/state/planted" ] && [ ! -e "$T/victim" ] && ok "drop-entry (Reviewer nit): ... the race was planted and nothing was written through the link (noclobber / O_EXCL)" || ko "drop-entry (Reviewer nit): noclobber"
rm -f "$T/keep/drop-entry-$OLD-20260101T000000Z-"*.json
grep -qF '( umask 077; set -C; cat "$tmp/kept.json" > "$kept" )' "$ROOT/scripts/deploy/api-revision-rollout.sh" && ok "drop-entry (Reviewer nit): run-1 write uses set -C under umask 077" || ko "drop-entry (Reviewer nit): set -C"
# Architect H3 / Security P2-1: once the PATCH is verified and <prev> is inactive the kept file is deleted, its sha printed.
rm -rf "$T/keep-del"; rc=$(rr "$DE" "${DW[@]}" "DROP_ENTRY_KEEP_DIR=$T/keep-del"); DS="$(sed -n 's/.*DROP_ENTRY_BEFORE_SHA=\([0-9a-f]*\)\..*/\1/p' "$T/stdout" | head -1)"
check "drop-entry (H3): run 1 OK -> kept file deleted, its sha printed for the decision" 0 "$rc" "Before-state deleted \\($OLD inactive, PATCH verified\\): $T/keep-del/drop-entry-$OLD-.*\\.json\\. Record DROP_ENTRY_BEFORE_SHA=$DS in the decision"
[ -n "$DS" ] && [ -z "$(ls -A "$T/keep-del")" ] && ok "drop-entry (H3): ... the keep dir is empty afterwards" || ko "drop-entry (H3): kept file left behind"
rm -rf "$T/keep-del"; rc=$(rr "$DE" "${DW[@]}" "DROP_ENTRY_KEEP_DIR=$T/keep-del" "ACTIVE=$NEW"); check "drop-entry (H3): run 1 OK with <prev> already inactive -> kept file deleted too" 0 "$rc" 'already inactive; nothing to do.*|Before-state deleted' ; [ -z "$(ls -A "$T/keep-del")" ] && ok "drop-entry (H3): ... keep dir empty" || ko "drop-entry (H3): kept file left (prev already inactive)"
rm -rf "$T/keep-del"; rc=$(rr "$DE" "${DW[@]}" "DROP_ENTRY_KEEP_DIR=$T/keep-del" 'PATCH_SIDE=template'); [ "$rc" = 1 ] && [ -n "$(ls -A "$T/keep-del")" ] && ! grep -q 'Before-state deleted' "$T/out" && ok "drop-entry (H3): PATCH not verified -> kept file stays" || ko "drop-entry (H3): kept file deleted before verify"
# A run 1 on the fixture whose PATCH is applied and verified but whose deactivate fails: its kept
# file stays (deleted only once <prev> is inactive) and the re-run tests below use it.
rc=$(rr "$DE" "${DW[@]}" DEACT_EXIT=1); kept_of
[ "$rc" = 1 ] && [ -f "$KB" ] && grep -q 'PATCH verified' "$T/out" && ! grep -q 'Before-state deleted' "$T/out" && ok "drop-entry (H3): PATCH verified but deactivate failed -> exit 1, before-state kept for the re-run" || ko "drop-entry (H3): kept file after a failed deactivate"
NORERUN='Do NOT re-run drop-entry blindly: check by hand .* and decide the next step with the Architect'
rc=$(rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE"); check "drop-entry (M1): re-run, entry gone, no ack -> re-checks, then refuses to deactivate (exit 1)" 1 "$rc" 'Refusing to deactivate api--0000041 on a re-run.*share only the path and sha256 \(and any STOP field names\) when asking the Architect, never the file; record the decision, then re-run with DROP_ENTRY_REVERIFIED=api--0000041 DROP_ENTRY_BEFORE=' "$PATCH|revision deactivate"
check "drop-entry (M1): re-run repeats the checks it still can (gone, sum 100, show drift, customDomains, bindings)" 1 "$rc" 'Re-checked now: api--0000041 gone, the rest sums to 100 with api--0000042=100, ingress fields and customDomains match az containerapp show, hostname bindings = customDomains'
check "drop-entry (Reviewer nit 5847913507): refuse message names the out-of-band baselines (kept before-state file, hold / Day C hostname list, prod domain)" 1 "$rc" "baselines from BEFORE the PATCH, not only the live az containerapp show: \\(1\\) run 1's kept before-state file \\(the DROP_ENTRY_BEFORE=<path> run 1 printed, under $T/keep\\).*\\(2\\) the hold / Day C 'az containerapp hostname list -g rg -n api' output .*\\(prod: api.arggonstores.com\\)"
grep -q '^az containerapp show -g rg -n api -o json' "$T/log" && ok "drop-entry (M1): re-run re-reads az containerapp show for the drift check" || ko "drop-entry (M1): re-run drift check"
rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE" "${ACK[@]}"); check "drop-entry (P-1/H-a): re-run with DROP_ENTRY_REVERIFIED=<prev> + run 1's file and sha, all checks and the diff pass -> no PATCH, deactivates" 0 "$rc" "before-state verified \\(sha256 ok, same subscription.*Dropped the traffic entry of $OLD and deactivated it|Dropped the traffic entry of $OLD and deactivated it" "$PATCH"
grep -q 'before-state verified (sha256 ok, same subscription / resource group / app id)' "$T/out" && ok "drop-entry (P-1): ... says the kept before-state was verified" || ko "drop-entry (P-1): verified message"
check "drop-entry (M1): ... deactivates the previous revision" 0 "$rc" "revision deactivate -g rg -n api --revision $OLD -o none"
S="$(jq -c '.properties.configuration.ingress.customDomains = [] | .properties.configuration.secrets |= map({name})' <<<"$APP_DONE")"
rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE" "SHOW_JSON=$S" "${ACK[@]}"); check "drop-entry (M1): re-run with ack but customDomains differ from show -> refuses" 1 "$rc" "customDomains differ.*$NORERUN" 'revision deactivate'
S="$(jq -c '.properties.configuration.ingress.additionalPortMappings = [{"targetPort":9090}] | .properties.configuration.secrets |= map({name})' <<<"$APP_DONE")"
rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE" "SHOW_JSON=$S" "${ACK[@]}"); check "drop-entry (M1): re-run with ack but an ingress field drifted -> refuses" 1 "$rc" 'lacks ingress fields.*additionalPortMappings' 'revision deactivate'
rc=$(PTY=1 rr "$DE" PRE_NEW_W=100 PRE_OLD_W=0 HOSTS_JSON=[] DEACT_TRACK=1 "APP_JSON=$APP_DONE" "${ACK[@]}"); check "drop-entry (M1): re-run with ack but a hostname binding is gone -> refuses" 1 "$rc" 'hostname bindings .* are not the customDomains' 'revision deactivate'
A="$(jq -c --arg n "$NEW" '.properties.configuration.ingress.traffic = [{"revisionName":$n,"weight":60},{"revisionName":"api--0000043","weight":40}]' <<<"$APP_DONE")"
rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$A" "${ACK[@]}"); check "drop-entry (M1): re-run with ack but the new revision is not the 100% entry -> refuses" 1 "$rc" "$NEW is not on exactly one entry at weight 100" 'revision deactivate'
S="$(jq -c '.properties.template.containers[0].image = "img:9" | .properties.configuration.secrets |= map({name})' <<<"$APP_DONE")"
rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE" "SHOW_JSON=$S" "${ACK[@]}"); check "drop-entry (Reviewer M): re-run with ack but the rest_of projection differs from show -> refuses, values not printed" 1 "$rc" 'configuration/template projection .* differs' 'revision deactivate|img:'
S="$(jq -c '.properties.configuration.secrets = [] ' <<<"$APP_DONE")"
rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE" "SHOW_JSON=$S" "${ACK[@]}"); check "drop-entry (Reviewer M): re-run with ack but a secret name is missing in show -> refuses" 1 "$rc" 'projection .* differs' 'revision deactivate|SEKRET'
A="$(jq -c '.properties.latestRevisionName = "api--0000043"' <<<"$APP_DONE")"
rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$A" "SHOW_JSON=$(jq -c '.properties.configuration.secrets |= map({name})' <<<"$A")" "${ACK[@]}"); check "drop-entry (Reviewer M): re-run with ack but latestRevisionName moved -> refuses" 1 "$rc" 'latestRevisionName is not api--0000042' 'revision deactivate'
rc=$(rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE"); w1="$(grep -n 'Re-checked now' "$T/stdout" | cut -d: -f1)"; w2="$(grep -n 'Refusing to deactivate' "$T/stdout" | cut -d: -f1)"
[ -n "$w1" ] && [ -n "$w2" ] && [ "$w1" -lt "$w2" ] && ok "drop-entry (Reviewer M): the full re-verify runs BEFORE the DROP_ENTRY_REVERIFIED check" || ko "drop-entry: re-verify before the ack check"
# Architect H-a: the ack is exactly <prev>; 'yes' (the old ack), other spellings and other revisions are refused.
for v in yes YES true 1 "$OLD " "$NEW" api--0000040; do
  rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE" "DROP_ENTRY_REVERIFIED=$v" "DROP_ENTRY_BEFORE=$KB" "DROP_ENTRY_BEFORE_SHA=$KS"); check "drop-entry (H-a): DROP_ENTRY_REVERIFIED='$v' (not exactly $OLD) -> usage error, nothing read" 2 "$rc" 'must be exactly the previous revision name \(api--0000041\)' '^az |revision deactivate'
done
# Security P3-D: the ack and the BEFORE vars are refused under every CI marker, even from a tty.
for v in TF_BUILD CI GITHUB_ACTIONS AGENT_ID BUILD_BUILDID SYSTEM_TEAMFOUNDATIONCOLLECTIONURI; do
  rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE" "${ACK[@]}" "$v=1"); check "drop-entry (P3-D): ack + BEFORE vars with $v set -> refused, nothing read" 2 "$rc" "refused because $v is set" '^az |revision deactivate'
done
rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE" "DROP_ENTRY_BEFORE=$KB" "DROP_ENTRY_BEFORE_SHA=$KS" CI=true); check "drop-entry (P3-D): BEFORE vars alone (no ack) under CI -> refused" 2 "$rc" 'refused because CI is set' '^az '
rc=$(rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE" "${ACK[@]}"); check "drop-entry (P3-D): correct ack + file + sha but stdin not a tty -> refused, nothing read" 2 "$rc" 'need an interactive terminal \(stdin is not a tty\)' '^az |revision deactivate'
rc=$(rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE" "DROP_ENTRY_REVERIFIED=$OLD"); check "drop-entry (P3-D): ack alone, stdin not a tty -> refused" 2 "$rc" 'need an interactive terminal' '^az '
[ "$(grep -oE 'DROP_ENTRY_[A-Z_]+' "$ROOT/scripts/deploy/api-revision-rollout.sh" | sort -u | tr '\n' ' ')" = "DROP_ENTRY_BEFORE DROP_ENTRY_BEFORE_SHA DROP_ENTRY_KEEP_DIR DROP_ENTRY_REVERIFIED " ] \
  && grep -q '\[ -t 0 \]' "$ROOT/scripts/deploy/api-revision-rollout.sh" && ok "drop-entry (P3-D): tty required and no override variable exists (the harness uses a real pty)" || ko "drop-entry (P3-D): tty check / override"
# Architect P-1 / Security P3-C: the re-run fails closed on every BEFORE problem (ack given, from a tty).
rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE" "DROP_ENTRY_REVERIFIED=$OLD"); check "drop-entry (P-1): re-run with the ack but no DROP_ENTRY_BEFORE / _SHA -> refuses" 1 "$rc" 'DROP_ENTRY_BEFORE and DROP_ENTRY_BEFORE_SHA .* are both required' "$PATCH|revision deactivate"
rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE" "DROP_ENTRY_REVERIFIED=$OLD" "DROP_ENTRY_BEFORE=$KB"); check "drop-entry (P-1): ... file without its sha -> refuses" 1 "$rc" 'are both required' "$PATCH|revision deactivate"
rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE" "DROP_ENTRY_REVERIFIED=$OLD" "DROP_ENTRY_BEFORE=$KB" "DROP_ENTRY_BEFORE_SHA=$(printf '0%.0s' {1..64})"); check "drop-entry (P-1): sha mismatch -> refuses" 1 "$rc" 'sha256 of DROP_ENTRY_BEFORE does not match' "$PATCH|revision deactivate"
grep -qF "run 1's kept before-state file $KB and its sha256" "$T/out" && ok "drop-entry (Reviewer nit): refuse message names the given before-state file path" || ko "drop-entry (Reviewer nit): file path in refuse message"
rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE" "DROP_ENTRY_REVERIFIED=$OLD" "DROP_ENTRY_BEFORE=$KB" DROP_ENTRY_BEFORE_SHA=abc); check "drop-entry (P-1): sha not 64 hex -> usage error" 2 "$rc" '64-hex sha256' '^az '
rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE" "DROP_ENTRY_REVERIFIED=$OLD" "DROP_ENTRY_BEFORE=$T/keep/missing.json" "DROP_ENTRY_BEFORE_SHA=$KS"); check "drop-entry (P-1): file missing/unreadable -> refuses" 1 "$rc" 'not a readable regular file' "$PATCH|revision deactivate"
ln -sf "$KB" "$T/keep/link.json"; rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE" "DROP_ENTRY_REVERIFIED=$OLD" "DROP_ENTRY_BEFORE=$T/keep/link.json" "DROP_ENTRY_BEFORE_SHA=$KS"); check "drop-entry (P-1): file is a symlink -> refuses" 1 "$rc" 'not a readable regular file' "revision deactivate"
cp "$KB" "$T/keep/m644.json"; chmod 644 "$T/keep/m644.json"; rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE" "DROP_ENTRY_REVERIFIED=$OLD" "DROP_ENTRY_BEFORE=$T/keep/m644.json" "DROP_ENTRY_BEFORE_SHA=$KS"); check "drop-entry (P-1): file mode 644 (not 600) -> refuses" 1 "$rc" 'must be mode 600 and owned by you' "revision deactivate"
jq -S '.prev = "api--0000040"' "$KB" > "$T/keep/other.json"; chmod 600 "$T/keep/other.json"; OS="$(sha256sum "$T/keep/other.json" | cut -d' ' -f1)"
rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE" "DROP_ENTRY_REVERIFIED=$OLD" "DROP_ENTRY_BEFORE=$T/keep/other.json" "DROP_ENTRY_BEFORE_SHA=$OS"); check "drop-entry (P-1): file (sha matching) for another revision -> refuses" 1 "$rc" 'not a drop-entry before-state for api--0000041' "revision deactivate"
jq -S '.rest_of.configuration.ingress.targetPort = 9999' "$KB" > "$T/keep/tamp.json"; chmod 600 "$T/keep/tamp.json"; TS="$(sha256sum "$T/keep/tamp.json" | cut -d' ' -f1)"
rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE" "DROP_ENTRY_REVERIFIED=$OLD" "DROP_ENTRY_BEFORE=$T/keep/tamp.json" "DROP_ENTRY_BEFORE_SHA=$TS"); check "drop-entry (P-1): tampered file (sha re-computed) -> STOP, field names only" 1 "$rc" 'STOP: the app differs from run 1.s before-state in \(field names only, values not printed\): rest_of.configuration.ingress.targetPort' "revision deactivate|9999|8080"
# Changes the re-run's own checks can't see (GET and show agree): full ingress values, plain env values, extra traffic labels.
A="$(jq -c '.properties.configuration.ingress.targetPort = 9090 | .properties.template.containers[0].env[0].value = "PLAINVAL-77"' <<<"$APP_DONE")"
rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$A" "${ACK[@]}"); check "drop-entry (P-1): ingress value + template env value changed since run 1 -> STOP (exit 1), field names only, no deactivate" 1 "$rc" 'STOP: .*rest_of.configuration.ingress.targetPort.*rest_of.template.containers.0.env.0.value|STOP: .*rest_of.template.containers.0.env.0.value.*targetPort' "revision deactivate|PLAINVAL|9090|8080|$HEAD_SHA|SEKRET"
A="$(jq -c '.properties.configuration.ingress.traffic += [{"revisionName":"api--0000043","weight":0,"label":"blue"}]' <<<"$APP_DONE")"
rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$A" "${ACK[@]}"); check "drop-entry (P-1): extra labeled traffic entry since run 1 -> STOP, no deactivate" 1 "$rc" 'STOP: .*traffic\.2' "revision deactivate|blue"
# Architect H4 / Security P3-1: the header binds the file to the subscription, RG and app id.
for f in 'subscription = "11111111-1111-1111-1111-111111111111"' 'resourceGroup = "rg2"' 'appId = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg/providers/Microsoft.App/containerApps/api2"'; do
  jq -S ".$f" "$KB" > "$T/keep/hdr.json"; chmod 600 "$T/keep/hdr.json"; HS="$(sha256sum "$T/keep/hdr.json" | cut -d' ' -f1)"
  rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE" "DROP_ENTRY_REVERIFIED=$OLD" "DROP_ENTRY_BEFORE=$T/keep/hdr.json" "DROP_ENTRY_BEFORE_SHA=$HS"); check "drop-entry (H4): header $f (sha matching) -> refused: kept for another target" 1 "$rc" 'was kept for another target \(its subscription / resource group / app id are not 00000000-0000-0000-0000-000000000000 / rg / ' "revision deactivate"
done
rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE" "${ACK[@]}" "APP_ID=/subscriptions/22222222-2222-2222-2222-222222222222/resourceGroups/rg/providers/Microsoft.App/containerApps/api"); check "drop-entry (H4): run 1's file used against an app in another subscription -> refused" 1 "$rc" 'was kept for another target' "revision deactivate"
# Security P3-4: a schema-1 file (sha matching) is refused before its salt is read.
jq -S '.schema = 1' "$KB" > "$T/keep/s1.json"; chmod 600 "$T/keep/s1.json"; S1="$(sha256sum "$T/keep/s1.json" | cut -d' ' -f1)"
rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE" "DROP_ENTRY_REVERIFIED=$OLD" "DROP_ENTRY_BEFORE=$T/keep/s1.json" "DROP_ENTRY_BEFORE_SHA=$S1"); check "drop-entry (P3-4): schema-1 file with its sha -> refused (schema 2 needed), no deactivate" 1 "$rc" 'not a drop-entry before-state for api--0000041 / api--0000042 at api-version 2025-10-02-preview \(schema 2\)' "revision deactivate"
# Security P3-3: many differing fields -> all counted, the first 40 printed, then '+N more'; no silent pipefail stop.
jq -S '.rest_of.template.extra = [range(55) | "sha256:x"]' "$KB" > "$T/keep/many.json"; chmod 600 "$T/keep/many.json"; MS="$(sha256sum "$T/keep/many.json" | cut -d' ' -f1)"
rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE" "DROP_ENTRY_REVERIFIED=$OLD" "DROP_ENTRY_BEFORE=$T/keep/many.json" "DROP_ENTRY_BEFORE_SHA=$MS"); check "drop-entry (P3-3): 55 differing fields -> STOP lists 40 then '+15 more', exit 1, no deactivate" 1 "$rc" 'STOP: .*rest_of.template.extra.39 \+15 more\. api--0000041 was NOT deactivated' "revision deactivate|extra\.40"
[ "$(grep -o 'rest_of\.template\.extra\.[0-9]*' "$T/stdout" | sort -u | wc -l)" = 40 ] && ok "drop-entry (P3-3): ... exactly 40 field names printed" || ko "drop-entry (P3-3): printed field count"
! grep -qE 'head -n 40$|\| head -n 40' "$ROOT/scripts/deploy/api-revision-rollout.sh" && ok "drop-entry (P3-3): no '| head -n 40' left on a pipe" || ko "drop-entry (P3-3): head on a pipe"
# Reviewer nit: the re-run hashes and reads a private copy, so a file changed after the check can't reach the diff.
grep -qF 'cp -- "$before_file" "$tmp/kept.copy"' "$ROOT/scripts/deploy/api-revision-rollout.sh" && [ "$(grep -c 'before_file"' "$ROOT/scripts/deploy/api-revision-rollout.sh" | tr -d ' ')" -ge 1 ] \
  && ! grep -E 'jq .*"\$before_file"|sha256sum "\$before_file"' "$ROOT/scripts/deploy/api-revision-rollout.sh" | grep -q . && ok "drop-entry (Reviewer nit): the sha and every jq read use the private copy, never DROP_ENTRY_BEFORE itself" || ko "drop-entry (Reviewer nit): hash a tmp copy"
# Architect H3: a successful acked re-run deletes the given file and prints its sha.
cp -p "$KB" "$T/keep/del-rerun.json"; rc=$(PTY=1 rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE" "DROP_ENTRY_REVERIFIED=$OLD" "DROP_ENTRY_BEFORE=$T/keep/del-rerun.json" "DROP_ENTRY_BEFORE_SHA=$KS")
check "drop-entry (H3): acked re-run OK -> the given before-state is deleted, its sha printed" 0 "$rc" "Before-state deleted \\($OLD inactive, PATCH verified\\): $T/keep/del-rerun.json\\. Record DROP_ENTRY_BEFORE_SHA=$KS in the decision"
[ ! -e "$T/keep/del-rerun.json" ] && ok "drop-entry (H3): ... file gone" || ko "drop-entry (H3): re-run file left"
# Security P3-3: plain literals never pass through jq's argv (visible in ps): a jq wrapper logs every argv.
mkdir -p "$T/bin-jq"; printf '#!/usr/bin/env bash\nprintf "%%s\\n" "$*" >> "$STATE/jqargv"\nexec /usr/bin/jq "$@"\n' > "$T/bin-jq/jq"; chmod +x "$T/bin-jq/jq"
rc=$(rr "$DE" "${DW[@]}" "APP_JSON=$LIT" DEACT_EXIT=1 "PATH=$T/bin-jq:$T/bin:/usr/bin:/bin")
[ "$rc" = 1 ] && [ -s "$T/state/jqargv" ] && grep -q 'slurpfile rest' "$T/state/jqargv" && ! grep -qE 'FAKESECRET|img:1|8080|x.azurecr.io|/certs/c' "$T/state/jqargv" && ! grep -qE '[0-9a-f]{64}' "$T/state/jqargv" \
  && ok "drop-entry (P3-3): no literal value and no salt in any jq argv (state built from files in the private temp dir)" || { ko "drop-entry (P3-3): a literal reached jq's argv"; grep -E 'FAKESECRET|8080|[0-9a-f]{64}' "$T/state/jqargv" | cut -c1-160; }
# M1: "PATCH errored but ARM applied it, then re-run".
rc=$(rr "$DE" "${DW[@]}" PATCH_APPLIED_EXIT=1); kept_of; check "drop-entry (M1): PATCH errors (but was applied) -> exit 1, no deactivate, says do NOT re-run blindly" 1 "$rc" "ARM may still have applied it.*$NORERUN" 'revision deactivate|re-run(ning)? (drop-entry )?(is )?safe'
rc=$(rk "$DE" "${DW[@]}"); check "drop-entry (M1): ... re-run without the ack -> no PATCH, refuses to deactivate" 1 "$rc" 'Refusing to deactivate api--0000041 on a re-run' "$PATCH|revision deactivate"
rc=$(PTY=1 rk "$DE" "${DW[@]}" "${ACK[@]}"); check "drop-entry (M1/P-1): ... re-run with DROP_ENTRY_REVERIFIED=<prev> + run 1's file and sha, checks and diff pass -> deactivates, no second PATCH" 0 "$rc" "Dropped the traffic entry of $OLD and deactivated it" "$PATCH"
rc=$(rr "$DE" "${DW[@]}" "APP_JSON=$APP_DONE" "ACTIVE=$NEW"); check "drop-entry (N4): entry gone and already inactive -> nothing to do, exit 0" 0 "$rc" 'already inactive; nothing to do' "$PATCH|revision deactivate"
check "drop-entry (P3-4): ... says run 1's kept file is left for the after-bake cleanup" 0 "$rc" "Any before-state run 1 kept is left as it is: delete it with the after-bake cleanup \(rm -f -- $T/keep/drop-entry-$OLD-\*.json\) and record its sha256" "Before-state deleted"
# Assert (P3-2): exits non-zero and stops the run, no PATCH, no deactivate.
for bad in 'weight = 5' 'label = "rel"'; do
  A="$(jq -c --arg o "$OLD" "(.properties.configuration.ingress.traffic[] | select(.revisionName == \$o)).$bad" <<<"$APP_JSON0")"
  rc=$(rr "$DE" "${DW[@]}" "APP_JSON=$A"); check "drop-entry (P3-2): entry has $bad -> assert exits 1, no PATCH, no deactivate" 1 "$rc" 'Assert failed.*PATCH not sent' "$PATCH|revision deactivate"
done
A="$(jq -c --arg o "$OLD" '.properties.configuration.ingress.traffic += [{"revisionName":$o,"weight":0}]' <<<"$APP_JSON0")"
rc=$(rr "$DE" "${DW[@]}" "APP_JSON=$A"); check "drop-entry (P3-2): two entries name the previous revision -> assert exits 1" 1 "$rc" 'Assert failed.*\(2 entries' "$PATCH|revision deactivate"
A="$(jq -c --arg n "$NEW" '(.properties.configuration.ingress.traffic[] | select(.revisionName == $n)).weight = 90' <<<"$APP_JSON0")"
rc=$(rr "$DE" "${DW[@]}" "APP_JSON=$A"); check "drop-entry (P3-2): the rest does not sum to 100 -> assert exits 1" 1 "$rc" 'Assert failed' "$PATCH|revision deactivate"
rc=$(rr "$DE" "${DW[@]}" "APP_JSON=$(jq -c --arg n "$NEW" '(.properties.configuration.ingress.traffic[] | select(.revisionName == $n)).weight = 90 | .properties.configuration.ingress.traffic |= map(select(.revisionName != "'$OLD'"))' <<<"$APP_JSON0")"); check "drop-entry (N4): entry gone but the rest is not 100 -> stops" 1 "$rc" 'do not sum to 100' "$PATCH|revision deactivate"
rc=$(rr "$DE" PRE_NEW_W=0 PRE_OLD_W=100 "HOSTS_JSON=$HOSTS0"); check "drop-entry: before the shift (prev still 100%) -> refuses, nothing read or sent" 1 "$rc" 'Not touching' '^az rest|revision deactivate'
rc=$(rr "$DE" "${DW[@]}" APP_ID=/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/ArggonStoresProd/providers/Microsoft.App/containerApps/api); check "drop-entry: app id in another resource group -> refuses" 1 "$rc" 'another resource group' '^az rest'
rc=$(rr "$DE" "${DW[@]}" GET_EXIT=1); check "drop-entry: GET fails -> stops, no PATCH" 1 "$rc" 'Could not read Container App api with az rest at api-version 2025-10-02-preview' "$PATCH|revision deactivate"
# H6: the pinned GET must carry every (non-empty) ingress field `az containerapp show` returns.
S="$(jq -c '.properties.configuration.ingress.additionalPortMappings = [{"external":false,"targetPort":9090}] | .properties.configuration.secrets |= map({name})' <<<"$APP_JSON0")"
rc=$(rr "$DE" "${DW[@]}" "SHOW_JSON=$S"); check "drop-entry (H6): az containerapp show has an ingress field the pinned GET lacks -> stops, no PATCH" 1 "$rc" 'lacks ingress fields that az containerapp show returns: additionalPortMappings' "$PATCH|revision deactivate"
S="$(jq -c '.properties.configuration.ingress.ipSecurityRestrictions = null | .properties.configuration.ingress.stickySessions = {} | .properties.configuration.secrets |= map({name})' <<<"$APP_JSON0")"
rc=$(rr "$DE" "${DW[@]}" "SHOW_JSON=$S"); check "drop-entry (H6): null/empty fields in az containerapp show are ignored" 0 "$rc" 'Dropped the traffic entry'
S="$(jq -c '.properties.configuration.ingress.customDomains = [] | .properties.configuration.secrets |= map({name})' <<<"$APP_JSON0")"
rc=$(rr "$DE" "${DW[@]}" "SHOW_JSON=$S"); check "drop-entry (H6): customDomains differ from az containerapp show -> stops, no PATCH" 1 "$rc" 'customDomains differ' "$PATCH|revision deactivate"
# Waits are capped and stop on Failed (N4 / P3-2 / Reviewer).
rc=$(rr "$DE" "${DW[@]}" PROV=InProgress ROLLOUT_WAIT_TRIES=3); check "drop-entry (N4): never Succeeded before the PATCH -> stops at the cap, no PATCH" 1 "$rc" 'still InProgress after 3 checks 5s apart \(cap\)' "$PATCH|revision deactivate"
[ "$(grep -c '^sleep 5' "$T/log")" = 2 ] && ok "drop-entry: the cap is 3 polls (2 sleeps)" || ko "drop-entry: poll count"
rc=$(rr "$DE" "${DW[@]}" PROV=Failed); check "drop-entry: provisioningState Failed before the PATCH -> stops at once" 1 "$rc" 'provisioningState is Failed' "$PATCH|revision deactivate|^sleep"
rc=$(rr "$DE" "${DW[@]}" 'PROV=Succeeded InProgress Failed'); check "drop-entry: Failed after the PATCH -> stops, no deactivate" 1 "$rc" 'After the PATCH: Container App api provisioningState is Failed.*NOT deactivated' 'revision deactivate'
rc=$(rr "$DE" "${DW[@]}" 'PROV=Succeeded InProgress' ROLLOUT_WAIT_TRIES=4); check "drop-entry: never Succeeded after the PATCH -> stops at the cap, no deactivate" 1 "$rc" 'After the PATCH: .*still InProgress after 4 checks' 'revision deactivate'
check "drop-entry (M1): wait cap after the PATCH says do NOT re-run blindly (no 're-run safe')" 1 "$rc" "$NORERUN" 're-run safe'
rc=$(rr "$DE" "${DW[@]}" 'PROV=InProgress InProgress Succeeded'); check "drop-entry: waits for Succeeded within the cap, then continues" 0 "$rc" 'Dropped the traffic entry'
rc=$(rr "$DE" "${DW[@]}" ROLLOUT_WAIT_TRIES=0); check "drop-entry: invalid wait cap -> usage error" 2 "$rc" 'ROLLOUT_WAIT_TRIES must be' '^az '
rc=$(rr "$DE" "${DW[@]}" PATCH_EXIT=1); check "drop-entry (M1): PATCH errors -> stops, no deactivate, says do NOT re-run blindly" 1 "$rc" "returned an error; ARM may still have applied it.*$NORERUN" 'revision deactivate|re-run(ning)? (drop-entry )?(is )?safe'
# Nothing but that entry may change; the message names sections, never values.
for side in domains template secret; do
  rc=$(rr "$DE" "${DW[@]}" PATCH_SIDE=$side); check "drop-entry: PATCH also changed $side -> exit 1, no deactivate, do NOT re-run blindly" 1 "$rc" "After the PATCH these changed \\(values not printed\\).*Stopped \\(exit 1\\).*$NORERUN" 'revision deactivate|SEKRET|img:'
done
rc=$(rr "$DE" "${DW[@]}" "HOSTS_JSON=$HOSTS0"); check "drop-entry: hostname bindings checked before and after" 0 "$rc" 'hostname list -g rg -n api -o json'
rc=$(rr "$DE" "${DW[@]}" DEACT_EXIT=1); check "drop-entry: deactivate fails after the PATCH -> exit 1 with the command" 1 "$rc" "Could not deactivate $OLD after removing its traffic entry"
rc=$(rr "$DE" "${DW[@]}" DEACT_NOOP=1); check "drop-entry: still active after deactivate -> exit 1" 1 "$rc" "$OLD is still active after deactivate"
rc=$(rr "drop-entry $OLD $OLD"); check "drop-entry: same revision twice -> usage error" 2 "$rc" 'same' '^az '
rc=$(rr "drop-entry bad;x $NEW"); check "drop-entry: invalid revision name -> usage error" 2 "$rc" 'not an api revision name' '^az '
rc=$(rr "retire $OLD $NEW" PRE_NEW_W=100 PRE_OLD_W=0 DEACT_EXIT=1); check "retire: deactivate refused -> points to drop-entry" 1 "$rc" "scripts/deploy/api-revision-rollout.sh drop-entry $OLD $NEW"

# --- deploy-prod.sh flow
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=True); check "flow: label smokes pass -> traffic shifted, SPA publish reached" 43 "$rc" "Traffic shifted: $NEW=100%, $OLD=0%"
check "flow: AppHost gets api-previous-revision = the revision at 100% before the deploy" 43 "$rc" "^ASPIRE_ENV Parameters__api-previous-revision=$OLD\$"
check "flow (S7): AppHost gets api-release-commit = this run's commit (recorded on the new revision)" 43 "$rc" "^ASPIRE_ENV Parameters__api-release-commit=$HEAD_SHA\$"
check "flow (S8): SPA publish fails after the shift -> prints the retire command for the still-active previous revision" 43 "$rc" "SPA publish failed AFTER the API shift.*retire it with AZURE_RESOURCE_GROUP=rg scripts/deploy/api-revision-rollout.sh retire $OLD $NEW"
[ "$(first 'revision list')" -lt "$(first 'ASPIRE_DEPLOY')" ] && ok "flow: current revision read before aspire deploy" || ko "flow: current revision read before aspire deploy"
check "flow: API smokes hit the label URL" 43 "$rc" "^curl POST https://$LBL/api/auth/login\$"
for p in /health/ready /health/live /api/auth/login /api/products /api/webhooks/mercadopago /api/stores/settings/mercadopago/oauth/callback /health; do
  n="$(first "^curl [A-Z]+ https://$LBL$p")"; s="$(first "$SET")"
  [ -n "$n" ] && [ -n "$s" ] && [ "$n" -lt "$s" ] && ok "flow: $p smoked on the label URL before the shift" || ko "flow: $p on the label URL before the shift"
done
! grep -qE '/api/stores/register|acceptTerms|acceptDpa' "$T/log" && ok "flow: no self-signup and no agreement-acceptance request (Legal #1299 condition 3)" || ko "flow: must not POST /api/stores/register or send acceptTerms/acceptDpa"
[ "$(lastl "https://$LBL")" -lt "$(first "$SET")" ] && ok "flow: no label-URL request after the shift" || ko "flow: label requests after the shift"
[ "$(first "^curl GET https://$FQDN/health/ready")" -gt "$(first "$SET")" ] && ok "flow: public FQDN smoked only after the shift" || ko "flow: FQDN smoked before the shift"
check "flow: OAuth callback + webhook re-smoked on the FQDN after the shift" 43 "$rc" "^curl POST https://$FQDN/api/webhooks/mercadopago\$"
check "flow: ingress never disabled, no revision deactivated" 43 "$rc" '' 'ingress disable|revision deactivate|revision-mode|UNEXPECTED az'
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=True LABEL_FAIL=1); check "flow: label smoke fails -> exit non-zero, traffic NOT shifted" 22 "$rc" 'traffic NOT shifted, api--0000041 keeps 100%' "$SET|SPA_PUBLISH"
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=True LOGIN_FAIL=1); check "flow: admin login fails -> exit 1, no self-signup, traffic NOT shifted" 1 "$rc" 'does not create the admin via public self-signup' "$SET|SPA_PUBLISH|^curl POST https://.*/api/stores/register"
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=True LOGIN_NO_TOKEN=1); check "flow: HTTP 200 but no accessToken -> exit 1, no self-signup, traffic NOT shifted" 1 "$rc" 'does not create the admin via public self-signup' "$SET|SPA_PUBLISH|^curl POST https://.*/api/stores/register|NO_TOKEN_DECOY"
! find "$T/tmp" -name 'deploy-admin-login.*' 2>/dev/null | grep -q . && ok "flow: 200 without token removes the login temp file" || ko "flow: 200 without token left a login temp file"
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=True LOGIN_CURL_FAIL=1); check "flow: login curl connection failure -> exit 1 with a clear transport error, no self-signup, traffic NOT shifted" 1 "$rc" 'Admin login request failed \(curl rc 7: connection/TLS/timeout\).*does not create the admin via public self-signup' "$SET|SPA_PUBLISH|^curl POST https://.*/api/stores/register|Admin login failed \(HTTP"
! find "$T/tmp" -name 'deploy-admin-login.*' 2>/dev/null | grep -q . && ok "flow: connection failure removes the login temp file" || ko "flow: connection failure left a login temp file"
grep -q 'traffic NOT shifted' "$T/out" && ok "flow: connection failure still reports traffic NOT shifted (EXIT trap preserved)" || ko "flow: connection failure dropped the traffic-NOT-shifted EXIT trap"
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=True PRE_NEW_W=100 PRE_OLD_W=0); check "flow: new revision got traffic at deploy -> stops before any smoke or shift" 1 "$rc" 'not split previous=100 / new=0' "$SET|https://$LBL/api"
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=True LABEL_AT=none); check "flow: label missing after deploy -> added, then smoke + shift" 43 "$rc" "revision label add .*--revision $NEW"
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=True POST_SHIFT_FAIL=1); check "flow: public smoke fails after the shift -> exit non-zero with the rollback command" 22 "$rc" "Roll back now: az containerapp ingress traffic set -g rg -n api --revision-weight $OLD=100 $NEW=0" 'SPA_PUBLISH'
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=True "CURRENT=$OLD api--0000040"); check "flow: current revision ambiguous -> stops before migrations and aspire" 1 "$rc" 'has 2 active revisions' 'ASPIRE_DEPLOY|migrations list'
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=True DRY_RUN=1); check "flow: DRY_RUN reads the current revision but never changes traffic" 0 "$rc" "DRY RUN: a real run would add the new api revision at 0% \\(label rel\\) beside $OLD" '^az containerapp (ingress traffic set|revision label add)|ASPIRE_DEPLOY'
rc=$(dp API_REVISION_ROLLOUT=yes); check "flow: unknown API_REVISION_ROLLOUT -> stops before anything changes" 1 "$rc" "API_REVISION_ROLLOUT must be 'labeled', 'cutover' or 'off'" 'ASPIRE_DEPLOY|revision list'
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
rc=$(dp API_REVISION_ROLLOUT=labeled); check "hold: labeled without apiTrafficShift -> label smokes, no traffic change, exit 0" 0 "$rc" "HOLDING at 0% \\($NEW at 0% behind label rel, $OLD keeps 100%\\)" "$SET|Traffic shifted"
check "hold (S7): prints the PIPELINE cutover instructions for this commit" 0 "$rc" "Cutover \\(separate go/no-go #2, not done by this run\\): queue a manual master run of THIS commit $HEAD_SHA with apiRevisionRollout=cutover \\(apiTrafficShift=false; apiPrevBakeMinutes=10, apiSecurityFix=false\\)"
check "hold (S7): no workstation cutover command" 0 "$rc" 'No workstation cutover' 'api-cutover.sh|SPA_API_BASE='
check "hold (S7): says which commit the held revision records" 0 "$rc" "Held revision $NEW records release commit $HEAD_SHA"
check "hold: says the label smokes passed and prints the abort command" 0 "$rc" "scripts/deploy/api-revision-rollout.sh abort $NEW $OLD"
check "hold: API smokes ran on the label URL" 0 "$rc" "^curl POST https://$LBL/api/auth/login\$"
check "hold: the public FQDN is not re-smoked as the new code (no shift)" 0 "$rc" '' "^curl GET https://$FQDN/health/ready\$"
check "hold: ingress never disabled, no revision deactivated" 0 "$rc" '' 'ingress disable|revision deactivate|revision-mode|UNEXPECTED az'
# Architect: nothing user-facing changes during a hold. No SPA build, no SWA token, no swa deploy.
check "hold: SPA NOT published (no dotnet publish, no SWA token, no swa deploy)" 0 "$rc" 'Publish WASM POS: SKIPPED' 'SPA_PUBLISH|staticwebapp secrets|^swa deploy|^npm install'
rc=$(dp API_REVISION_ROLLOUT=labeled LABEL_FAIL=1); check "hold: label smoke fails -> exit non-zero, traffic NOT shifted" 22 "$rc" 'traffic NOT shifted, api--0000041 keeps 100%' "$SET|SPA_PUBLISH|HOLDING"
for f in False false '$(API_TRAFFIC_SHIFT)' ''; do
  rc=$(dp API_REVISION_ROLLOUT=labeled "API_TRAFFIC_SHIFT=$f"); check "hold: API_TRAFFIC_SHIFT '$f' = no shift, no SPA" 0 "$rc" 'HOLDING at 0%' "$SET|SPA_PUBLISH"
done
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=true); check "shift: lowercase true also opts in" 43 "$rc" "Traffic shifted: $NEW=100%, $OLD=0%"
rc=$(dp API_REVISION_ROLLOUT=labeled BOUND_HOSTS=$D API_CUSTOM_DOMAIN=$D API_CUSTOM_DOMAIN_CERTIFICATE=$C); check "hold + custom domain: binding checked after deploy, still serving on the old revision" 0 "$rc" 'HOLDING at 0%' "$SET"
[ "$(grep -c 'containerapp hostname list' "$T/log")" = 2 ] && ok "hold + custom domain: hostname list before and after deploy (no shift)" || ko "hold + custom domain: hostname list count"
rc=$(dp API_REVISION_ROLLOUT=labeled DRY_RUN=1); check "hold: DRY_RUN plan says hold" 0 "$rc" "after the label smokes: hold at 0% \\($OLD keeps 100%, SPA not published\\)" '^az containerapp (ingress traffic set|revision label add)|ASPIRE_DEPLOY'
for off in "" off; do
  rc=$(dp "API_REVISION_ROLLOUT=$off" API_TRAFFIC_SHIFT=True); check "shift without labeled ('$off') -> stops before anything changes" 1 "$rc" 'API_TRAFFIC_SHIFT=true needs API_REVISION_ROLLOUT=labeled' 'ASPIRE_DEPLOY|revision list|migrations list'
done
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=yes); check "invalid API_TRAFFIC_SHIFT -> stops before anything changes" 1 "$rc" 'API_TRAFFIC_SHIFT must be true or false' 'ASPIRE_DEPLOY|revision list'
# Shift path end to end (SPA_OK: the fake SPA publish + storefront smoke pass).
SP=(SPA_OK=1 SPA_PUBLISH_DIR="$T/pos")
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=true "${SP[@]}" "ACTIVE=api--0000040 $OLD $NEW"); check "shift run: completes (shift, SPA, bake, retire)" 0 "$rc" 'Storefront smoke test passed'
s="$(first "$SET")"; sp="$(first SPA_PUBLISH)"; bk="$(first '^sleep 600$')"; rt="$(first "revision deactivate -g rg -n api --revision $OLD ")"; o40="$(first 'revision deactivate .*api--0000040')"
[ -n "$s" ] && [ -n "$sp" ] && [ -n "$o40" ] && [ "$s" -lt "$o40" ] && [ "$o40" -lt "$sp" ] && ok "shift run (S2): older revision deactivated after the shift, before the SPA" || ko "shift run: older-revision clean-up order"
[ -n "$bk" ] && [ -n "$rt" ] && [ "$sp" -lt "$bk" ] && [ "$bk" -lt "$rt" ] && ok "shift run (S2): SPA, then the 10-minute bake window, then the previous revision is retired" || ko "shift run: bake/retire order"
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=true "${SP[@]}" API_PREV_BAKE_MINUTES=0); check "shift run: bake 0 -> retire right after the SPA, no wait" 0 "$rc" "revision deactivate -g rg -n api --revision $OLD " '^sleep [1-9]'
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=true "${SP[@]}" API_SECURITY_FIX=true); check "shift run (S2): security fix -> previous retired before the SPA, no bake wait" 0 "$rc" 'security fix, retire the previous revision now' '^sleep [1-9]'
[ "$(first "revision deactivate -g rg -n api --revision $OLD ")" -lt "$(first SPA_PUBLISH)" ] && ok "shift run: security-fix retire precedes the SPA publish" || ko "shift run: security-fix retire order"
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=true "${SP[@]}" DEACT_EXIT=1); check "shift run: retire fails -> exit 1 at the end, after the SPA" 1 "$rc" 'revision clean-up is incomplete' ''
grep -q 'Storefront smoke test passed' "$T/out" && ok "shift run: clean-up failure does not stop the SPA publish" || ko "shift run: SPA after clean-up failure"
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=true LABEL_FAIL=1); check "shift run: label smoke fails -> no SPA" 22 "$rc" '' 'SPA_PUBLISH'
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=true LATEST_NAME=api--0000043); check "shift run (S1): latest revision changed under the deploy -> stops, no shift, no SPA" 1 "$rc" 'Not smoking or shifting' "$SET|SPA_PUBLISH"
rc=$(dp API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=true); [ "$(first SPA_PUBLISH)" -gt "$(first "$SET")" ] && ok "shift run: SPA publish only after the traffic shift" || ko "shift run: SPA before the shift"
for v in API_PREV_BAKE_MINUTES=121 API_PREV_BAKE_MINUTES=x API_SECURITY_FIX=yes; do
  rc=$(dp API_REVISION_ROLLOUT=labeled "$v"); check "invalid $v -> stops before anything changes" 1 "$rc" 'must be' 'ASPIRE_DEPLOY|revision list'
done
# off (default) is unchanged: SPA published, no revision commands, no bake.
rc=$(dp "${SP[@]}"); check "off: SPA published as before, no rollout commands, no bake" 0 "$rc" 'Storefront smoke test passed' 'revision (list|deactivate|label)|ingress traffic|^sleep [1-9]|HOLDING'

# --- Security S7: pipeline cutover (API_REVISION_ROLLOUT=cutover) after a hold: no deploy, commit-bound.
CO=(API_REVISION_ROLLOUT=cutover LABEL_AT=name)
rc=$(dp "${CO[@]}" "${SP[@]}"); check "cutover run: held revision of this commit -> re-smoke, shift, public hosts, SPA, bake, retire" 0 "$rc" 'Storefront smoke test passed'
check "cutover run: no aspire deploy, no migrations apply, no db-scripts start, no re-pin" 0 "$rc" 'Apply EF migrations: skipped \(cutover' 'ASPIRE_DEPLOY|containerapp job start|revision label add|migrations bundle'
check "cutover run: still verifies this commit's migrations are all applied" 0 "$rc" 'Migration history check passed'
check "cutover run: shift by revision name" 0 "$rc" "ingress traffic set -g rg -n api --revision-weight $NEW=100 $OLD=0 -o none" 'label-weight'
s="$(first "$SET")"; l="$(first "^curl POST https://$LBL/api/auth/login")"; h="$(first "^curl GET https://$FQDN/health/ready")"; sp="$(first SPA_PUBLISH)"; rt="$(first "revision deactivate -g rg -n api --revision $OLD ")"; c="$(first 'ARGGON_RELEASE_COMMIT')"
[ -n "$c" ] && [ -n "$l" ] && [ -n "$s" ] && [ -n "$h" ] && [ -n "$sp" ] && [ -n "$rt" ] && [ "$c" -lt "$l" ] && [ "$l" -lt "$s" ] && [ "$s" -lt "$h" ] && [ "$h" -lt "$sp" ] && [ "$sp" -lt "$rt" ] \
  && ok "cutover run: order commit check < label re-smoke < shift < public hosts < SPA < retire" || ko "cutover run: order"
check "cutover run (S7): SWA token through env only, never argv" 0 "$rc" '^swa deploy .* TOKEN_ENV=set$' 'fake-swa-key|--deployment-token'
rc=$(dp "${CO[@]}" "${SP[@]}" HELD_COMMIT=0000000000000000000000000000000000000000); check "cutover run (S7): held revision from another commit -> refuses before anything changes" 1 "$rc" 'Cutover refused, nothing changed: held revision api--0000042 was deployed from 0{40}' "$SET|SPA_PUBLISH|ASPIRE_DEPLOY|job start|label add|curl POST https://$LBL|migrations list"
rc=$(dp "${CO[@]}" "${SP[@]}" HELD_COMMIT=); check "cutover run (S7): held revision with no recorded commit -> refuses" 1 "$rc" 'no recorded release commit' "$SET|SPA_PUBLISH|ASPIRE_DEPLOY"
rc=$(dp "${CO[@]}" "${SP[@]}" BUILD_SOURCEVERSION=1111111111111111111111111111111111111111); check "cutover run (S7): BUILD_SOURCEVERSION is not the checkout -> refuses before any az change" 1 "$rc" 'is not BUILD_SOURCEVERSION' "$SET|SPA_PUBLISH|revision list"
# Architect H4 / Security N2: an unreadable checkout HEAD fails closed on labeled and cutover runs.
mkdir -p "$T/gitfail" "$T/gitempty"
printf '#!/usr/bin/env bash\necho "fatal: not a git repository" >&2\nexit 128\n' > "$T/gitfail/git"
printf '#!/usr/bin/env bash\nexit 0\n' > "$T/gitempty/git"; chmod +x "$T/gitfail/git" "$T/gitempty/git"
for g in gitfail gitempty; do
  for m in labeled cutover; do
    rc=$(dp API_REVISION_ROLLOUT=$m LABEL_AT=name "${SP[@]}" BUILD_SOURCEVERSION="$HEAD_SHA" PATH="$T/$g:$T/bin:/usr/bin:/bin")
    check "$m run (H4/N2): checkout HEAD unreadable ($g) -> refuses before any change" 1 "$rc" "Could not read the checkout's HEAD commit" "ASPIRE_DEPLOY|revision list|$SET|label add|SPA_PUBLISH|staticwebapp secrets"
  done
  rc=$(dp API_REVISION_ROLLOUT=labeled "${SP[@]}" PATH="$T/$g:$T/bin:/usr/bin:/bin")
  check "labeled run (H4/N2): no BUILD_SOURCEVERSION and no git HEAD ($g) -> refuses" 1 "$rc" "Could not read this run's commit" "ASPIRE_DEPLOY|revision list|$SET"
done
rc=$(dp "${SP[@]}" PATH="$T/gitfail:$T/bin:/usr/bin:/bin"); check "off, explicit DEPLOY_ENV=local (P3-1): the only run that skips the commit guard" 0 "$rc" '^swa deploy' "Could not read the checkout"
# Security P3-1: the commit guard runs on EVERY prod run, off included, before any Azure change.
NOCHG='ASPIRE_DEPLOY|migrations (list|bundle)|containerapp (hostname list|revision|ingress|job)|SPA_PUBLISH|staticwebapp secrets'
rc=$(dp "${SP[@]}" TF_BUILD=True BUILD_SOURCEVERSION="$HEAD_SHA"); check "off prod run (P3-1): checkout = BUILD_SOURCEVERSION -> guard passes, deploy continues" 0 "$rc" "Run commit check passed: checkout HEAD = BUILD_SOURCEVERSION = $HEAD_SHA"
rc=$(dp "${SP[@]}" TF_BUILD=True BUILD_SOURCEVERSION=1111111111111111111111111111111111111111); check "off prod run (P3-1): BUILD_SOURCEVERSION is not the checkout -> refuses before any change" 1 "$rc" 'is not BUILD_SOURCEVERSION' "$NOCHG"
rc=$(dp "${SP[@]}" TF_BUILD=True); check "off prod run (P3-1): empty BUILD_SOURCEVERSION under TF_BUILD -> fails closed (no HEAD fallback)" 1 "$rc" 'BUILD_SOURCEVERSION is empty in an Azure Pipelines run' "$NOCHG"
for g in gitfail gitempty; do
  rc=$(dp "${SP[@]}" TF_BUILD=True BUILD_SOURCEVERSION="$HEAD_SHA" PATH="$T/$g:$T/bin:/usr/bin:/bin"); check "off prod run (P3-1): checkout HEAD unreadable ($g) -> fails closed" 1 "$rc" "Could not read the checkout's HEAD commit" "$NOCHG"
done
rc=$(dp "${SP[@]}" DEPLOY_ENV= BUILD_SOURCEVERSION=1111111111111111111111111111111111111111); check "off, DEPLOY_ENV unset = prod (P3-1): mismatched commit -> refuses" 1 "$rc" 'is not BUILD_SOURCEVERSION' "$NOCHG"
rc=$(dp "${SP[@]}" DEPLOY_ENV=local AZURE_RESOURCE_GROUP=ArggonStoresProd BUILD_SOURCEVERSION=1111111111111111111111111111111111111111); check "off, prod resource group (P3-1): mismatched commit -> refuses" 1 "$rc" 'is not BUILD_SOURCEVERSION' "$NOCHG"
# The standalone gate (pipeline step runCommit, every prod run incl. migrateOnly).
cg() { (cd "$ROOT" && env -i PATH="${CG_PATH:-$T/bin:/usr/bin:/bin}" "$@" bash scripts/deploy/check-run-commit.sh) >"$T/out" 2>&1; echo $?; }
rc=$(cg TF_BUILD=True BUILD_SOURCEVERSION="$HEAD_SHA"); check "check-run-commit: match -> prints the commit" 0 "$rc" "^$HEAD_SHA\$"
rc=$(cg TF_BUILD=True); check "check-run-commit: TF_BUILD + empty BUILD_SOURCEVERSION -> exit 1" 1 "$rc" 'BUILD_SOURCEVERSION is empty'
rc=$(cg TF_BUILD=True BUILD_SOURCEVERSION=abc); check "check-run-commit: short BUILD_SOURCEVERSION -> exit 1" 1 "$rc" 'not a full sha'
rc=$(cg TF_BUILD=True BUILD_SOURCEVERSION=1111111111111111111111111111111111111111); check "check-run-commit: mismatch -> exit 1" 1 "$rc" 'is not BUILD_SOURCEVERSION'
rc=$(CG_PATH="$T/gitempty:$T/bin:/usr/bin:/bin" cg TF_BUILD=True BUILD_SOURCEVERSION="$HEAD_SHA"); check "check-run-commit: empty git HEAD -> exit 1" 1 "$rc" "Could not read the checkout's HEAD commit"
rc=$(cg); check "check-run-commit: outside ADO, no BUILD_SOURCEVERSION -> uses HEAD" 0 "$rc" "^$HEAD_SHA\$"
rc=$(dp API_REVISION_ROLLOUT=cutover "${SP[@]}"); check "cutover run: rel not pinned by name (no hold) -> refuses" 1 "$rc" 'No held revision' "$SET|SPA_PUBLISH|ASPIRE_DEPLOY"
rc=$(dp "${CO[@]}" "${SP[@]}" LATEST_NAME=api--0000043); check "cutover run (S1): revision created during the hold -> refuses, no shift, no SPA" 1 "$rc" 'Cutover refused, traffic NOT changed' "$SET|SPA_PUBLISH"
rc=$(dp "${CO[@]}" "${SP[@]}" LABEL_FAIL=1); check "cutover run: label re-smoke fails -> no shift, no SPA" 22 "$rc" 'traffic NOT shifted' "$SET|SPA_PUBLISH"
rc=$(dp "${CO[@]}" "${SP[@]}" POST_SHIFT_FAIL=1); check "cutover run: public host fails after the shift -> rollback printed, no SPA" 22 "$rc" "Roll back now: az containerapp ingress traffic set -g rg -n api --revision-weight $OLD=100 $NEW=0" 'SPA_PUBLISH'
rc=$(dp "${CO[@]}" "${SP[@]}" API_SECURITY_FIX=true); check "cutover run: security fix -> previous retired before the SPA, no bake" 0 "$rc" 'security fix, retire the previous revision now' '^sleep [1-9]'
rc=$(dp "${CO[@]}"); check "cutover run (S8): SPA publish fails -> retire command printed" 43 "$rc" "retire it with AZURE_RESOURCE_GROUP=rg scripts/deploy/api-revision-rollout.sh retire $OLD $NEW"
rc=$(dp "${CO[@]}" API_TRAFFIC_SHIFT=true); check "cutover run: apiTrafficShift=true too -> refuses (cutover always shifts)" 1 "$rc" 'a cutover run always shifts' 'revision list|ASPIRE_DEPLOY'
rc=$(dp "${CO[@]}" DRY_RUN=1); check "cutover run: DRY_RUN checks the commit and prints the plan, changes nothing" 0 "$rc" "DRY RUN: a real cutover run would re-smoke $NEW" "$SET|SPA_PUBLISH|ASPIRE_DEPLOY|revision deactivate"
rc=$(dp "${CO[@]}" "${SP[@]}" SPA_EXPECT=https://$D/ BOUND_HOSTS=$D API_CUSTOM_DOMAIN=$D API_CUSTOM_DOMAIN_CERTIFICATE=$C); check "cutover run + custom domain: binding kept, domain smoked after the shift" 0 "$rc" "Custom domain $D still bound after the traffic shift"
rc=$(dp "${SP[@]}"); check "off (S7): SWA token through env only, never argv" 0 "$rc" '^swa deploy .* TOKEN_ENV=set$' 'fake-swa-key|--deployment-token|api-release-commit'
# Security N3: under Azure Pipelines the token is registered as a secret (masked) right after it is fetched.
rc=$(dp "${SP[@]}" TF_BUILD=True BUILD_SOURCEVERSION="$HEAD_SHA"); check "off (N3): TF_BUILD -> SWA token registered with task.setsecret" 0 "$rc" '^##vso\[task\.setsecret\]fake-swa-key$' '--deployment-token'
[ "$(grep -c 'fake-swa-key' "$T/stdout")" = 1 ] && ok "off (N3): the token appears only in the setsecret command" || ko "off (N3): token printed elsewhere"
s1="$(grep -n 'task.setsecret' "$T/stdout" | head -1 | cut -d: -f1)"; [ -n "$s1" ] && [ "$(first 'staticwebapp secrets list')" -lt "$(first '^swa deploy')" ] && ok "off (N3): setsecret before swa deploy" || ko "off (N3): setsecret order"
echo "api-revision-rollout harness: $pass passed, $fail failed"
[ "$fail" = 0 ]
