#!/usr/bin/env bash
# Hermetic tests for scripts/deploy/post-deploy-smoke.sh (prod deploy smoke gaps). Fake az, curl
# and sleep through the AZ/CURL/SLEEP seams; no network, no Azure. Needs bash and jq.
#   scripts/tests/post-deploy-smoke.test.sh [repo-root]
# No `set -e`: every case runs, failures are listed, exit 1 if any failed.
set -uo pipefail
ROOT="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
fail=0; pass=0
MARK="JWTxSECRETxMARK"
mkdir -p "$T/bin"
# Fake az: job execution status sequence (EXEC_STATUSES, space separated, one per call),
# revision names (LATEST/READY) and revision state (ACTIVE/HEALTH/PROV/RUNNING).
cat > "$T/bin/az" <<'SH'
#!/usr/bin/env bash
echo "az $*" >> "$LOG"
case "$*" in
  "containerapp job execution show"*)
    n=$(( $(cat "$T_STATE" 2>/dev/null || echo 0) + 1 )); echo "$n" > "$T_STATE"
    set -- ${EXEC_STATUSES:-Succeeded}; i=$n; [ "$i" -le $# ] || i=$#; eval echo "\${$i}"; exit 0 ;;
  *"PosSettings__MercadoPago__FallbackEnabled"*)
    [ "${AZ_FAIL-}" = 1 ] && exit 1
    case "$*" in
      *secretRef*) printf '%s\n' "${FALLBACK_SECRET_REF-}"; exit 0 ;;
      *) printf '%s\n' "${FALLBACK_VALUE-}"; exit 0 ;;
    esac ;;
  "containerapp show"*) printf '%s\n%s\n' "${LATEST-api--0000020}" "${READY-api--0000020}"; exit 0 ;;
  "containerapp revision show"*) printf '%s\n%s\n%s\n%s\n' "${ACTIVE-true}" "${HEALTH-Healthy}" "${PROV-Provisioned}" "${RUNNING-Running}"; exit 0 ;;
esac
exit 1
SH
# Fake curl: logs argv and stdin (the header file), writes BODY to -o, optional -D headers, prints CODE.
cat > "$T/bin/curl" <<'SH'
#!/usr/bin/env bash
echo "curl $*" >> "$LOG"
out=""; dump=""; prev=""; hdr=0
for a in "$@"; do
  [ "$prev" = "-o" ] && out="$a"
  [ "$prev" = "-D" ] && dump="$a"
  [ "$prev" = "-H" ] && [ "$a" = "@-" ] && hdr=1
  prev="$a"
done
[ "$hdr" = 1 ] && { echo "STDIN_HDR=$(cat)" >> "$T_HDR"; }
[ -n "$out" ] && [ "$out" != /dev/null ] && printf '%s' "${BODY-}" > "$out"
if [ -n "$dump" ]; then
  if [ -n "${HEADERS+x}" ]; then printf '%s' "$HEADERS" > "$dump"
  elif [ -n "${STS_HEADER+x}" ]; then printf 'HTTP/1.1 200 OK
Strict-Transport-Security: %s

' "${STS_HEADER}" > "$dump"
  else printf 'HTTP/1.1 302 Found
Location: %s

' "${LOCATION-https://pos.example/inventory/store-settings?oauth=error}" > "$dump"
  fi
fi
printf '%s' "${CODE:-200}"
SH
printf '#!/usr/bin/env bash\necho "sleep $*" >> "$LOG"\n' > "$T/bin/sleep"
chmod +x "$T/bin/"*

ok() { pass=$((pass+1)); echo "ok   $1"; }
ko() { fail=$((fail+1)); echo "FAIL $1"; sed 's/^/     /' "$T/out"; }
run() { : > "$T/log"; : > "$T/hdr"; rm -f "$T/state"; local input="$1"; shift
  (cd "$ROOT" && printf '%s' "$input" | env -i PATH="/usr/bin:/bin" LOG="$T/log" T_STATE="$T/state" T_HDR="$T/hdr" \
    AZ="$T/bin/az" CURL="$T/bin/curl" SLEEP="$T/bin/sleep" AZURE_RESOURCE_GROUP=rg "$@" scripts/deploy/post-deploy-smoke.sh $ARGS) >"$T/stdout" 2>&1
  local rc=$?; cat "$T/stdout" "$T/log" > "$T/out"; echo $rc; }
check() { # name want-exit [grep-must] [grep-must-not]
  local name="$1" want="$2"; shift 2; local rc; rc="$(run "${IN:-}" "$@")"; local good=1
  [ "$rc" = "$want" ] || good=0
  [ -z "${MUST:-}" ] || grep -qE -- "$MUST" "$T/out" || good=0
  [ -z "${MUSTNOT:-}" ] || ! grep -qE -- "$MUSTNOT" "$T/out" || good=0
  [ $good = 1 ] && ok "$name" || ko "$name (exit $rc, want $want)"; MUST=""; MUSTNOT=""; IN=""; }

