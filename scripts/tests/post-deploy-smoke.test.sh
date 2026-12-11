#!/usr/bin/env bash
set -uo pipefail

ROOT="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
fail=0; pass=0
MARK="JWTxSECRETxMARK"
mkdir -p "$T/bin"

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
run() { : > "$T/log"; : > "$T/hdr"; local input="$1"; shift
  (cd "$ROOT" && printf '%s' "$input" | env -i PATH="/usr/bin:/bin" LOG="$T/log" T_HDR="$T/hdr" \
    CURL="$T/bin/curl" SLEEP="$T/bin/sleep" "$@" scripts/deploy/post-deploy-smoke.sh $ARGS) >"$T/stdout" 2>&1
  local rc=$?; cat "$T/stdout" "$T/log" > "$T/out"; echo $rc; }
check() {
  local name="$1" want="$2"; shift 2; local rc; rc="$(run "${IN:-}" "$@")"; local good=1
  [ "$rc" = "$want" ] || good=0
  [ -z "${MUST:-}" ] || grep -qE -- "$MUST" "$T/out" || good=0
  [ -z "${MUSTNOT:-}" ] || ! grep -qE -- "$MUSTNOT" "$T/out" || good=0
  [ $good = 1 ] && ok "$name" || ko "$name (exit $rc, want $want)"; MUST=""; MUSTNOT=""; IN=""; }


ARGS="auth-read api.example.io" IN="$MARK" MUST='Logged-in read passed' check "auth-read: 200 + Items passes" 0 'BODY={"items":[],"page":1,"pageSize":1,"totalCount":0}'
grep -q "STDIN_HDR=Authorization: Bearer $MARK" "$T/hdr" && ok "auth-read: token sent as header on stdin" || ko "auth-read: header on stdin"
grep -q "$MARK" "$T/log" "$T/stdout" && ko "auth-read: token in argv or output" || ok "auth-read: token not in argv or output"
grep -q 'https://api.example.io/api/products?page=1&pageSize=1' "$T/log" && ok "auth-read: GET /api/products page 1 size 1" || ko "auth-read: url"
ARGS="auth-read api.example.io" IN="$MARK" MUST='returned HTTP 401' check "auth-read: 401 fails" 1 CODE=401 BODY=
ARGS="auth-read api.example.io" IN="$MARK" MUST='returned HTTP 500' check "auth-read: 500 fails" 1 CODE=500 BODY=
ARGS="auth-read api.example.io" IN="$MARK" MUST='Items array' MUSTNOT='secret-tenant' check "auth-read: wrong shape fails, body not printed" 1 'BODY={"error":"secret-tenant"}'
ARGS="auth-read api.example.io" IN="" MUST='token on stdin' MUSTNOT='^curl' check "auth-read: no token exits 2" 2
ARGS='auth-read evil.io/x?' IN="$MARK" MUST='FQDN is invalid' MUSTNOT='^curl' check "auth-read: invalid FQDN exits 2" 2


ARGS="anon-api api.example.io" MUST='-> 401' check "anon-api: 401 passes" 0 CODE=401
grep -q -- '-X GET https://api.example.io/api/products?page=1&pageSize=1' "$T/log" && ok "anon-api: GET /api/products" || ko "anon-api: url"
grep -qE -- 'Authorization| -d | --data|-H @-' "$T/log" && ko "anon-api: sends credentials or a body" || ok "anon-api: no credentials, no body"


ARGS="anon-api api.example.io" MUST='already live' check "default: failure hint says the new version is live" 1 CODE=200
ARGS="anon-api api.example.io" MUST='SPA fallback.*rollback mode of deploy\.yml' check "anon-api: 200 (fallback or auth off) fails with rollback hint" 1 CODE=200
ARGS="anon-api api.example.io" MUST='HTTP 502' check "anon-api: 5xx fails" 1 CODE=502
ARGS="anon-api api.example.io" MUST='HTTP 000' check "anon-api: no answer fails" 1 CODE=000
ARGS='anon-api evil.io/x?' MUST='FQDN is invalid' MUSTNOT='^curl' check "anon-api: invalid FQDN exits 2" 2


ARGS="ready-mp api.example.io" MUST='mercado_pago=Healthy' check "ready-mp: 200 + mercado_pago Healthy passes" 0 'BODY={"status":"Healthy","entries":{"PostgreSQL":{"status":"Healthy"},"mercado_pago":{"status":"Healthy"}}}'
grep -q 'https://api.example.io/health/ready' "$T/log" && ok "ready-mp: GET /health/ready" || ko "ready-mp: url"
ARGS="ready-mp api.example.io" MUST='returned HTTP 503' check "ready-mp: non-200 fails" 1 'CODE=503 BODY={"status":"Unhealthy","entries":{}}'
ARGS="ready-mp api.example.io" MUST='missing entries.mercado_pago' check "ready-mp: missing mercado_pago fails" 1 'BODY={"status":"Healthy","entries":{"PostgreSQL":{"status":"Healthy"}}}'
ARGS="ready-mp api.example.io" MUST='Degraded.*warning' MUSTNOT='type=warning' check "ready-mp: Degraded warns (exit 0)" 0 'BODY={"status":"Degraded","entries":{"mercado_pago":{"status":"Degraded"}}}'
ARGS="ready-mp api.example.io" MUST="mercado_pago status is 'Unhealthy'" check "ready-mp: Unhealthy fails" 1 'BODY={"status":"Unhealthy","entries":{"mercado_pago":{"status":"Unhealthy"}}}'
ARGS='ready-mp evil.io/x?' MUST='FQDN is invalid' MUSTNOT='^curl' check "ready-mp: invalid FQDN exits 2" 2