# db-scripts job result
ARGS="db-scripts db-scripts-abc12" MUST='Succeeded' check "db-scripts: Succeeded passes" 0
ARGS="db-scripts db-scripts-abc12" MUST='Running \(waited 0s\).*|Succeeded' check "db-scripts: polls Running until Succeeded" 0 "EXEC_STATUSES=Running Running Succeeded"
[ "$(grep -c 'job execution show' "$T/log")" = 3 ] && ok "db-scripts: polled 3 times" || ko "db-scripts: poll count"
ARGS="db-scripts db-scripts-abc12" MUST='ended Failed' check "db-scripts: Failed fails the deploy" 1 "EXEC_STATUSES=Running Failed"
ARGS="db-scripts db-scripts-abc12" MUST='ended Stopped' check "db-scripts: Stopped fails" 1 "EXEC_STATUSES=Stopped"
ARGS="db-scripts db-scripts-abc12" MUST='still .Running. after 30s' check "db-scripts: timeout fails" 1 "EXEC_STATUSES=Running" DB_SCRIPTS_TIMEOUT=30 SMOKE_POLL_SECONDS=10
ARGS="db-scripts" MUST='missing or invalid' MUSTNOT='execution show' check "db-scripts: missing execution name exits 2" 2
ARGS='db-scripts x;rm' MUST='missing or invalid' MUSTNOT='execution show' check "db-scripts: invalid execution name exits 2" 2
ARGS="db-scripts e1" MUST='DB_SCRIPTS_TIMEOUT is invalid' check "db-scripts: invalid timeout exits 2" 2 DB_SCRIPTS_TIMEOUT=15m
ARGS="db-scripts e1" MUST='still .vsotask.setvariable.' MUSTNOT='##vso\[task.setvariable' check "db-scripts: Azure text is sanitized (no ##vso injection)" 1 'EXEC_STATUSES=##vso[task.setvariable' DB_SCRIPTS_TIMEOUT=0

# revision health
ARGS="revision" MUST='api revision check passed' check "revision: active, Healthy, Provisioned, Running passes" 0
ARGS="revision" MUST='not the latest ready revision.*after 6 attempts.*section 8' check "revision: latest != ready fails after retries, with rollback hint" 1 LATEST=api--0000021 READY=api--0000020
[ "$(grep -c '^sleep' "$T/log")" = 5 ] && ok "revision: 5 sleeps between 6 attempts" || ko "revision: retry count"
ARGS="revision" MUST='after 2 attempts' check "revision: REVISION_RETRIES honoured" 1 ACTIVE=false REVISION_RETRIES=2
ARGS="revision" MUST='REVISION_RETRIES is invalid' check "revision: invalid REVISION_RETRIES exits 2" 2 REVISION_RETRIES=x
ARGS="revision" MUST='is not active' check "revision: inactive fails" 1 ACTIVE=false
ARGS="revision" MUST="health is 'Unhealthy'" check "revision: Unhealthy fails" 1 HEALTH=Unhealthy
ARGS="revision" MUST="provisioning is 'Failed'" check "revision: provisioning Failed fails" 1 PROV=Failed
ARGS="revision" MUST="running state is 'Stopped'" check "revision: Stopped fails" 1 RUNNING=Stopped
ARGS="revision" MUST='passed' check "revision: RunningAtMaxScale passes" 0 RUNNING=RunningAtMaxScale
ARGS="revision" MUST='Could not read' check "revision: no revision name fails" 1 LATEST= READY=

# logged-in read
ARGS="auth-read api.example.io" IN="$MARK" MUST='Logged-in read passed' check "auth-read: 200 + Items passes" 0 'BODY={"items":[],"page":1,"pageSize":1,"totalCount":0}'
grep -q "STDIN_HDR=Authorization: Bearer $MARK" "$T/hdr" && ok "auth-read: token sent as header on stdin" || ko "auth-read: header on stdin"
grep -q "$MARK" "$T/log" "$T/stdout" && ko "auth-read: token in argv or output" || ok "auth-read: token not in argv or output"
grep -q 'https://api.example.io/api/products?page=1&pageSize=1' "$T/log" && ok "auth-read: GET /api/products page 1 size 1" || ko "auth-read: url"
ARGS="auth-read api.example.io" IN="$MARK" MUST='returned HTTP 401' check "auth-read: 401 fails" 1 CODE=401 BODY=
ARGS="auth-read api.example.io" IN="$MARK" MUST='returned HTTP 500' check "auth-read: 500 fails" 1 CODE=500 BODY=
ARGS="auth-read api.example.io" IN="$MARK" MUST='Items array' MUSTNOT='secret-tenant' check "auth-read: wrong shape fails, body not printed" 1 'BODY={"error":"secret-tenant"}'
ARGS="auth-read api.example.io" IN="" MUST='token on stdin' MUSTNOT='^curl' check "auth-read: no token exits 2" 2
ARGS='auth-read evil.io/x?' IN="$MARK" MUST='FQDN is invalid' MUSTNOT='^curl' check "auth-read: invalid FQDN exits 2" 2

# unauthenticated API read (replaces the webhook GET check: the SPA fallback answers GETs with 200)
ARGS="anon-api api.example.io" MUST='-> 401' check "anon-api: 401 passes" 0 CODE=401
grep -q -- '-X GET https://api.example.io/api/products?page=1&pageSize=1' "$T/log" && ok "anon-api: GET /api/products" || ko "anon-api: url"
grep -qE -- 'Authorization| -d | --data|-H @-' "$T/log" && ko "anon-api: sends credentials or a body" || ok "anon-api: no credentials, no body"
# Zero-percent rollout (deploy-prod.sh API_REVISION_ROLLOUT=labeled): before the shift a failure must
# not claim the new version is live.
ARGS="anon-api api.example.io" MUST='previous revision keeps 100% of traffic, nothing to roll back' MUSTNOT='already live' check "rollout at 0%: failure hint says the previous revision keeps 100%" 1 CODE=200 SMOKE_REVISION_AT_ZERO=1
ARGS="anon-api api.example.io" MUST='already live' check "default: failure hint says the new version is live" 1 CODE=200
ARGS="anon-api api.example.io" MUST='SPA fallback.*section 8' check "anon-api: 200 (fallback or auth off) fails with rollback hint" 1 CODE=200
ARGS="anon-api api.example.io" MUST='HTTP 502' check "anon-api: 5xx fails" 1 CODE=502
ARGS="anon-api api.example.io" MUST='HTTP 000' check "anon-api: no answer fails" 1 CODE=000
ARGS='anon-api evil.io/x?' MUST='FQDN is invalid' MUSTNOT='^curl' check "anon-api: invalid FQDN exits 2" 2

# payment readiness (/health/ready includes mercado_pago)
ARGS="ready-mp api.example.io" MUST='mercado_pago=Healthy' check "ready-mp: 200 + mercado_pago Healthy passes" 0 'BODY={"status":"Healthy","entries":{"PostgreSQL":{"status":"Healthy"},"mercado_pago":{"status":"Healthy"}}}'
grep -q 'https://api.example.io/health/ready' "$T/log" && ok "ready-mp: GET /health/ready" || ko "ready-mp: url"
ARGS="ready-mp api.example.io" MUST='returned HTTP 503' check "ready-mp: non-200 fails" 1 'CODE=503 BODY={"status":"Unhealthy","entries":{}}'
ARGS="ready-mp api.example.io" MUST='missing entries.mercado_pago' check "ready-mp: missing mercado_pago fails" 1 'BODY={"status":"Healthy","entries":{"PostgreSQL":{"status":"Healthy"}}}'
ARGS="ready-mp api.example.io" MUST='type=warning' MUSTNOT='type=error' check "ready-mp: Degraded warns (exit 0)" 0 'BODY={"status":"Degraded","entries":{"mercado_pago":{"status":"Degraded"}}}'
ARGS="ready-mp api.example.io" MUST="mercado_pago status is 'Unhealthy'" check "ready-mp: Unhealthy fails" 1 'BODY={"status":"Unhealthy","entries":{"mercado_pago":{"status":"Unhealthy"}}}'
ARGS='ready-mp evil.io/x?' MUST='FQDN is invalid' MUSTNOT='^curl' check "ready-mp: invalid FQDN exits 2" 2

# OAuth callback without code/state -> 302 error redirect
ARGS="oauth-callback api.example.io" MUST='oauth/callback -> 302' check "oauth-callback: 302 to store-settings?oauth=error passes" 0 CODE=302
grep -q 'https://api.example.io/api/stores/settings/mercadopago/oauth/callback' "$T/log" && ok "oauth-callback: callback URL" || ko "oauth-callback: url"
grep -qE -- '-L |--location' "$T/log" && ko "oauth-callback: followed redirects" || ok "oauth-callback: no follow redirects"
ARGS="oauth-callback api.example.io" MUST='want 302' check "oauth-callback: 200 fails" 1 CODE=200
ARGS="oauth-callback api.example.io" MUST='does not point at /inventory/store-settings' check "oauth-callback: wrong Location fails" 1 CODE=302 LOCATION=https://evil.example/
ARGS="oauth-callback api.example.io" MUST='missing oauth=error' check "oauth-callback: success Location without a code fails" 1 CODE=302 LOCATION='https://pos.example/inventory/store-settings?oauth=success'
ARGS='oauth-callback evil.io/x?' MUST='FQDN is invalid' MUSTNOT='^curl' check "oauth-callback: invalid FQDN exits 2" 2