ARGS="oauth-callback api.example.io" MUST='oauth/callback -> 302' check "oauth-callback: 302 to store-settings?oauth=error passes" 0 CODE=302
grep -q 'https://api.example.io/api/stores/settings/mercadopago/oauth/callback' "$T/log" && ok "oauth-callback: callback URL" || ko "oauth-callback: url"
grep -qE -- '-L |--location' "$T/log" && ko "oauth-callback: followed redirects" || ok "oauth-callback: no follow redirects"
ARGS="oauth-callback api.example.io" MUST='want 302' check "oauth-callback: 200 fails" 1 CODE=200
ARGS="oauth-callback api.example.io" MUST='does not point at /inventory/store-settings' check "oauth-callback: wrong Location fails" 1 CODE=302 LOCATION=https://evil.example/
ARGS="oauth-callback api.example.io" MUST='missing oauth=error' check "oauth-callback: success Location without a code fails" 1 CODE=302 LOCATION='https://pos.example/inventory/store-settings?oauth=success'
ARGS='oauth-callback evil.io/x?' MUST='FQDN is invalid' MUSTNOT='^curl' check "oauth-callback: invalid FQDN exits 2" 2


ARGS="webhook-reject api.example.io" MUST='-> 403' check "webhook-reject: 403 passes" 0 CODE=403
grep -q -- '-X POST' "$T/log" && grep -q 'https://api.example.io/api/webhooks/mercadopago' "$T/log" && ok "webhook-reject: POST webhook" || ko "webhook-reject: url"
grep -qE -- 'x-signature|Authorization' "$T/log" && ko "webhook-reject: sent a signature" || ok "webhook-reject: no signature header"
ARGS="webhook-reject api.example.io" MUST='-> 503' check "webhook-reject: 503 (unresolved store) passes" 0 CODE=503
ARGS="webhook-reject api.example.io" MUST='must be rejected' check "webhook-reject: 200 fails" 1 CODE=200
ARGS="webhook-reject api.example.io" MUST='want 403' check "webhook-reject: SMOKE_WEBHOOK_CLIENTE + 503 fails" 1 CODE=503 SMOKE_WEBHOOK_CLIENTE=00000000-0000-0000-0000-000000000001
ARGS="webhook-reject api.example.io" MUST='must be a GUID' check "webhook-reject: bad cliente exits 2" 2 SMOKE_WEBHOOK_CLIENTE=not-a-guid
ARGS='webhook-reject evil.io/x?' MUST='FQDN is invalid' MUSTNOT='^curl' check "webhook-reject: invalid FQDN exits 2" 2


ARGS="hsts api.example.io" MUST='HSTS ok' check "hsts: max-age 31536000 passes" 0 'STS_HEADER=max-age=31536000; includeSubDomains'
grep -q 'https://api.example.io/health' "$T/log" && ok "hsts: default path /health" || ko "hsts: url"
ARGS="hsts api.example.io /api/products" MUST='HSTS ok' check "hsts: custom path passes" 0 'STS_HEADER=max-age=31536000'
grep -q 'https://api.example.io/api/products' "$T/log" && ok "hsts: custom path url" || ko "hsts: custom url"
ARGS="hsts api.example.io" MUST='missing Strict-Transport-Security' check "hsts: missing header fails" 1 HEADERS=$'HTTP/1.1 200 OK\r\nContent-Type: text/plain\r\n\r\n'
ARGS="hsts api.example.io" MUST='below 31536000' check "hsts: short max-age fails" 1 'STS_HEADER=max-age=3600'
ARGS="hsts api.example.io" MUST='HSTS site ok' check "hsts: optional site host passes" 0 'STS_HEADER=max-age=31536000' SMOKE_SITE_FQDN=site.example.io
ARGS='hsts evil.io/x?' MUST='FQDN is invalid' MUSTNOT='^curl' check "hsts: invalid FQDN exits 2" 2

ARGS="bogus" check "usage error exits 2" 2
ARGS="db-scripts x" check "retired db-scripts subcommand prints the usage" 2
ARGS="revision" check "retired revision subcommand prints the usage" 2
ARGS="fallback-off" check "retired fallback-off subcommand prints the usage" 2


grep -qE '##vso|AZURE_RESOURCE_GROUP|SWA|azurestaticapps|azurecontainerapps' "$ROOT/scripts/deploy/post-deploy-smoke.sh" \
  && { fail=$((fail+1)); echo "FAIL post-deploy-smoke.sh still carries Azure-only text"; } \
  || ok "post-deploy-smoke.sh carries no Azure-only text"

echo "post-deploy-smoke harness: $pass passed, $fail failed"
[ "$fail" = 0 ]