# unsigned webhook reject
ARGS="webhook-reject api.example.io" MUST='-> 403' check "webhook-reject: 403 passes" 0 CODE=403
grep -q -- '-X POST' "$T/log" && grep -q 'https://api.example.io/api/webhooks/mercadopago' "$T/log" && ok "webhook-reject: POST webhook" || ko "webhook-reject: url"
grep -qE -- 'x-signature|Authorization' "$T/log" && ko "webhook-reject: sent a signature" || ok "webhook-reject: no signature header"
ARGS="webhook-reject api.example.io" MUST='-> 503' check "webhook-reject: 503 (unresolved store) passes" 0 CODE=503
ARGS="webhook-reject api.example.io" MUST='must be rejected' check "webhook-reject: 200 fails" 1 CODE=200
ARGS="webhook-reject api.example.io" MUST='want 403' check "webhook-reject: SMOKE_WEBHOOK_CLIENTE + 503 fails" 1 CODE=503 SMOKE_WEBHOOK_CLIENTE=00000000-0000-0000-0000-000000000001
ARGS="webhook-reject api.example.io" MUST='must be a GUID' check "webhook-reject: bad cliente exits 2" 2 SMOKE_WEBHOOK_CLIENTE=not-a-guid
ARGS='webhook-reject evil.io/x?' MUST='FQDN is invalid' MUSTNOT='^curl' check "webhook-reject: invalid FQDN exits 2" 2

# fallback flag off (az read-only)
ARGS="fallback-off" MUST='fallback is off' check "fallback-off: absent passes" 0
ARGS="fallback-off" MUST='fallback is off' check "fallback-off: false passes" 0 FALLBACK_VALUE=false
ARGS="fallback-off" MUST="want false/absent" check "fallback-off: true fails" 1 FALLBACK_VALUE=true
ARGS="fallback-off" MUST='secretRef' check "fallback-off: secretRef fails closed" 1 FALLBACK_SECRET_REF=mp-fallback-secret
ARGS="fallback-off" MUST='az containerapp show failed' check "fallback-off: az failure fails closed" 1 AZ_FAIL=1

# HSTS (#982)
ARGS="hsts api.example.io" MUST='HSTS ok' check "hsts: max-age 31536000 passes" 0 'STS_HEADER=max-age=31536000; includeSubDomains'
grep -q 'https://api.example.io/health' "$T/log" && ok "hsts: default path /health" || ko "hsts: url"
ARGS="hsts api.example.io /api/products" MUST='HSTS ok' check "hsts: custom path passes" 0 'STS_HEADER=max-age=31536000'
grep -q 'https://api.example.io/api/products' "$T/log" && ok "hsts: custom path url" || ko "hsts: custom url"
ARGS="hsts api.example.io" MUST='missing Strict-Transport-Security' check "hsts: missing header fails" 1 HEADERS=$'HTTP/1.1 200 OK\r\nContent-Type: text/plain\r\n\r\n'
ARGS="hsts api.example.io" MUST='below 31536000' check "hsts: short max-age fails" 1 'STS_HEADER=max-age=3600'
ARGS="hsts api.example.io" MUST='HSTS SWA ok' check "hsts: optional SWA edge passes" 0 'STS_HEADER=max-age=31536000' SMOKE_SWA_FQDN=swa.example.io
ARGS='hsts evil.io/x?' MUST='FQDN is invalid' MUSTNOT='^curl' check "hsts: invalid FQDN exits 2" 2

ARGS="bogus" check "usage error exits 2" 2

# deploy-prod.sh wires every check (static: the harness for the deploy script stops at aspire).
for s in 'apply-migrations.sh verify' 'post-deploy-smoke.sh revision' 'post-deploy-smoke.sh auth-read' 'post-deploy-smoke.sh anon-api' 'post-deploy-smoke.sh hsts' 'post-deploy-smoke.sh ready-mp' 'post-deploy-smoke.sh oauth-callback' 'post-deploy-smoke.sh webhook-reject' 'post-deploy-smoke.sh fallback-off' 'post-deploy-smoke.sh db-scripts "\$db_exec"'; do
  grep -qF -- "${s//\\/}" "$ROOT/scripts/deploy/deploy-prod.sh" && ok "deploy-prod.sh calls $s" || { fail=$((fail+1)); echo "FAIL deploy-prod.sh does not call $s"; }
done

echo "post-deploy-smoke harness: $pass passed, $fail failed"
[ "$fail" = 0 ]
