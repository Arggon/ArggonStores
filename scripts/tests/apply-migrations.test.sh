#!/usr/bin/env bash
# Hermetic tests for scripts/deploy/apply-migrations.sh and the #820 migrations gate in
# scripts/deploy/deploy-prod.sh. Fake `az`, `dotnet`, bundle, aspire, curl, npm and swa shims
# on PATH; no network, no database, no Azure. Needs bash, base64 and jq.
#   scripts/tests/apply-migrations.test.sh [repo-root]
# No `set -e`: every case runs, failures are listed, exit 1 if any failed.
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
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
fail=0; pass=0
OID="11111111-2222-3333-4444-555555555555"
MARK="TOKxSECRETxMARK"   # unique marker inside the fake token's signature
payload="$(printf '{"oid":"%s","aud":"https://ossrdbms-aad.database.windows.net"}' "$OID" | base64 | tr -d '=\n' | tr '/+' '_-')"
TOKEN="eyJhbGciOiJSUzI1NiJ9.${payload}.${MARK}"

mkdir -p "$T/bin" "$T/tmp"
# Fake az: token (AZ_TOKEN_EXIT / AZ_TOKEN_EMPTY), Entra admin list (ADMIN_NAME, empty = not
# an admin), anything else prints x (deploy-prod.sh resource lookups).
cat > "$T/bin/az" <<SH
#!/usr/bin/env bash
echo "az \$*" >> "\$LOG"
case "\$*" in
  "account get-access-token"*) [ "\${AZ_TOKEN_EXIT:-0}" = 0 ] || exit "\$AZ_TOKEN_EXIT"; [ -n "\${AZ_TOKEN_EMPTY:-}" ] || echo "$TOKEN"; exit 0 ;;
  "containerapp hostname list"*) [ "\${HOSTLIST_EXIT:-0}" = 0 ] || { echo "ERROR: (ResourceNotFound) hostname lookup failed" >&2; exit "\$HOSTLIST_EXIT"; }; printf '%s' "\${BOUND_HOSTS:-}"; exit 0 ;;
  "containerapp show"*"ingress.fqdn"*) echo "\${FAKE_FQDN:-x}"; exit 0 ;;
  "staticwebapp show"*"defaultHostname"*) echo "\${FAKE_SWA_HOST:-x}"; exit 0 ;;
  "staticwebapp hostname list"*)
    [ "\${SWA_HOSTLIST_EXIT:-0}" = 0 ] || { echo "ERROR: (ResourceNotFound) SWA hostname lookup failed" >&2; exit "\$SWA_HOSTLIST_EXIT"; }
    printf '%s' "\${SWA_BOUND_HOSTS:-}"; exit 0 ;;
  "postgres flexible-server microsoft-entra-admin list"*)
    case "\$*" in *"$OID"*) echo "\${ADMIN_NAME-arggonstores-prod-deploy}" ;; *) echo "None" ;; esac; exit 0 ;;
esac
echo x
SH
cat > "$T/bin/dotnet" <<'SH'
#!/usr/bin/env bash
echo "dotnet $*" >> "$LOG"
echo "ENV_CONN[$1 $2 $3]=$ConnectionStrings__DefaultConnection" >> "$LOG"
case "$1 $2 $3" in
  "tool restore "*) exit 0 ;;
  "restore "*) exit 0 ;;
  "ef migrations list") if [ -n "${LIST_STDOUT:-}" ]; then printf '%s
' "$LIST_STDOUT"; elif [ -n "${LIST_UNREACHABLE:-}" ]; then echo "An error occurred while accessing the database. Continuing without the information provided by the database."; echo "20260101000000_Init"; echo "20261020000000_New"; echo "Pending status not shown."; else echo "Build started..."; echo "20260101000000_Init"; echo "20261020000000_New (Pending)"; echo "20261021000000_Next (Pending)"; fi; [ -z "${LIST_OUT:-}" ] || echo "$LIST_OUT" >&2; exit "${LIST_EXIT:-0}" ;;
  "ef migrations bundle")
    [ "${BUILD_EXIT:-0}" = 0 ] || exit "$BUILD_EXIT"
    out=""; prev=""; for a in "$@"; do [ "$prev" = "-o" ] && out="$a"; prev="$a"; done
    printf '#!/usr/bin/env bash\necho "bundle $*" >> "$LOG"\necho "ENV_CONN[bundle]=$ConnectionStrings__DefaultConnection" >> "$LOG"\n[ -z "${BUNDLE_OUT:-}" ] || echo "$BUNDLE_OUT"\nexit ${BUNDLE_EXIT:-0}\n' > "$out"; chmod +x "$out"; exit 0 ;;
esac
exit 0
SH
for t in npm swa; do printf '#!/usr/bin/env bash\necho "%s $*" >> "$LOG"\necho x\n' "$t" > "$T/bin/$t"; done
# Fake curl. deploy-prod.sh: the PUBLIC_ORIGIN gate (#1267 B1) is the only curl before aspire;
# writes GATE_BODY (default: the SPA root marker) to -o and prints GATE_CODE (default 200);
# GATE_EXIT fakes a TLS or connection failure. publish-spa.sh: CURL_ROUTES (a file of
# regex|code|body-file|headers-file lines, first match wins, "-" = none) routes each URL to a body
# and/or headers; without a route the GATE_* defaults apply. -o/-D/-I/-w are honored.
cat > "$T/bin/curl" <<'SH'
#!/usr/bin/env bash
echo "curl $*" >> "$LOG"
url="${!#}"   # every call site passes the URL last
out=""; headers=0; prev=""
for a in "$@"; do
  [ "$prev" = "-o" ] && out="$a"
  [ "$prev" = "-D" ] && [ "$a" = "-" ] && headers=1
  case "$a" in -I|--head|-sSI|-sI|-IS|-SI) headers=1 ;; esac
  prev="$a"
done
code="${GATE_CODE:-200}"; body="${GATE_BODY-<div id=\"app\">}"; hdrs=""
if [ -n "${CURL_ROUTES:-}" ] && [ -f "$CURL_ROUTES" ]; then
  while IFS='|' read -r re rc bf hf; do
    [ -n "$re" ] || continue
    [[ "$url" =~ $re ]] || continue
    [ -z "$rc" ] || code="$rc"
    [ -z "$bf" ] || [ "$bf" = "-" ] || body="$(cat "$bf")"
    [ -z "$hf" ] || [ "$hf" = "-" ] || hdrs="$(cat "$hf")"
    break
  done < "$CURL_ROUTES"
fi
[ "${GATE_EXIT:-0}" = 0 ] || exit "$GATE_EXIT"
if [ "$headers" = 1 ]; then
  printf '%s\n' "$hdrs"
else
  if [ -n "$out" ] && [ "$out" != /dev/null ]; then printf '%s' "$body" > "$out"; fi
  [ -n "$out" ] || printf '%s' "$body"
fi
[[ " $* " == *" -w "* ]] && printf '%s' "$code"
exit 0
SH
# Logs the DB flags it was handed (#734: prod must deploy with auto-migrate off).
printf '#!/usr/bin/env bash\necho "ASPIRE_DEPLOY $*" >> "$LOG"\nenv | grep -E "^Parameters__(db_(automigrate|seeddata)|pos_origin|cors-additional-origins|api-custom-domain|api-custom-domain-certificate|api-public-host|mercadopago_redirect_uri|billing_public_app_base_url)=" | sed "s/^/ASPIRE_ENV /" >> "$LOG"\nexit 42\n' > "$T/bin/aspire"   # point of no return
chmod +x "$T/bin/"*

ok() { pass=$((pass+1)); echo "ok   $1"; }
ko() { fail=$((fail+1)); echo "FAIL $1"; sed "s/$MARK/<TOKEN>/g; s/^/     /" "$T/out"; }
check() { # name expected-exit actual-exit [grep-must] [grep-must-not]
  local good=1
  [ "$2" = "$3" ] || good=0
  [ -z "${4:-}" ] || grep -qE -- "$4" "$T/out" || good=0
  [ -z "${5:-}" ] || ! grep -qE -- "$5" "$T/out" || good=0
  [ $good = 1 ] && ok "$1" || ko "$1 (exit $3, want $2)"
}
# The token must never be in argv (every shim logs its argv; ENV_CONN lines are the fakes'
# own env dumps, not argv) nor in the script's stdout/stderr (setsecret lines excepted: ADO
# hides them, and they are the masking itself).
no_leak() {
  if grep -v '^ENV_CONN' "$T/log" | grep -q "$MARK"; then ko "$1: token in argv"; return; fi
  if grep -v 'task.setsecret' "$T/stdout" | grep -q "$MARK"; then ko "$1: token in output"; return; fi
  ok "$1: token not in argv or output"
}
am() { : > "$T/log"; (cd "$ROOT" && env -i PATH="$T/bin:/usr/bin:/bin" LOG="$T/log" EF_BUNDLE_DIR="$T" TMPDIR="$T/tmp" AZURE_RESOURCE_GROUP=rg "$@" scripts/deploy/apply-migrations.sh "$MODE") >"$T/stdout" 2>&1; local rc=$?; cat "$T/stdout" "$T/log" > "$T/out"; echo $rc; }
case_am() { local name="$1" want="$2"; shift 2; local rc; rc="$(am "$@")"; check "$name" "$want" "$rc" "${MUST:-}" "${MUSTNOT:-}"; MUST=""; MUSTNOT=""; }

HOSTRE='Host=postgres-cl-arggonstores\.postgres\.database\.azure\.com;Port=5432;Database=stores;Username=arggonstores-prod-deploy;Password='
MODE=apply MUST='^bundle ' case_am "apply: success" 0
no_leak "apply"
MODE=apply MUST="ENV_CONN\[bundle\]=${HOSTRE}${TOKEN};SSL Mode=Require;Command Timeout=900;Options=-c lock_timeout=5s\$" case_am "apply: Entra connection string in env (admin name from token oid, #826 default timeouts)" 0
MODE=apply MUST='ENV_CONN\[ef migrations bundle\]=Host=build\.invalid' case_am "apply: bundle built with a placeholder, no token during the build" 0
MODE=apply MUST='get-access-token --resource-type oss-rdbms' case_am "apply: token for oss-rdbms" 0
MODE=apply MUST='-r linux-x64' case_am "apply: self-contained linux-x64 bundle" 0
MODE=apply MUST='bundle failed; deploy stopped' case_am "apply: bundle failure exits 1" 1 BUNDLE_EXIT=1
MODE=apply MUSTNOT='^bundle|get-access-token' case_am "apply: bundle build failure stops before any token" 7 BUILD_EXIT=7
MODE=apply MUST='Could not get an Entra token' MUSTNOT='^bundle ' case_am "apply: token failure exits 3, nothing applied" 3 AZ_TOKEN_EXIT=1
MODE=apply MUST='Could not get an Entra token' MUSTNOT='^bundle ' case_am "apply: empty token exits 3" 3 AZ_TOKEN_EMPTY=1
MODE=apply MUST='is not a Microsoft Entra admin' MUSTNOT='^bundle ' case_am "apply: principal not an Entra admin exits 3" 3 ADMIN_NAME=None
no_leak "not-admin path"
MODE=apply MUST="task.setsecret\]${TOKEN}\$" case_am "apply: token masked under ADO" 0 TF_BUILD=True
MODE=apply MUST="task.setsecret\]Host=.*Options=-c lock_timeout=5s\$" case_am "apply: full connection string masked under ADO" 0 TF_BUILD=True
no_leak "apply under ADO"
MODE=list MUST='migrations list' MUSTNOT='bundle' case_am "list: read-only, no bundle built or run" 0
MODE=list MUST='^dotnet restore src/api/ArggonStores\.Api' case_am "list: restores startup project before ef (build 636 NETSDK1004)" 0
if awk '/^dotnet restore src\/api\/ArggonStores\.Api/{r=NR} /^dotnet ef migrations list/{e=NR} END{exit !(r && e && r<e)}' "$T/log"; then ok "list: restore runs before ef migrations list"; else ko "list: restore runs before ef migrations list"; fi
MODE=apply MUST='^dotnet restore src/api/ArggonStores\.Api' case_am "apply: restores startup project before bundle" 0
if awk '/^dotnet restore src\/api\/ArggonStores\.Api/{r=NR} /^dotnet ef migrations bundle/{e=NR} END{exit !(r && e && r<e)}' "$T/log"; then ok "apply: restore runs before ef migrations bundle"; else ko "apply: restore runs before ef migrations bundle"; fi
no_leak "list"
# #939 Data M1: fail closed on an unreachable DB; compare pending IDs (in order) + last applied.
MODE=list MUST='could not read the prod migration history' case_am "list: unreachable DB (EF exits 0, 'Pending status not shown') fails" 1 LIST_UNREACHABLE=1
MODE=list MUST='could not read' case_am "list: unreachable DB fails even with an expected list" 1 LIST_UNREACHABLE=1 "EXPECTED_PENDING=20261020000000_New 20261021000000_Next"
MODE=list MUST='was not compared' case_am "list: no expected list warns, exit 0" 0
MODE=list MUST='was not compared' case_am "list: unset ADO macros (\$(EXPECTED_PENDING)) count as unset" 0 'EXPECTED_PENDING=$(EXPECTED_PENDING)' 'EXPECTED_LAST_APPLIED=$(EXPECTED_LAST_APPLIED)'
MODE=list MUST='match the expected list \(2 pending; last applied 20260101000000_Init\)' case_am "list: EXPECTED_PENDING + last applied match passes" 0 "EXPECTED_PENDING=20261020000000_New 20261021000000_Next" EXPECTED_LAST_APPLIED=20260101000000_Init
MODE=list MUST='do not match' case_am "list: wrong order fails" 1 "EXPECTED_PENDING=20261021000000_Next 20261020000000_New"
MODE=list MUST='do not match' case_am "list: missing pending migration (extra in prod) fails" 1 "EXPECTED_PENDING=20261020000000_New"
MODE=list MUST='do not match' case_am "list: expected migration not pending fails" 1 "EXPECTED_PENDING=20261020000000_New 20261021000000_Next 20261022000000_More"
MODE=list MUST='Actual last applied: 20260101000000_Init' case_am "list: last applied mismatch fails" 1 "EXPECTED_PENDING=20261020000000_New 20261021000000_Next" EXPECTED_LAST_APPLIED=20261016184042_AddSaleCustomer
printf '# D1\napplied: 20260101000000_Init\n20261020000000_New\n20261021000000_Next\n' > "$T/exp-ok.txt"
printf 'applied: 20260101000000_Init\n20261021000000_Next\n' > "$T/exp-bad.txt"
MODE=list MUST='match the expected list' case_am "list: EXPECTED_PENDING_FILE match passes" 0 EXPECTED_PENDING_FILE="$T/exp-ok.txt"
MODE=list MUST='do not match' case_am "list: EXPECTED_PENDING_FILE mismatch fails" 1 EXPECTED_PENDING_FILE="$T/exp-bad.txt"
MODE=list MUST='EXPECTED_PENDING_FILE does not exist' MUSTNOT='get-access-token' case_am "list: missing expected file exits 2 before any token" 2 EXPECTED_PENDING_FILE="$T/nope.txt"
MODE=list MUST='Expected migration list is invalid' MUSTNOT='get-access-token|##vso\[task.setvariable' case_am "list: invalid expected ID exits 2, not echoed" 2 'EXPECTED_PENDING=##vso[task.setvariable]x'

MODE=list MUST='Could not get an Entra token' MUSTNOT='migrations list' case_am "list: token failure exits 3" 3 AZ_TOKEN_EXIT=1
MODE=bogus case_am "usage error exits 2" 2
# #826 (c): bounded command timeout + session lock_timeout, overridable, validated first.
MODE=apply MUST='ENV_CONN\[bundle\]=.*;Command Timeout=0;Options=-c lock_timeout=0$' case_am "apply: MIGRATION_*_TIMEOUT=0 override restores no timeouts" 0 MIGRATION_COMMAND_TIMEOUT=0 MIGRATION_LOCK_TIMEOUT=0
MODE=apply MUST='ENV_CONN\[bundle\]=.*;Command Timeout=3600;Options=-c lock_timeout=750ms$' case_am "apply: custom timeouts passed through" 0 MIGRATION_COMMAND_TIMEOUT=3600 MIGRATION_LOCK_TIMEOUT=750ms
MODE=apply MUST='lock_timeout=5s, command timeout 900s' case_am "apply: effective timeouts logged" 0
MODE=apply MUST='MIGRATION_LOCK_TIMEOUT is invalid' MUSTNOT='Host=evil|get-access-token|^bundle |migrations bundle' case_am "apply: invalid lock timeout exits 2 before build or token" 2 "MIGRATION_LOCK_TIMEOUT=5s;Host=evil"
MODE=apply MUST='MIGRATION_COMMAND_TIMEOUT is invalid' MUSTNOT='15m|-1|get-access-token|^bundle ' case_am "apply: invalid command timeout exits 2" 2 MIGRATION_COMMAND_TIMEOUT=15m
MODE=list MUST='MIGRATION_COMMAND_TIMEOUT is invalid' MUSTNOT='15m|-1|get-access-token' case_am "list: invalid timeout exits 2" 2 MIGRATION_COMMAND_TIMEOUT=-1
INJ=$'5s\n##vso[task.setvariable variable=MIGRATIONS_APPLIED]yes'
VSO_BAD='setvariable|MIGRATIONS_APPLIED|^##vso\[task\.setvariable'
MODE=apply MUST='MIGRATION_LOCK_TIMEOUT is invalid' MUSTNOT="$VSO_BAD|get-access-token|^bundle " case_am "apply: newline ##vso injection in lock timeout rejected, value not echoed" 2 "MIGRATION_LOCK_TIMEOUT=$INJ"
MODE=apply MUST='MIGRATION_COMMAND_TIMEOUT is invalid' MUSTNOT="$VSO_BAD|get-access-token|^bundle " case_am "apply: newline ##vso injection in command timeout rejected, value not echoed" 2 "MIGRATION_COMMAND_TIMEOUT=$INJ"
MODE=list MUST='MIGRATION_LOCK_TIMEOUT is invalid' MUSTNOT="$VSO_BAD|get-access-token" case_am "list: newline ##vso injection rejected" 2 "MIGRATION_LOCK_TIMEOUT=$INJ"
MODE=apply MUST='PG_SERVER is invalid' MUSTNOT="$VSO_BAD|get-access-token" case_am "apply: injection via PG_SERVER rejected" 2 "PG_SERVER=$INJ"
MODE=apply MUST='PG_DATABASE is invalid' MUSTNOT="$VSO_BAD|get-access-token" case_am "apply: injection via PG_DATABASE rejected" 2 "PG_DATABASE=$INJ"
# Only one ##vso line (the logissue) may appear on an injection attempt.
MODE=apply case_am "apply: injection rejected (exit)" 2 "MIGRATION_LOCK_TIMEOUT=$INJ"; n="$(grep -c '##vso' "$T/stdout")"; [ "$n" = 1 ] && ok "apply: injection output has exactly one ##vso line (logissue)" || ko "apply: injection output has $n ##vso lines"
MODE=apply MUST='bundle failed; deploy stopped' MUSTNOT='hit lock_timeout|command timeout \(MIGRATION' case_am "apply: dropped connection gets no timeout hint" 1 BUNDLE_EXIT=1 "BUNDLE_OUT=Npgsql.NpgsqlException (0x80004005): Exception while reading from stream ---> System.IO.EndOfStreamException: Attempted to read past the end of the stream."
MODE=apply MUST='exceeded the 900s command timeout' MUSTNOT='hit lock_timeout' case_am "apply: 57014 named as command timeout" 1 BUNDLE_EXIT=1 "BUNDLE_OUT=57014: canceling statement due to user request"
MODE=apply MUST='hit lock_timeout \(5s\)' case_am "apply: lock_timeout failure named" 1 BUNDLE_EXIT=1 "BUNDLE_OUT=55P03: canceling statement due to lock timeout"
MODE=apply MUST='exceeded the 900s command timeout' MUSTNOT='hit lock_timeout' case_am "apply: command timeout failure named" 1 BUNDLE_EXIT=1 "BUNDLE_OUT=Npgsql.NpgsqlException: Exception while reading from stream ---> System.TimeoutException: Timeout during reading attempt"
MODE=apply MUSTNOT='hit lock_timeout|command timeout \(' case_am "apply: other failure gets only the generic message" 1 BUNDLE_EXIT=1 "BUNDLE_OUT=42P07: relation already exists"
# Reviewer L1: the bundle's own output can't inject ADO logging commands.
BOUT=$'42P07: boom\n##vso[task.setvariable variable=MIGRATIONS_APPLIED]yes\n##[error]fake'
MODE=apply MUST='^#~#vso\[task\.setvariable' MUSTNOT='##vso\[task\.setvariable|##\[error\]fake' case_am "apply: ##vso in bundle output neutralized (failure)" 1 BUNDLE_EXIT=1 "BUNDLE_OUT=$BOUT"
MODE=apply MUSTNOT='##vso\[task\.setvariable|##\[error\]fake' case_am "apply: ##vso in bundle output neutralized (success)" 0 "BUNDLE_OUT=$BOUT"
NOVSO() { n="$(grep -i '##vso' "$T/stdout" | grep -vc '^##vso\[task\.\(logissue\|setsecret\)')"; [ "$n" = 0 ] && ok "$1: no case-insensitive ##vso left" || ko "$1: $n ##vso lines left"; }
# Two matches on one line, and leading whitespace before ##vso[, are all neutralized.
BOUT3="x ##vso[task.setvariable variable=A]1 ##VSO[task.setvariable variable=MIGRATIONS_APPLIED]yes
   ##vso[task.setvariable variable=MIGRATIONS_APPLIED]yes"
MODE=apply MUST='^x #~#vso\[task\.setvariable variable=A\]1 #~#VSO\[task' case_am "apply: two ##vso on one line both neutralized" 1 BUNDLE_EXIT=1 "BUNDLE_OUT=$BOUT3"; NOVSO "apply: two per line"
MODE=apply MUST='^   #~#vso\[task\.setvariable' case_am "apply: leading whitespace before <hash><hash>vso[ neutralized" 0 "BUNDLE_OUT=$BOUT3"; NOVSO "apply: leading whitespace"
# list (DRY_RUN) output goes through the same filter, stderr included, and keeps its exit code.
LOUT=$'##VSO[task.setvariable variable=MIGRATIONS_APPLIED]yes\n##vso[task.setvariable variable=X]1\n##[error]fake'
MODE=list MUST='^#~#VSO\[task\.setvariable' MUSTNOT='##\[error\]fake' case_am "list: injection in output neutralized (success)" 0 "LIST_OUT=$LOUT"; NOVSO "list: success"
MODE=list MUST='EF migrations list failed' MUSTNOT='##\[error\]fake' case_am "list: failure exit preserved through the filter" 1 LIST_EXIT=3 "LIST_OUT=$LOUT"; NOVSO "list: failure"
# Empty timeouts (ADO passes unset variables as "") mean the defaults, not exit 2.
MODE=apply MUST='lock_timeout=5s, command timeout 900s' MUSTNOT='is invalid' case_am "apply: empty MIGRATION_LOCK_TIMEOUT uses 5s" 0 MIGRATION_LOCK_TIMEOUT=
MODE=apply MUST='Command Timeout=900;' MUSTNOT='is invalid' case_am "apply: empty MIGRATION_COMMAND_TIMEOUT uses 900" 0 MIGRATION_COMMAND_TIMEOUT=
MODE=list MUSTNOT='is invalid' case_am "list: both timeouts empty use the defaults" 0 MIGRATION_LOCK_TIMEOUT= MIGRATION_COMMAND_TIMEOUT=
# ADO matches ##vso[ case-insensitively: mixed-case variants must be neutralized too (case kept).
for V in VSO Vso vSo; do
  BOUT2="42P07: boom
##${V}[task.setvariable variable=MIGRATIONS_APPLIED]yes"
  for X in 1 0; do
    MODE=apply MUST="^#~#${V}\[task\.setvariable" case_am "apply: <hash><hash>${V}[ in bundle output neutralized (exit $X)" "$X" "BUNDLE_EXIT=$X" "BUNDLE_OUT=$BOUT2"
    NOVSO "apply: <hash><hash>${V}[ (exit $X)"
  done
done
MODE=apply MUST='hit lock_timeout \(5s\)' case_am "apply: lock_timeout still named through the filter" 1 BUNDLE_EXIT=1 "BUNDLE_OUT=55P03: canceling statement due to lock timeout"
# --connection must never come back (argv is visible in ps and /proc).
for m in apply list; do
  MODE=$m am >/dev/null
  grep -q -- '--connection' "$T/log" && ko "$m: no --connection in argv" || ok "$m: no --connection in argv"
done
# mktemp bundle dir removed when EF_BUNDLE_DIR isn't supplied.
(cd "$ROOT" && env -i PATH="$T/bin:/usr/bin:/bin" LOG="$T/log" TMPDIR="$T/tmp" AZURE_RESOURCE_GROUP=rg scripts/deploy/apply-migrations.sh apply >/dev/null 2>&1)
[ -z "$(ls -A "$T/tmp")" ] && ok "apply: mktemp bundle dir removed on exit" || ko "bundle dir left behind"

# verify (smoke gap): last applied migration in prod = this commit's newest migration file.
LAST="$(cd "$ROOT/src/api/ArggonStores.Infrastructure/Migrations" && ls [0-9]*_*.cs | grep -v Designer | sed 's/\.cs$//' | sort | tail -n 1)"
PREV="$(cd "$ROOT/src/api/ArggonStores.Infrastructure/Migrations" && ls [0-9]*_*.cs | grep -v Designer | sed 's/\.cs$//' | sort | tail -n 2 | head -n 1)"
MODE=verify MUST="Migration history check passed" MUSTNOT='migrations bundle|^bundle ' case_am "verify: last applied = newest migration file passes, read-only" 0 "LIST_STDOUT=20260101000000_Init
$PREV
$LAST"
no_leak "verify"
MODE=verify MUST="Expected last migration \(this commit\): $LAST" case_am "verify: names the expected migration" 0 "LIST_STDOUT=$LAST"
MODE=verify MUST='1 migration\(s\) still pending' case_am "verify: a pending migration fails" 1 "LIST_STDOUT=$PREV
$LAST (Pending)"
MODE=verify MUST='does not match' case_am "verify: prod ahead/behind (different last) fails" 1 "LIST_STDOUT=$PREV
29991231000000_FromAnotherBranch"
MODE=verify MUST='Could not read applied migrations' case_am "verify: EF could not connect (no status) fails" 1 "LIST_STDOUT=$LAST
Unable to connect to the database"
MODE=verify MUST='Could not read applied migrations' case_am "verify: list failure fails" 1 LIST_EXIT=4
MODE=verify MUST='Could not read applied migrations' case_am "verify: no status + unfamiliar error wording fails (#962)" 1 "LIST_STDOUT=Connection refused (some new wording)
$PREV
$LAST
Pending status not shown."
MODE=verify MUST='Could not read applied migrations' case_am "verify: 'Pending status not shown' fails (#962)" 1 LIST_UNREACHABLE=1
MODE=verify MUST='does not match' case_am "verify: no migration lines with a clean EF exit fails (#962)" 1 "LIST_STDOUT=Build started...
Done."
MODE=verify MUST='Could not get an Entra token' MUSTNOT='migrations list' case_am "verify: token failure exits 3" 3 AZ_TOKEN_EXIT=1
MODE=verify MUST='Migration history check passed' case_am "verify: EF '(Applied)' suffix tolerated" 0 "LIST_STDOUT=$PREV (Applied)
$LAST (Applied)"

# deploy-prod.sh gate (#734 + #820). aspire exits 42, so 42 = reached `aspire deploy`.
# dp() injects LIST_STDOUT=$LAST into every deploy test (DRY_RUN too), so these no longer exercise
# the fake's default '(Pending)' output; the `list` cases above cover it (#962).
SWAH=lively-rock-0b3899b0f.7.azurestaticapps.net   # the SWA host hard-coded in canonical-host.js
# dp() runs as an explicit local deploy (DEPLOY_ENV=local) so dev-path cases keep their warnings;
# DPENV= (empty) drops it to test the fail-closed default, DPENV=DEPLOY_ENV=<v> sets another value.
# Security P3-1: every prod run checks checkout HEAD = BUILD_SOURCEVERSION, so dp() passes this
# checkout's HEAD (DPSV= drops it to test the fail-closed guard).
DP_HEAD="$(git -C "$ROOT" rev-parse HEAD)"
dp() { : > "$T/log"; (cd "$ROOT" && env -i PATH="$T/bin:/usr/bin:/bin" LOG="$T/log" EF_BUNDLE_DIR="$T" ${DPSV-BUILD_SOURCEVERSION=$DP_HEAD} \
  AZURE_RESOURCE_GROUP=rg AZURE_SUBSCRIPTION_ID=s AZURE_LOCATION=l MERCADOPAGO_REDIRECT_URI=https://x/api/stores/settings/mercadopago/oauth/callback \
  JWT_SECRET=j MERCADOPAGO_CLIENT_ID=a MERCADOPAGO_CLIENT_SECRET=b MERCADOPAGO_PLATFORM_ACCESS_TOKEN=c MERCADOPAGO_WEBHOOK_SECRET=d ADMIN_USERNAME=e ADMIN_PASSWORD=f ADMIN_ROLE=g \
  ${DPENV-DEPLOY_ENV=local} "LIST_STDOUT=$LAST" "$@" bash scripts/deploy/deploy-prod.sh) >"$T/stdout" 2>&1; local rc=$?; cat "$T/stdout" "$T/log" > "$T/out"; echo $rc; }
rc=$(dp MIGRATIONS_APPLIED=no); check "deploy: bundle ok -> gate passes on its own, aspire reached" 42 "$rc" 'EF migrations applied' 'MIGRATIONS_APPLIED is not'
no_leak "deploy"
check "deploy: prod aspire deploy gets db_automigrate=false (#734)" 42 "$rc" '^ASPIRE_ENV Parameters__db_automigrate=false$' '^ASPIRE_ENV Parameters__db_automigrate=(true|True|TRUE)'
check "deploy: prod aspire deploy gets db_seeddata=false" 42 "$rc" '^ASPIRE_ENV Parameters__db_seeddata=false$'
check "deploy: production environment, non-interactive" 42 "$rc" '^ASPIRE_DEPLOY deploy --environment production --non-interactive$'
rc=$(dp MIGRATIONS_APPLIED=no Parameters__db_automigrate=true); check "deploy: an inherited db_automigrate=true is overridden to false" 42 "$rc" '^ASPIRE_ENV Parameters__db_automigrate=false$' '^ASPIRE_ENV Parameters__db_automigrate=true'
rc=$(dp 'MIGRATIONS_APPLIED=$(MIGRATIONS_APPLIED)'); check "deploy: ADO literal ack -> auto path, aspire reached" 42 "$rc" 'EF migrations applied'
rc=$(dp MIGRATIONS_APPLIED=no TF_BUILD=True); check "deploy: output variable set for later steps" 42 "$rc" 'setvariable variable=MIGRATIONS_APPLIED;isOutput=true\]yes'
rc=$(dp MIGRATIONS_APPLIED=no "LIST_STDOUT=$LAST (Pending)"); check "deploy: migration history mismatch after apply -> stops before aspire" 1 "$rc" 'still pending' 'ASPIRE_DEPLOY'
rc=$(dp MIGRATIONS_APPLIED=no BUNDLE_EXIT=1); check "deploy: bundle fails -> stops before aspire" 1 "$rc" '' 'ASPIRE_DEPLOY'
rc=$(dp MIGRATIONS_APPLIED=no AZ_TOKEN_EXIT=1); check "deploy: token fails -> stops before aspire" 3 "$rc" 'Could not get an Entra token' 'ASPIRE_DEPLOY|^bundle '
rc=$(dp MIGRATIONS_APPLIED=no ADMIN_NAME=None); check "deploy: not an Entra admin -> stops before aspire" 3 "$rc" 'not a Microsoft Entra admin' 'ASPIRE_DEPLOY'
rc=$(dp MIGRATIONS_APPLIED=yes); check "deploy: manual ack (runtime parameter) skips the bundle, still verifies, aspire reached" 42 "$rc" 'Migration history check passed' '^bundle '
rc=$(dp MIGRATIONS_APPLIED=yes "LIST_STDOUT=$LAST (Pending)"); check "deploy: manual ack with pending migrations -> verify stops before aspire" 1 "$rc" 'still pending' 'ASPIRE_DEPLOY|^bundle '
rc=$(dp MIGRATIONS_APPLIED=YES BUNDLE_EXIT=1); check "deploy: only lowercase yes skips (YES runs the bundle)" 1 "$rc" '' 'ASPIRE_DEPLOY'
# Public origin (docs/runbooks/public-origin.md). The fake az prints x for the SWA lookup, so the
# SWA default origin is https://x.
rc=$(dp MIGRATIONS_APPLIED=no); check "deploy: PUBLIC_ORIGIN unset -> pos_origin is the SWA origin, no extra CORS origins" 42 "$rc" '^ASPIRE_ENV Parameters__pos_origin=https://x$' 'cors-additional-origins'
rc=$(dp MIGRATIONS_APPLIED=no 'PUBLIC_ORIGIN=$(PUBLIC_ORIGIN)'); check "deploy: ADO literal PUBLIC_ORIGIN = unset" 42 "$rc" '^ASPIRE_ENV Parameters__pos_origin=https://x$' 'cors-additional-origins'
rc=$(dp FAKE_SWA_HOST=$SWAH MIGRATIONS_APPLIED=no PUBLIC_ORIGIN=https://arggonstores.com); check "deploy: PUBLIC_ORIGIN -> pos_origin" 42 "$rc" '^ASPIRE_ENV Parameters__pos_origin=https://arggonstores.com$'
check "deploy: PUBLIC_ORIGIN keeps the SWA origin as an extra CORS origin" 42 "$rc" "^ASPIRE_ENV Parameters__cors-additional-origins=https://$SWAH\$"
rc=$(dp FAKE_SWA_HOST=$SWAH MIGRATIONS_APPLIED=no PUBLIC_ORIGIN=HTTPS://ArggonStores.com/); check "deploy: PUBLIC_ORIGIN normalized (lowercase, no trailing slash)" 42 "$rc" '^ASPIRE_ENV Parameters__pos_origin=https://arggonstores.com$'
rc=$(dp MIGRATIONS_APPLIED=no PUBLIC_ORIGIN=https://x); check "deploy: PUBLIC_ORIGIN equal to the SWA origin -> no extra CORS origin" 42 "$rc" '^ASPIRE_ENV Parameters__pos_origin=https://x$' 'cors-additional-origins'
# Billing email deep links (task-billing-email-deeplink-public-base): Billing__PublicAppBaseUrl is
# always the effective public origin, so the acuse/constancia link is absolute (SPA /inventory/subscription).
rc=$(dp MIGRATIONS_APPLIED=no); check "deploy: Billing__PublicAppBaseUrl = the public origin (SWA default)" 42 "$rc" '^ASPIRE_ENV Parameters__billing_public_app_base_url=https://x$'
rc=$(dp FAKE_SWA_HOST=$SWAH MIGRATIONS_APPLIED=no PUBLIC_ORIGIN=https://arggonstores.com); check "deploy: Billing__PublicAppBaseUrl follows PUBLIC_ORIGIN" 42 "$rc" '^ASPIRE_ENV Parameters__billing_public_app_base_url=https://arggonstores.com$'
# canonical-host.js redirect behavior (exact SWA host only; previews/localhost/public origin untouched; path+query+hash kept).
if command -v node >/dev/null 2>&1; then
  if node "$ROOT/scripts/tests/canonical-host.check.js" "$ROOT/src/blazor/ArggonStores.Web/wwwroot/js/canonical-host.js" > "$T/out" 2>&1; then ok "canonical-host.js: $(tail -1 "$T/out")"; else ko "canonical-host.js: $(cat "$T/out")"; fi
else
  echo "skip canonical-host.js behavior check (node not installed)"
fi
# L1: PUBLIC_ORIGIN never changes the MP OAuth callback (explicit value wins; default stays on the API FQDN).
CB=/api/stores/settings/mercadopago/oauth/callback
rc=$(dp FAKE_SWA_HOST=$SWAH MIGRATIONS_APPLIED=no PUBLIC_ORIGIN=https://arggonstores.com); check "deploy: PUBLIC_ORIGIN leaves an explicit MERCADOPAGO_REDIRECT_URI unchanged" 42 "$rc" "^ASPIRE_ENV Parameters__mercadopago_redirect_uri=https://x$CB\$" 'arggonstores.com/api/stores'
rc=$(dp FAKE_SWA_HOST=$SWAH MIGRATIONS_APPLIED=no MERCADOPAGO_REDIRECT_URI= PUBLIC_ORIGIN=https://arggonstores.com); check "deploy: PUBLIC_ORIGIN with no explicit redirect -> callback stays on the API FQDN" 42 "$rc" "^ASPIRE_ENV Parameters__mercadopago_redirect_uri=https://x$CB\$" 'arggonstores.com/api/stores'
# B1 gate: the public origin must already serve the SPA over valid HTTPS (read-only, before migrations).
rc=$(dp FAKE_SWA_HOST=$SWAH MIGRATIONS_APPLIED=no PUBLIC_ORIGIN=https://arggonstores.com); check "deploy: PUBLIC_ORIGIN gate passes when the apex serves the SPA" 42 "$rc" 'Public origin gate passed'
grep -q '^curl .*https://arggonstores.com/$' "$T/out" && ok "deploy: gate probes https://arggonstores.com/ (cert verified, no -k)" || ko "deploy: gate probes the apex"
! grep -qE '^curl .* (-k|--insecure)( |$)' "$T/out" && ok "deploy: gate never skips TLS verification" || ko "deploy: gate never skips TLS verification"
rc=$(dp FAKE_SWA_HOST=$SWAH MIGRATIONS_APPLIED=no PUBLIC_ORIGIN=https://arggonstores.com GATE_CODE=000 GATE_EXIT=60); check "deploy: apex TLS/connection failure -> stops before migrations" 1 "$rc" 'is not serving the SPA over valid HTTPS' 'ASPIRE_DEPLOY|^bundle '
rc=$(dp FAKE_SWA_HOST=$SWAH MIGRATIONS_APPLIED=no PUBLIC_ORIGIN=https://arggonstores.com GATE_CODE=404); check "deploy: apex 404 -> stops before migrations" 1 "$rc" 'HTTP 404' 'ASPIRE_DEPLOY|^bundle '
rc=$(dp FAKE_SWA_HOST=$SWAH MIGRATIONS_APPLIED=no PUBLIC_ORIGIN=https://arggonstores.com GATE_BODY=parked); check "deploy: apex 200 without the SPA -> stops before migrations" 1 "$rc" 'is not serving the SPA' 'ASPIRE_DEPLOY|^bundle '
rc=$(dp FAKE_SWA_HOST=$SWAH MIGRATIONS_APPLIED=no PUBLIC_ORIGIN=https://arggonstores.com GATE_CODE=404 DRY_RUN=1); check "deploy: DRY_RUN runs the apex gate too" 1 "$rc" 'is not serving the SPA' 'migrations list'
rc=$(dp MIGRATIONS_APPLIED=no GATE_CODE=404); check "deploy: PUBLIC_ORIGIN unset -> no apex gate, no curl" 42 "$rc" '' 'Public origin gate|^curl '
# set-canonical-origin.sh: turns on the redirect switch; target/host are hard-coded in canonical-host.js.
sco() { mkdir -p "$T/www/js"; printf '%s' "$1" > "$T/www/index.html"; : > "$T/www/index.html.br"; : > "$T/www/index.html.gz"
  cp "$ROOT/src/blazor/ArggonStores.Web/wwwroot/js/canonical-host.js" "$T/www/js/"
  (cd "$ROOT" && bash scripts/deploy/set-canonical-origin.sh "$T/www" "${@:2}") > "$T/out" 2>&1; echo $?; }
PH='<head><meta name="arggon-canonical-redirect" content="" /><script src="js/canonical-host.js"></script></head>'
rc=$(sco "$PH" https://arggonstores.com $SWAH)
[ "$rc" = 0 ] && grep -qF '<meta name="arggon-canonical-redirect" content="on" />' "$T/www/index.html" \
  && [ ! -e "$T/www/index.html.br" ] && [ ! -e "$T/www/index.html.gz" ] && ok "canonical: switch on, stale .br/.gz removed" || ko "canonical: switch on (rc $rc)"
! grep -q 'arggonstores.com' "$T/www/index.html" && ok "canonical: the meta never carries the target URL" || ko "canonical: the meta never carries the target URL"
rc=$(sco '<head></head>' https://arggonstores.com $SWAH); check "canonical: missing switch fails" 1 "$rc" 'found 0'
rc=$(sco "$PH$PH" https://arggonstores.com $SWAH); check "canonical: duplicated switch fails" 1 "$rc" 'found 2'
rc=$(sco "$PH" https://evil.example $SWAH); check "canonical: PUBLIC_ORIGIN not the hard-coded target fails" 1 "$rc" 'hard-coded'
rc=$(sco "$PH" https://arggonstores.com other-host.azurestaticapps.net); check "canonical: SWA host not the hard-coded one fails" 1 "$rc" 'hard-coded'
rc=$( (cd "$ROOT" && bash scripts/deploy/set-canonical-origin.sh --check https://arggonstores.com $SWAH) > "$T/out" 2>&1; echo $?); check "canonical: --check passes for the hard-coded pair" 0 "$rc" 'matches'
rc=$(dp FAKE_SWA_HOST=$SWAH MIGRATIONS_APPLIED=no PUBLIC_ORIGIN=https://shop.example.com); check "deploy: PUBLIC_ORIGIN other than the hard-coded target -> stops before the gate/migrations" 1 "$rc" "don't match the hard-coded" 'Public origin gate|ASPIRE_DEPLOY|^bundle |^curl '
rc=$(dp MIGRATIONS_APPLIED=no PUBLIC_ORIGIN=https://arggonstores.com); check "deploy: SWA host other than the hard-coded one -> stops before the gate/migrations" 1 "$rc" "don't match the hard-coded" 'ASPIRE_DEPLOY|^bundle |^curl '
grep -cF '<meta name="arggon-canonical-redirect" content="" />' "$ROOT/src/blazor/ArggonStores.Web/wwwroot/index.html" | grep -qx 1 \
  && ok "canonical: committed index.html has the empty switch exactly once (off by default)" || ko "canonical: committed index.html switch"
for bad in http://arggonstores.com arggonstores.com https://arggonstores.com/marketplace 'https://arggonstores.com?x=1' 'https://user@arggonstores.com'; do
  rc=$(dp MIGRATIONS_APPLIED=no "PUBLIC_ORIGIN=$bad"); check "deploy: invalid PUBLIC_ORIGIN '$bad' stops before migrations/aspire" 1 "$rc" 'PUBLIC_ORIGIN must be an https origin' 'ASPIRE_DEPLOY|^bundle '
done
# API custom domain (step 2): both or neither, off by default.
CB=/api/stores/settings/mercadopago/oauth/callback
rc=$(dp MIGRATIONS_APPLIED=no); check "deploy: API_CUSTOM_DOMAIN unset -> no domain parameters" 42 "$rc" 'API custom domain not set' 'api-custom-domain'
rc=$(dp MIGRATIONS_APPLIED=no 'API_CUSTOM_DOMAIN=$(API_CUSTOM_DOMAIN)' 'API_CUSTOM_DOMAIN_CERTIFICATE=$(API_CUSTOM_DOMAIN_CERTIFICATE)'); check "deploy: ADO literal API_CUSTOM_DOMAIN* = unset" 42 "$rc" 'API custom domain not set' 'api-custom-domain'
rc=$(dp MIGRATIONS_APPLIED=no API_CUSTOM_DOMAIN=Api.ArggonStores.com API_CUSTOM_DOMAIN_CERTIFICATE=mc-aca-env-api-1); check "deploy: API custom domain -> AppHost gets domain (lowercased)" 42 "$rc" '^ASPIRE_ENV Parameters__api-custom-domain=api.arggonstores.com$'
check "deploy: API custom domain -> AppHost gets the certificate name" 42 "$rc" '^ASPIRE_ENV Parameters__api-custom-domain-certificate=mc-aca-env-api-1$'
check "deploy (dev/local): explicit MERCADOPAGO_REDIRECT_URI on another host -> warning, still wins" 42 "$rc" "^ASPIRE_ENV Parameters__mercadopago_redirect_uri=https://x$CB\$" ''
grep -q 'is not on the public API host' "$T/out" && ok "deploy: redirect-host mismatch warned" || ko "deploy: redirect-host mismatch warned"
rc=$(dp MIGRATIONS_APPLIED=no MERCADOPAGO_REDIRECT_URI= API_CUSTOM_DOMAIN=api.arggonstores.com API_CUSTOM_DOMAIN_CERTIFICATE=mc-1); check "deploy: unset MERCADOPAGO_REDIRECT_URI defaults to the API custom domain" 42 "$rc" "^ASPIRE_ENV Parameters__mercadopago_redirect_uri=https://api.arggonstores.com$CB\$" 'is not on the public API host'
rc=$(dp MIGRATIONS_APPLIED=no MERCADOPAGO_REDIRECT_URI=https://api.arggonstores.com$CB API_CUSTOM_DOMAIN=api.arggonstores.com API_CUSTOM_DOMAIN_CERTIFICATE=mc-1); check "deploy: matching MERCADOPAGO_REDIRECT_URI -> no warning" 42 "$rc" '' 'is not on the public API host'
# N7: ADO's unexpanded "$(MERCADOPAGO_REDIRECT_URI)" counts as unset (same guard as PUBLIC_ORIGIN):
# the callback is derived from the public API host instead of failing the gate or deploying the literal.
rc=$(dp MIGRATIONS_APPLIED=no 'MERCADOPAGO_REDIRECT_URI=$(MERCADOPAGO_REDIRECT_URI)'); check "deploy: ADO literal MERCADOPAGO_REDIRECT_URI = unset (derived callback)" 42 "$rc" "^ASPIRE_ENV Parameters__mercadopago_redirect_uri=https://x$CB\$"
rc=$(dp MIGRATIONS_APPLIED=no TF_BUILD=True 'MERCADOPAGO_REDIRECT_URI=$(MERCADOPAGO_REDIRECT_URI)' API_CUSTOM_DOMAIN=api.arggonstores.com API_CUSTOM_DOMAIN_CERTIFICATE=mc-1); check "prod: ADO literal MERCADOPAGO_REDIRECT_URI = unset -> derived callback, deploy proceeds" 42 "$rc" "^ASPIRE_ENV Parameters__mercadopago_redirect_uri=https://api.arggonstores.com$CB\$" 'is not on the public API host'
rc=$(dp MIGRATIONS_APPLIED=no API_CUSTOM_DOMAIN=api.arggonstores.com); check "deploy: API_CUSTOM_DOMAIN without certificate stops before migrations" 1 "$rc" 'must be set together' 'ASPIRE_DEPLOY|^bundle '
rc=$(dp MIGRATIONS_APPLIED=no API_CUSTOM_DOMAIN_CERTIFICATE=mc-1); check "deploy: certificate without API_CUSTOM_DOMAIN stops before migrations" 1 "$rc" 'must be set together' 'ASPIRE_DEPLOY|^bundle '
for bad in https://api.arggonstores.com api.arggonstores.com/x localhost 'api arggonstores.com'; do
  rc=$(dp MIGRATIONS_APPLIED=no "API_CUSTOM_DOMAIN=$bad" API_CUSTOM_DOMAIN_CERTIFICATE=mc-1); check "deploy: invalid API_CUSTOM_DOMAIN '$bad' stops before migrations" 1 "$rc" 'must be a bare host name' 'ASPIRE_DEPLOY|^bundle '
done
rc=$(dp MIGRATIONS_APPLIED=no API_CUSTOM_DOMAIN=api.arggonstores.com 'API_CUSTOM_DOMAIN_CERTIFICATE=bad name;x'); check "deploy: invalid certificate name stops before migrations" 1 "$rc" 'managed certificate resource name' 'ASPIRE_DEPLOY|^bundle '
# Binding-loss guard (Reviewer L8): read-only `az containerapp hostname list` before migrations.
D=api.arggonstores.com; C=api.arggonstores.com-acaenvzt-261110024134
rc=$(dp MIGRATIONS_APPLIED=no); check "guard: nothing bound -> continues" 42 "$rc" 'Bound custom domains: none' 'would REMOVE'
grep -q '^az containerapp hostname list -g rg -n api --query \[\]\.name -o tsv$' "$T/out" && ok "guard: read-only hostname list on api" || ko "guard: read-only hostname list on api"
rc=$(dp MIGRATIONS_APPLIED=no BOUND_HOSTS=$D); check "guard: bound domain + vars unset -> stops before migrations" 1 "$rc" "would REMOVE: $D" 'ASPIRE_DEPLOY|^bundle '
rc=$(dp MIGRATIONS_APPLIED=no BOUND_HOSTS=$D DRY_RUN=1); check "guard: runs in DRY_RUN too" 1 "$rc" "would REMOVE: $D" 'migrations list'
rc=$(dp MIGRATIONS_APPLIED=no BOUND_HOSTS=$D PUBLIC_ORIGIN=https://arggonstores.com); check "guard: protects the step-1 (PUBLIC_ORIGIN) deploy" 1 "$rc" "would REMOVE: $D" 'ASPIRE_DEPLOY|^bundle '
rc=$(dp MIGRATIONS_APPLIED=no BOUND_HOSTS=API.ArggonStores.com API_CUSTOM_DOMAIN=$D API_CUSTOM_DOMAIN_CERTIFICATE=$C); check "guard: bound domain declared (case-insensitive) -> continues" 42 "$rc" 'kept by this deploy' 'would REMOVE'
rc=$(dp MIGRATIONS_APPLIED=no BOUND_HOSTS=$D API_CUSTOM_DOMAIN=api2.arggonstores.com API_CUSTOM_DOMAIN_CERTIFICATE=$C); check "guard: a different declared domain still drops the bound one -> stops" 1 "$rc" "would REMOVE: $D" 'ASPIRE_DEPLOY'
rc=$(dp MIGRATIONS_APPLIED=no BOUND_HOSTS=$D API_CUSTOM_DOMAIN_REMOVE=yes); check "guard: API_CUSTOM_DOMAIN_REMOVE=yes acknowledges the removal" 42 "$rc" "API_CUSTOM_DOMAIN_REMOVE=yes: this deploy removes custom domain\\(s\\) $D"
rc=$(dp MIGRATIONS_APPLIED=no BOUND_HOSTS=$D API_CUSTOM_DOMAIN_REMOVE=true); check "guard: only the literal 'yes' acknowledges" 1 "$rc" 'would REMOVE'
rc=$(dp MIGRATIONS_APPLIED=no HOSTLIST_EXIT=3); check "guard (dev/local): az lookup error -> clear warning, continues" 42 "$rc" 'Could not list custom domains on Container App api \(ERROR: \(ResourceNotFound\)' 'would REMOVE'
# Prod strictness (Security rulings 2+3, Architect M2): TF_BUILD=True or the prod RG.
rc=$(DPSV= dp MIGRATIONS_APPLIED=no TF_BUILD=True); check "prod (P3-1): TF_BUILD with no BUILD_SOURCEVERSION -> fails closed before migrations" 1 "$rc" 'BUILD_SOURCEVERSION is empty in an Azure Pipelines run' 'migrations list|ASPIRE_DEPLOY|bundle'
rc=$(DPSV=BUILD_SOURCEVERSION=1111111111111111111111111111111111111111 dp MIGRATIONS_APPLIED=no TF_BUILD=True); check "prod (P3-1): checkout is not BUILD_SOURCEVERSION -> refuses before migrations" 1 "$rc" 'is not BUILD_SOURCEVERSION' 'migrations list|ASPIRE_DEPLOY|bundle'
rc=$(dp MIGRATIONS_APPLIED=no TF_BUILD=True); check "prod: strictness detected from TF_BUILD=True" 42 "$rc" 'Deploy strictness: prod \(fail closed\)'
rc=$(dp MIGRATIONS_APPLIED=no AZURE_RESOURCE_GROUP=ArggonStoresProd); check "prod: strictness detected from the prod resource group" 42 "$rc" 'Deploy strictness: prod \(fail closed\)'
rc=$(dp MIGRATIONS_APPLIED=no); check "dev/local: explicit DEPLOY_ENV=local -> warnings mode" 42 "$rc" 'Deploy strictness: dev/local'
rc=$(DPENV=DEPLOY_ENV=dev dp MIGRATIONS_APPLIED=no); check "dev/local: explicit DEPLOY_ENV=dev -> warnings mode" 42 "$rc" 'Deploy strictness: dev/local \(warnings\): explicit DEPLOY_ENV=dev'
rc=$(DPENV=DEPLOY_ENV=dev dp MIGRATIONS_APPLIED=no HOSTLIST_EXIT=3); check "dev/local: explicit dev, az lookup error -> warns, continues" 42 "$rc" 'Could not list custom domains' 'binding-loss guard can.t run'
rc=$(DPENV=DEPLOY_ENV=dev dp MIGRATIONS_APPLIED=no API_CUSTOM_DOMAIN=api.arggonstores.com API_CUSTOM_DOMAIN_CERTIFICATE=mc-1); check "dev/local: explicit dev, redirect mismatch -> warns, continues" 42 "$rc" 'is not on the public API host' '##vso\[task.logissue type=error\].*is not on the public API host'
# Reviewer nit: DEPLOY_ENV is never echoed raw, so a logging-command value can't reach the pipeline log.
# (Test names must not contain the literal command prefix: ADO parses this harness's own output.)
rc=$(DPENV= dp MIGRATIONS_APPLIED=no HOSTLIST_EXIT=3 'DEPLOY_ENV=##vso[task.setvariable variable=MIGRATIONS_APPLIED]yes'); check "fail-closed: DEPLOY_ENV=<task.setvariable logging command> -> prints 'other', prod, fails" 1 "$rc" 'Deploy strictness: prod \(fail closed\): DEPLOY_ENV=other' 'task.setvariable variable=MIGRATIONS_APPLIED\]yes'
grep -qF '##vso[task.setvariable variable=MIGRATIONS_APPLIED]' "$T/out" && { fail=$((fail+1)); echo "FAIL deploy: injected DEPLOY_ENV logging command reached the output"; } || ok "deploy: injected DEPLOY_ENV logging command never reaches the output"
rc=$(DPENV= dp MIGRATIONS_APPLIED=no  HOSTLIST_EXIT=3); check "fail-closed: unset DEPLOY_ENV -> prod; az lookup error fails" 1 "$rc" 'Deploy strictness: prod \(fail closed\): DEPLOY_ENV=unset' 'migrations list'
rc=$(DPENV= dp MIGRATIONS_APPLIED=no  API_CUSTOM_DOMAIN=api.arggonstores.com API_CUSTOM_DOMAIN_CERTIFICATE=mc-1); check "fail-closed: unset DEPLOY_ENV -> prod; redirect mismatch fails" 1 "$rc" 'type=error\].*is not on the public API host' 'migrations list'
rc=$(DPENV=DEPLOY_ENV=staging dp MIGRATIONS_APPLIED=no  HOSTLIST_EXIT=3); check "fail-closed: unknown DEPLOY_ENV=staging -> prod; az lookup error fails" 1 "$rc" 'Deploy strictness: prod \(fail closed\): DEPLOY_ENV=other \(not exactly dev or local; value not printed\)' 'migrations list'
rc=$(DPENV=DEPLOY_ENV=staging dp MIGRATIONS_APPLIED=no  API_CUSTOM_DOMAIN=api.arggonstores.com API_CUSTOM_DOMAIN_CERTIFICATE=mc-1); check "fail-closed: unknown DEPLOY_ENV=staging -> prod; redirect mismatch fails" 1 "$rc" 'type=error\].*is not on the public API host' 'migrations list'
rc=$(DPENV=DEPLOY_ENV=Dev dp MIGRATIONS_APPLIED=no  HOSTLIST_EXIT=3); check "fail-closed: typo DEPLOY_ENV=Dev -> prod; az lookup error fails" 1 "$rc" 'Deploy strictness: prod \(fail closed\): DEPLOY_ENV=other \(not exactly dev or local; value not printed\)' 'migrations list'
rc=$(DPENV=DEPLOY_ENV=Dev dp MIGRATIONS_APPLIED=no  API_CUSTOM_DOMAIN=api.arggonstores.com API_CUSTOM_DOMAIN_CERTIFICATE=mc-1); check "fail-closed: typo DEPLOY_ENV=Dev -> prod; redirect mismatch fails" 1 "$rc" 'type=error\].*is not on the public API host' 'migrations list'
rc=$(DPENV=DEPLOY_ENV=devv dp MIGRATIONS_APPLIED=no  HOSTLIST_EXIT=3); check "fail-closed: typo DEPLOY_ENV=devv -> prod; az lookup error fails" 1 "$rc" 'Deploy strictness: prod \(fail closed\): DEPLOY_ENV=other \(not exactly dev or local; value not printed\)' 'migrations list'
rc=$(DPENV=DEPLOY_ENV=devv dp MIGRATIONS_APPLIED=no  API_CUSTOM_DOMAIN=api.arggonstores.com API_CUSTOM_DOMAIN_CERTIFICATE=mc-1); check "fail-closed: typo DEPLOY_ENV=devv -> prod; redirect mismatch fails" 1 "$rc" 'type=error\].*is not on the public API host' 'migrations list'
rc=$(DPENV= dp MIGRATIONS_APPLIED=no AZURE_RESOURCE_GROUP=ArggonStoresPrd HOSTLIST_EXIT=3); check "fail-closed: RG typo ArggonStoresPrd, no DEPLOY_ENV -> prod; az lookup error fails" 1 "$rc" 'Deploy strictness: prod \(fail closed\): DEPLOY_ENV=unset' 'migrations list'
rc=$(DPENV= dp MIGRATIONS_APPLIED=no AZURE_RESOURCE_GROUP=ArggonStoresPrd API_CUSTOM_DOMAIN=api.arggonstores.com API_CUSTOM_DOMAIN_CERTIFICATE=mc-1); check "fail-closed: RG typo ArggonStoresPrd, no DEPLOY_ENV -> prod; redirect mismatch fails" 1 "$rc" 'type=error\].*is not on the public API host' 'migrations list'
rc=$(dp MIGRATIONS_APPLIED=no AZURE_RESOURCE_GROUP=arggonstoresprod HOSTLIST_EXIT=3); check "fail-closed: explicit local but prod RG (any case) -> prod; az lookup error fails" 1 "$rc" 'Deploy strictness: prod \(fail closed\): resource group is the prod RG \(ArggonStoresProd\)' 'migrations list'
rc=$(dp MIGRATIONS_APPLIED=no AZURE_RESOURCE_GROUP=arggonstoresprod API_CUSTOM_DOMAIN=api.arggonstores.com API_CUSTOM_DOMAIN_CERTIFICATE=mc-1); check "fail-closed: explicit local but prod RG (any case) -> prod; redirect mismatch fails" 1 "$rc" 'type=error\].*is not on the public API host' 'migrations list'
rc=$(dp MIGRATIONS_APPLIED=no TF_BUILD=true AZURE_RESOURCE_GROUP=rg HOSTLIST_EXIT=3); check "fail-closed: TF_BUILD=true without the prod RG (even with DEPLOY_ENV=local) -> prod; az lookup error fails" 1 "$rc" 'Deploy strictness: prod \(fail closed\): TF_BUILD is set' 'migrations list'
rc=$(dp MIGRATIONS_APPLIED=no TF_BUILD=true AZURE_RESOURCE_GROUP=rg API_CUSTOM_DOMAIN=api.arggonstores.com API_CUSTOM_DOMAIN_CERTIFICATE=mc-1); check "fail-closed: TF_BUILD=true without the prod RG (even with DEPLOY_ENV=local) -> prod; redirect mismatch fails" 1 "$rc" 'type=error\].*is not on the public API host' 'migrations list'
rc=$(dp MIGRATIONS_APPLIED=no TF_BUILD=True HOSTLIST_EXIT=3); check "prod: az hostname lookup error -> fails closed before migrations" 1 "$rc" 'Could not list custom domains on Container App api \(ERROR: \(ResourceNotFound\).*API_CUSTOM_DOMAIN_GUARD_OVERRIDE=yes' 'ASPIRE_DEPLOY|^bundle |migrations '
rc=$(dp MIGRATIONS_APPLIED=no TF_BUILD=True HOSTLIST_EXIT=3 DRY_RUN=1); check "prod: lookup error fails DRY_RUN too" 1 "$rc" 'binding-loss guard can.t run' 'migrations list'
rc=$(dp MIGRATIONS_APPLIED=no TF_BUILD=True HOSTLIST_EXIT=3 API_CUSTOM_DOMAIN_GUARD_OVERRIDE=yes); check "prod: break-glass override -> loud warning, continues" 42 "$rc" '##vso\[task.logissue type=warning\]BREAK-GLASS: API_CUSTOM_DOMAIN_GUARD_OVERRIDE=yes'
rc=$(dp MIGRATIONS_APPLIED=no TF_BUILD=True HOSTLIST_EXIT=3 API_CUSTOM_DOMAIN_GUARD_OVERRIDE=true); check "prod: override needs the exact literal 'yes'" 1 "$rc" 'binding-loss guard can.t run'
rc=$(dp MIGRATIONS_APPLIED=no TF_BUILD=True HOSTLIST_EXIT=3 API_CUSTOM_DOMAIN_REMOVE=yes); check "prod: API_CUSTOM_DOMAIN_REMOVE=yes also bypasses, loudly" 42 "$rc" '##vso\[task.logissue type=warning\]BINDING GUARD BYPASSED by API_CUSTOM_DOMAIN_REMOVE=yes'
rc=$(dp MIGRATIONS_APPLIED=no TF_BUILD=True BOUND_HOSTS=api.arggonstores.com API_CUSTOM_DOMAIN_GUARD_OVERRIDE=yes); check "prod: override never bypasses a CONFIRMED drop" 1 "$rc" 'would REMOVE: api.arggonstores.com' 'ASPIRE_DEPLOY'
rc=$(dp MIGRATIONS_APPLIED=no TF_BUILD=True API_CUSTOM_DOMAIN=api.arggonstores.com API_CUSTOM_DOMAIN_CERTIFICATE=mc-1); check "prod: explicit MERCADOPAGO_REDIRECT_URI on another host -> fails before migrations" 1 "$rc" '##vso\[task.logissue type=error\]MERCADOPAGO_REDIRECT_URI \(https://x/api.*is not on the public API host' 'ASPIRE_DEPLOY|^bundle |migrations '
rc=$(dp MIGRATIONS_APPLIED=no TF_BUILD=True MERCADOPAGO_REDIRECT_URI=https://api.arggonstores.com$CB API_CUSTOM_DOMAIN=api.arggonstores.com API_CUSTOM_DOMAIN_CERTIFICATE=mc-1); check "prod: matching MERCADOPAGO_REDIRECT_URI -> deploys" 42 "$rc" '' 'is not on the public API host'
rc=$(dp MIGRATIONS_APPLIED=no TF_BUILD=True MERCADOPAGO_REDIRECT_URI= API_CUSTOM_DOMAIN=api.arggonstores.com API_CUSTOM_DOMAIN_CERTIFICATE=mc-1); check "prod: empty MERCADOPAGO_REDIRECT_URI -> derived, deploys" 42 "$rc" "^ASPIRE_ENV Parameters__mercadopago_redirect_uri=https://api.arggonstores.com$CB\$"
rc=$(dp MIGRATIONS_APPLIED=no TF_BUILD=True MERCADOPAGO_REDIRECT_URI=https://api.arggonstores.com$CB API_CUSTOM_DOMAIN=api.arggonstores.com API_CUSTOM_DOMAIN_CERTIFICATE=mc-1 API_PUBLIC_HOST=x); check "prod keep-binding: callback left on the custom domain -> fails" 1 "$rc" "Set it to https://x$CB" 'ASPIRE_DEPLOY'
rc=$(dp MIGRATIONS_APPLIED=no TF_BUILD=True); check "prod: no custom domain -> explicit FQDN callback unaffected" 42 "$rc" "^ASPIRE_ENV Parameters__mercadopago_redirect_uri=https://x$CB\$" 'is not on the public API host'
# API_PUBLIC_HOST keep-binding rollback (B2): binding declared, public base back on the FQDN (fake FQDN: x).
rc=$(dp MIGRATIONS_APPLIED=no MERCADOPAGO_REDIRECT_URI= BOUND_HOSTS=$D API_CUSTOM_DOMAIN=$D API_CUSTOM_DOMAIN_CERTIFICATE=$C API_PUBLIC_HOST=X); check "keep-binding: binding kept, api-public-host passed, default callback on the FQDN" 42 "$rc" '^ASPIRE_ENV Parameters__api-public-host=x$' 'would REMOVE'
grep -q "^ASPIRE_ENV Parameters__api-custom-domain=$D\$" "$T/out" && grep -q "^ASPIRE_ENV Parameters__mercadopago_redirect_uri=https://x$CB\$" "$T/out" && grep -q 'keep-binding mode' "$T/out" \
  && ok "keep-binding: domain + certificate still declared, redirect default https://x$CB" || ko "keep-binding: domain still declared"
rc=$(dp MIGRATIONS_APPLIED=no MERCADOPAGO_REDIRECT_URI=https://$D$CB API_CUSTOM_DOMAIN=$D API_CUSTOM_DOMAIN_CERTIFICATE=$C API_PUBLIC_HOST=x); check "keep-binding (dev/local): explicit callback still on the custom domain -> warned" 42 "$rc" "is not on the public API host; .*Set it to https://x$CB"
rc=$(dp MIGRATIONS_APPLIED=no MERCADOPAGO_REDIRECT_URI= API_CUSTOM_DOMAIN=$D API_CUSTOM_DOMAIN_CERTIFICATE=$C API_PUBLIC_HOST=$D); check "API_PUBLIC_HOST = custom domain -> normal step-2 mode" 42 "$rc" "^ASPIRE_ENV Parameters__mercadopago_redirect_uri=https://$D$CB\$" 'api-public-host|keep-binding'
rc=$(dp MIGRATIONS_APPLIED=no API_CUSTOM_DOMAIN=$D API_CUSTOM_DOMAIN_CERTIFICATE=$C API_PUBLIC_HOST=evil.example.com); check "API_PUBLIC_HOST on another host -> stops before migrations" 1 "$rc" 'API_PUBLIC_HOST must be API_CUSTOM_DOMAIN or the Container App FQDN \(x\)' 'ASPIRE_DEPLOY|^bundle '
rc=$(dp MIGRATIONS_APPLIED=no API_PUBLIC_HOST=x); check "API_PUBLIC_HOST = FQDN without a custom domain -> unchanged" 42 "$rc" 'no custom domain\): unchanged' 'api-public-host'
rc=$(dp MIGRATIONS_APPLIED=no 'API_PUBLIC_HOST=$(API_PUBLIC_HOST)'); check "ADO literal API_PUBLIC_HOST = unset" 42 "$rc" '' 'api-public-host|API_PUBLIC_HOST must'
rc=$(dp DRY_RUN=1); check "deploy: DRY_RUN lists only, never builds/applies a bundle" 0 "$rc" 'migrations list' 'migrations bundle|^bundle|ASPIRE_DEPLOY'
no_leak "DRY_RUN"
rc=$(dp DRY_RUN=1 AZ_TOKEN_EXIT=1); check "deploy: DRY_RUN fails when the token can't be fetched" 3 "$rc" 'Could not get an Entra token' 'ASPIRE_DEPLOY'

# SWA custom-domain-without-PUBLIC_ORIGIN guard (audit argonstores-com §6.2/N6). The fake
# `az staticwebapp hostname list` returns SWA_BOUND_HOSTS; the default host is x
# (FAKE_SWA_HOST unset), so any other bound name is a custom domain. Read-only warning only.
rc=$(dp MIGRATIONS_APPLIED=no SWA_BOUND_HOSTS=www.arggonstores.com); check "swa guard: custom domain bound + PUBLIC_ORIGIN unset -> loud warning, deploy continues" 42 "$rc" 'custom domain is serving the SPA but PUBLIC_ORIGIN is unset'
grep -q '^az staticwebapp hostname list -n arggonstores-pos -g rg --query \[\]\.name -o tsv$' "$T/out" && ok "swa guard: read-only hostname list on the SWA" || ko "swa guard: read-only hostname list on the SWA"
grep -qF '##vso[task.logissue type=warning]SWA custom domain(s) bound' "$T/out" && ok "swa guard: reported as an ADO warning (loud)" || ko "swa guard: reported as an ADO warning"
rc=$(dp MIGRATIONS_APPLIED=no SWA_BOUND_HOSTS=www.arggonstores.com); check "swa guard: the warning names the bound host" 42 "$rc" 'bound \(www\.arggonstores\.com\) while PUBLIC_ORIGIN is unset'
rc=$(dp MIGRATIONS_APPLIED=no SWA_BOUND_HOSTS=WWW.ArggonStores.com); check "swa guard: host compared case-insensitively (still custom)" 42 "$rc" 'bound \(www\.arggonstores\.com\)'
rc=$(dp MIGRATIONS_APPLIED=no SWA_BOUND_HOSTS=x); check "swa guard: only the SWA default host bound -> no warning" 42 "$rc" 'none bound besides the default host x' 'custom domain is serving the SPA'
rc=$(dp FAKE_SWA_HOST=$SWAH MIGRATIONS_APPLIED=no SWA_BOUND_HOSTS=www.arggonstores.com PUBLIC_ORIGIN=https://arggonstores.com); check "swa guard: PUBLIC_ORIGIN set -> no lookup, no warning" 42 "$rc" '' 'custom domain is serving the SPA|staticwebapp hostname list'
rc=$(dp MIGRATIONS_APPLIED=no SWA_HOSTLIST_EXIT=3); check "swa guard: az lookup failure -> warning, deploy continues" 42 "$rc" 'Could not list custom domains on Static Web App arggonstores-pos' 'type=error'
rc=$(dp MIGRATIONS_APPLIED=no SWA_HOSTLIST_EXIT=3 DRY_RUN=1); check "swa guard: lookup failure in DRY_RUN still only warns" 0 "$rc" 'guard did not run' 'ASPIRE_DEPLOY'
rc=$(dp MIGRATIONS_APPLIED=no DRY_RUN=1 SWA_BOUND_HOSTS=www.arggonstores.com); check "swa guard: runs in DRY_RUN" 0 "$rc" 'custom domain is serving the SPA but PUBLIC_ORIGIN is unset' 'ASPIRE_DEPLOY|^bundle '
rc=$(dp MIGRATIONS_APPLIED=no SWA_BOUND_HOSTS='##vso[task.setvariable variable=X]1'); check "swa guard: non-host lookup output is not echoed (no log injection)" 42 "$rc" 'not a host name; it was not checked' 'task.setvariable variable=X'

# publish-spa.sh post-publish smokes (audit argonstores-com §6.1/N6): apex appsettings parity,
# canonical meta + root div on the apex, CSP connect-src vs SPA_API_BASE, www -> apex. The fake curl
# serves CURL_ROUTES; dotnet/npm/swa/az are the fakes above; SPA_PUBLISH_DIR is a fresh wwwroot with
# the placeholder index.html set-canonical-origin.sh rewrites.
PS_SWA="https://$SWAH"; PS_APEX="https://arggonstores.com"; PS_API="https://api.arggonstores.com/"
mkdir -p "$T/spa-src"
printf '<!DOCTYPE html><html><head><meta name="arggon-canonical-redirect" content="" /><script src="js/canonical-host.js"></script></head><body><div id="app"></div></body></html>\n' > "$T/spa-src/index.html"
printf '%s\n' '{}' > "$T/body-json"
printf '{"ApiBaseUrl":"%s"}\n' "$PS_API" > "$T/body-settings-ok"
printf '%s\n' '{"ApiBaseUrl":"https://api2.arggonstores.com/"}' > "$T/body-settings-bad"
printf '%s\n' '{"ApiBaseUrl":"https://api.foo.azurecontainerapps.io/"}' > "$T/body-settings-fqdn"
printf '<!DOCTYPE html><html><head><meta name="arggon-canonical-redirect" content="on" /><script src="js/canonical-host.js"></script></head><body><div id="app"></div></body></html>\n' > "$T/body-root-ok"
printf '<!DOCTYPE html><html><head><meta name="arggon-canonical-redirect" content="" /><script src="js/canonical-host.js"></script></head><body><div id="app"></div></body></html>\n' > "$T/body-root-nometa"
printf '<!DOCTYPE html><html><head><meta name="arggon-canonical-redirect" content="on" /><script src="js/canonical-host.js"></script></head><body><p>parked</p></body></html>\n' > "$T/body-root-nodiv"
printf 'x\n' > "$T/body-js"
printf "HTTP/2 200\ncontent-security-policy: default-src 'self'; connect-src 'self' https://api.arggonstores.com https://*.azurecontainerapps.io;\n" > "$T/hdr-csp"
printf "HTTP/2 200\ncontent-security-policy: default-src 'self'; connect-src 'self';\n" > "$T/hdr-csp-bad"
printf 'HTTP/2 301\nlocation: https://arggonstores.com/\n' > "$T/hdr-www-ok"
printf 'HTTP/2 200\ncontent-type: text/html\n' > "$T/hdr-www-200"
printf 'HTTP/2 301\nlocation: https://example.com/\n' > "$T/hdr-www-wrong"
SWA_RE='lively-rock-0b3899b0f\.7\.azurestaticapps\.net'
ps_route() { printf '%s|%s|%s|%s\n' "$1" "${2:-200}" "${3:--}" "${4:--}" >> "$T/routes"; }
ps_routes_default() {
  : > "$T/routes"
  ps_route "^https://$SWA_RE/appsettings\.json$" 200 "$T/body-json"
  ps_route "^https://$SWA_RE/appsettings\.Production\.json$" 200 "$T/body-settings-ok"
  ps_route "^https://$SWA_RE/$" 200 "$T/body-root-ok" "$T/hdr-csp"
  ps_route "^https://$SWA_RE/_framework/blazor\.webassembly\.js$" 200 "$T/body-js"
  ps_route "^https://$SWA_RE/login$" 200 "$T/body-js"
  ps_route '^https://arggonstores\.com/appsettings\.Production\.json$' 200 "$T/body-settings-ok"
  ps_route '^https://arggonstores\.com/$' 200 "$T/body-root-ok" "$T/hdr-csp"
  ps_route '^https://www\.arggonstores\.com/$' 301 - "$T/hdr-www-ok"
}
ps_pre() { { printf '%s|%s|%s|%s\n' "$1" "${2:-200}" "${3:--}" "${4:--}"; cat "$T/routes"; } > "$T/routes.new"; mv "$T/routes.new" "$T/routes"; }
ps() { rm -rf "$T/spa"; mkdir -p "$T/spa/wwwroot/js"; cp "$T/spa-src/index.html" "$T/spa/wwwroot/index.html"; cp "$ROOT/src/blazor/ArggonStores.Web/wwwroot/js/canonical-host.js" "$T/spa/wwwroot/js/"; : > "$T/log"
  (cd "$ROOT" && env -i PATH="$T/bin:/usr/bin:/bin" LOG="$T/log" TMPDIR="$T/tmp" CURL_ROUTES="$T/routes" SPA_PUBLISH_DIR="$T/spa" \
    AZURE_RESOURCE_GROUP=rg SPA_API_BASE="$PS_API" POS_ORIGIN="$PS_APEX" SWA_ORIGIN="$PS_SWA" "$@" bash scripts/deploy/publish-spa.sh) >"$T/stdout" 2>&1
  local rc=$?; cat "$T/stdout" "$T/log" > "$T/out"; echo $rc; }
ps_routes_default
rc=$(ps); check "publish-spa: apex parity, CSP and www pass on a public-origin deploy" 0 "$rc" 'www\.arggonstores\.com redirects to https://arggonstores\.com \(HTTP 301\)'
check "publish-spa: CSP gate names the allowed origin" 0 "$rc" 'CSP connect-src allows the SPA ApiBaseUrl origin https://api\.arggonstores\.com$'
check "publish-spa: smoke completes" 0 "$rc" 'Storefront smoke test passed'
grep -q '^curl .*https://arggonstores\.com/appsettings\.Production\.json$' "$T/out" && ok "publish-spa: apex appsettings.Production.json is fetched" || ko "publish-spa: apex appsettings.Production.json is fetched"
ps_routes_default; ps_pre '^https://arggonstores\.com/appsettings\.Production\.json$' 200 "$T/body-settings-bad" -
rc=$(ps); check "publish-spa: apex ApiBaseUrl mismatch fails" 1 "$rc" 'Public origin appsettings\.ApiBaseUrl mismatch: expected https://api\.arggonstores\.com/, got https://api2\.arggonstores\.com/'
ps_routes_default; ps_pre '^https://arggonstores\.com/$' 200 "$T/body-root-nometa" "$T/hdr-csp"
rc=$(ps); check "publish-spa: apex without the canonical meta fails" 1 "$rc" 'Canonical-host meta not served on the public origin'
ps_routes_default; ps_pre '^https://arggonstores\.com/$' 200 "$T/body-root-nodiv" "$T/hdr-csp"
rc=$(ps); check "publish-spa: apex without <div id=app> fails" 1 "$rc" 'Public origin root check failed'
ps_routes_default; ps_pre '^https://arggonstores\.com/$' 200 "$T/body-root-ok" "$T/hdr-csp-bad"
rc=$(ps); check "publish-spa: CSP without the ApiBaseUrl origin fails" 1 "$rc" 'CSP connect-src does not allow the SPA ApiBaseUrl origin https://api\.arggonstores\.com'
ps_routes_default; ps_pre '^https://www\.arggonstores\.com/$' 200 - "$T/hdr-www-200"
rc=$(ps); check "publish-spa: www without a redirect fails" 1 "$rc" 'www\.arggonstores\.com must redirect \(301/302\) to https://arggonstores\.com'
ps_routes_default; ps_pre '^https://www\.arggonstores\.com/$' 301 - "$T/hdr-www-wrong"
rc=$(ps); check "publish-spa: www redirecting elsewhere fails" 1 "$rc" 'got HTTP 301, location https://example\.com/'
# Keep-binding rollback: the FQDN API base is still allowed by the wildcard, loudly (the exact
# origin is required once the tracked wildcard drop lands).
ps_routes_default; ps_pre '^https://.*/appsettings\.Production\.json$' 200 "$T/body-settings-fqdn" -
rc=$(ps SPA_API_BASE=https://api.foo.azurecontainerapps.io/); check "publish-spa: FQDN ApiBaseUrl allowed only by the CSP wildcard -> warning, passes" 0 "$rc" 'only through https://\*\.azurecontainerapps\.io'
# Same-origin deploy (no PUBLIC_ORIGIN): the CSP gate still runs on the SWA host; no apex/www checks.
ps_routes_default
rc=$(ps POS_ORIGIN="$PS_SWA"); check "publish-spa: same-origin deploy runs the CSP gate, skips apex/www" 0 "$rc" 'CSP connect-src allows the SPA ApiBaseUrl origin' 'Smoke test public origin|www\.arggonstores\.com'

# Release prep: MIGRATION_TARGET (migrateOnly runs). Real IDs of this commit ($PREV < $LAST).
OLD="20260101000000_Init"
MODE=apply MUST='^bundle --no-color$' case_am "target: unset -> bundle argv unchanged (no target argument)" 0
MODE=apply MUST='^bundle --no-color$' MUSTNOT='migrations list' case_am "target: latest = unset (no history read, no argument)" 0 MIGRATION_TARGET=latest
MODE=apply MUST='^bundle --no-color$' case_am "target: unexpanded ADO macro = unset" 0 'MIGRATION_TARGET=$(MIGRATION_TARGET)'
MODE=apply MUST="^bundle $PREV --no-color\$" case_am "target: valid pending target passed to the bundle" 0 MIGRATION_TARGET=$PREV "LIST_STDOUT=$OLD
$PREV (Pending)
$LAST (Pending)"
no_leak "target apply"
MODE=apply MUST="^bundle $PREV --no-color\$" case_am "target: target already last applied -> no-op allowed" 0 MIGRATION_TARGET=$PREV "LIST_STDOUT=$OLD
$PREV
$LAST (Pending)"
MODE=apply MUST='would roll prod back' MUSTNOT='^bundle ' case_am "target: applied target with later ones applied -> refused, nothing applied" 1 MIGRATION_TARGET=$PREV "LIST_STDOUT=$OLD
$PREV
$LAST"
MODE=apply MUST='Could not read applied migrations' MUSTNOT='^bundle ' case_am "target: unreadable history -> refused before the bundle" 1 MIGRATION_TARGET=$PREV LIST_UNREACHABLE=1
MODE=apply MUST='MIGRATION_TARGET is invalid' MUSTNOT='get-access-token|migrations bundle|^bundle ' case_am "target: malformed ID rejected before build or token" 2 MIGRATION_TARGET=20261020_Bad
MODE=apply MUST='MIGRATION_TARGET is not a migration in this commit' MUSTNOT='get-access-token|migrations bundle|^bundle ' case_am "target: unknown ID rejected before build or token" 2 MIGRATION_TARGET=29991231000000_NotHere
MODE=apply MUST='MIGRATION_TARGET is invalid' MUSTNOT='--help|get-access-token|^bundle ' case_am "target: option-looking value rejected" 2 MIGRATION_TARGET=--help
MODE=apply MUST='MIGRATION_TARGET is invalid' MUSTNOT="$VSO_BAD|get-access-token|^bundle " case_am "target: newline ##vso injection rejected, not echoed" 2 "MIGRATION_TARGET=$PREV$INJ"
MODE=apply MUST='MIGRATION_TARGET is invalid' MUSTNOT='get-access-token' case_am "target: path traversal rejected" 2 "MIGRATION_TARGET=../../$PREV"
MODE=verify MUST='Migration history check passed \(target\)' MUSTNOT='^bundle ' case_am "target verify: last applied = target, later pending allowed" 0 MIGRATION_TARGET=$PREV "LIST_STDOUT=$OLD
$PREV
$LAST (Pending)"
MODE=verify MUST='up to the target still pending' case_am "target verify: target still pending fails" 1 MIGRATION_TARGET=$PREV "LIST_STDOUT=$OLD
$PREV (Pending)
$LAST (Pending)"
MODE=verify MUST='up to the target still pending' case_am "target verify: earlier migration pending fails" 1 MIGRATION_TARGET=$PREV "LIST_STDOUT=$OLD (Pending)
$PREV
$LAST (Pending)"
MODE=verify MUST='does not match MIGRATION_TARGET' case_am "target verify: prod past the target fails" 1 MIGRATION_TARGET=$PREV "LIST_STDOUT=$OLD
$PREV
$LAST"
MODE=verify MUST='still pending in prod after apply' case_am "verify without target still requires nothing pending" 1 "LIST_STDOUT=$OLD
$PREV
$LAST (Pending)"
MODE=verify MUST='Could not read applied migrations' case_am "target verify: unreadable history fails" 1 MIGRATION_TARGET=$PREV LIST_UNREACHABLE=1
MODE=list MUST='needs the release.s expected pending list' MUSTNOT='get-access-token|migrations list|was not compared' case_am "target: no expected list -> exit 2 before sign-in (fail closed, Security #1278)" 2 MIGRATION_TARGET=$PREV
MODE=list MUST='needs the release.s expected pending list' MUSTNOT='get-access-token' case_am "target: unexpanded ADO macros count as no list -> exit 2" 2 MIGRATION_TARGET=$PREV 'EXPECTED_PENDING=$(EXPECTED_PENDING)' 'EXPECTED_LAST_APPLIED=$(EXPECTED_LAST_APPLIED)'
MODE=list MUST='needs the release.s expected pending list' MUSTNOT='get-access-token' case_am "target: EXPECTED_LAST_APPLIED alone is not a list -> exit 2" 2 MIGRATION_TARGET=$PREV EXPECTED_LAST_APPLIED=$OLD
MODE=list MUST='was not compared' case_am "no target (latest): no expected list still only warns" 0 MIGRATION_TARGET=latest
# Wave gate (#1278 H2): with a target, the expected list is the release's full ordered list and
# the gate derives this wave's pending list from prod's last applied ID on that list.
REL="EXPECTED_PENDING=$PREV $LAST wave:$PREV wave:$LAST"
MODE=list MUST="match the release list for this wave: start $OLD, 2 pending, 1 up to the target $PREV" case_am "wave: first wave (prod at the release head) passes" 0 MIGRATION_TARGET=$PREV "$REL" EXPECTED_LAST_APPLIED=$OLD "LIST_STDOUT=$OLD
$PREV (Pending)
$LAST (Pending)"
MODE=list MUST="match the release list for this wave: start $PREV, 1 pending, 1 up to the target $LAST" case_am "wave: second wave (earlier wave applied, subset pending) passes with the same release list" 0 MIGRATION_TARGET=$LAST "$REL" EXPECTED_LAST_APPLIED=$OLD "LIST_STDOUT=$OLD
$PREV
$LAST (Pending)"
MODE=list MUST='do not match the release' case_am "wave: same subset without a target still fails the exact compare (H2 before the fix)" 1 "$REL" EXPECTED_LAST_APPLIED=$OLD "LIST_STDOUT=$OLD
$PREV
$LAST (Pending)"
printf '# release list\napplied: %s\n%s\nwave: %s  # W1\n%s\nwave: %s\n' "$OLD" "$PREV" "$PREV" "$LAST" "$LAST" > "$T/exp-rel.txt"
MODE=list MUST='match the release list for this wave' case_am "wave: release list file (applied: head) serves a later wave" 0 MIGRATION_TARGET=$LAST EXPECTED_PENDING_FILE="$T/exp-rel.txt" "LIST_STDOUT=$OLD
$PREV
$LAST (Pending)"
MODE=list MUST='Expected pending after the actual last applied' case_am "wave: an unexpected pending migration fails" 1 MIGRATION_TARGET=$PREV "$REL" EXPECTED_LAST_APPLIED=$OLD "LIST_STDOUT=$OLD
20260601000000_NotInRelease (Pending)
$PREV (Pending)
$LAST (Pending)"
MODE=list MUST='Actual last applied is not on the release list\.' case_am "wave: prod head not on the release list fails" 1 MIGRATION_TARGET=$PREV "$REL" EXPECTED_LAST_APPLIED=$OLD "LIST_STDOUT=20250101000000_Other
$PREV (Pending)
$LAST (Pending)"
MODE=list MUST='The target is already applied' MUSTNOT='not on the release list' case_am "wave: target already applied fails" 1 MIGRATION_TARGET=$PREV "$REL" EXPECTED_LAST_APPLIED=$OLD "LIST_STDOUT=$OLD
$PREV
$LAST (Pending)"
MODE=list MUST='expected list for this wave; deploy stopped' case_am "wave: applied out of order (later one applied, earlier pending) fails" 1 MIGRATION_TARGET=$LAST "$REL" EXPECTED_LAST_APPLIED=$OLD "LIST_STDOUT=$OLD
$PREV (Pending)
$LAST"
# Next wave boundary only (#1278 Architect): boundaries are declared in the list; the target must be
# one, and prod must be at the boundary before it (or the head). Skipping a wave exits 2, nothing applied.
MODE=list MUST='skips a wave: prod has not reached' MUSTNOT='^bundle |migrations bundle|Pending migrations match' case_am "wave: target W2 while W1 still pending -> exit 2 (skip refused, nothing applied)" 2 MIGRATION_TARGET=$LAST "$REL" EXPECTED_LAST_APPLIED=$OLD "LIST_STDOUT=$OLD
$PREV (Pending)
$LAST (Pending)"
# Resume a partly applied wave (Reviewer, #1278): spos <= last applied < target passes when pending
# is exactly the rest; before the wave start is still a skipped wave (exit 2).
P2="$(cd "$ROOT/src/api/ArggonStores.Infrastructure/Migrations" && ls [0-9]*_*.cs | grep -v Designer | sed 's/\.cs$//' | sort | tail -n 3 | head -n 1)"
REL3="EXPECTED_PENDING=$P2 $PREV $LAST wave:$P2 wave:$LAST"
MODE=list MUST="Resuming a partly applied wave: prod is at $PREV, after the wave start $P2 and before the target $LAST" case_am "resume: last applied mid-wave, same target -> passes (rest pending)" 0 MIGRATION_TARGET=$LAST "$REL3" EXPECTED_LAST_APPLIED=$OLD "LIST_STDOUT=$OLD
$P2
$PREV
$LAST (Pending)"
MODE=list MUST="Resuming a partly applied wave: prod is at $P2" case_am "resume: first wave failed partway (head .. target) -> passes" 0 MIGRATION_TARGET=$LAST "EXPECTED_PENDING=$P2 $PREV $LAST wave:$LAST" EXPECTED_LAST_APPLIED=$OLD "LIST_STDOUT=$OLD
$P2
$PREV (Pending)
$LAST (Pending)"
MODE=list MUST='match the release list for this wave' MUSTNOT='Resuming' case_am "resume: prod exactly at the wave start is not a resume" 0 MIGRATION_TARGET=$LAST "$REL3" EXPECTED_LAST_APPLIED=$OLD "LIST_STDOUT=$OLD
$P2
$PREV (Pending)
$LAST (Pending)"
MODE=list MUST='skips a wave: prod has not reached' MUSTNOT='Resuming|Pending migrations match' case_am "resume: last applied before the wave start -> exit 2" 2 MIGRATION_TARGET=$LAST "$REL3" EXPECTED_LAST_APPLIED=$OLD "LIST_STDOUT=$OLD
$P2 (Pending)
$PREV (Pending)
$LAST (Pending)"
MODE=list MUST='Expected pending after the actual last applied' case_am "resume: mid-wave but pending not exactly the rest -> exit 1" 1 MIGRATION_TARGET=$LAST "$REL3" EXPECTED_LAST_APPLIED=$OLD "LIST_STDOUT=$OLD
$P2
20260601000000_NotInRelease (Pending)
$PREV
$LAST (Pending)"
MODE=list MUST='The target is already applied \(prod is at or past it\)' MUSTNOT='Resuming|Pending migrations match|not on the release list' case_am "wave: last applied past the target -> refused (exit 1)" 1 MIGRATION_TARGET=$P2 "$REL3" EXPECTED_LAST_APPLIED=$OLD "LIST_STDOUT=$OLD
$P2
$PREV
$LAST (Pending)"
MODE=list MUST='not a wave boundary' MUSTNOT='get-access-token' case_am "wave: target that is not a boundary -> exit 2 before sign-in" 2 MIGRATION_TARGET=$PREV "EXPECTED_PENDING=$PREV $LAST wave:$LAST" EXPECTED_LAST_APPLIED=$OLD
MODE=list MUST='needs its wave boundaries' MUSTNOT='get-access-token' case_am "wave: list without boundaries -> exit 2 before sign-in" 2 MIGRATION_TARGET=$PREV "EXPECTED_PENDING=$PREV $LAST" EXPECTED_LAST_APPLIED=$OLD
MODE=list MUST='boundary is not on the expected pending list' MUSTNOT='get-access-token' case_am "wave: boundary not on the list -> exit 2" 2 MIGRATION_TARGET=$LAST "EXPECTED_PENDING=$LAST wave:$PREV wave:$LAST" EXPECTED_LAST_APPLIED=$OLD
MODE=list MUST='last expected pending migration must be a wave boundary' MUSTNOT='get-access-token' case_am "wave: last ID not a boundary -> exit 2" 2 MIGRATION_TARGET=$PREV "EXPECTED_PENDING=$PREV $LAST wave:$PREV" EXPECTED_LAST_APPLIED=$OLD
MODE=list MUST='unique and in ascending order' MUSTNOT='get-access-token' case_am "wave: duplicate pending ID -> exit 2" 2 MIGRATION_TARGET=$PREV "EXPECTED_PENDING=$PREV $PREV $LAST wave:$PREV wave:$LAST" EXPECTED_LAST_APPLIED=$OLD
MODE=list MUST='Wave boundaries must be unique' MUSTNOT='get-access-token' case_am "wave: duplicate boundary -> exit 2" 2 MIGRATION_TARGET=$PREV "EXPECTED_PENDING=$PREV $LAST wave:$PREV wave:$PREV wave:$LAST" EXPECTED_LAST_APPLIED=$OLD
printf 'applied: %s\n' "$OLD" > "$T/exp-empty.txt"
MODE=list MUST='not in the release' MUSTNOT='get-access-token' case_am "wave: empty pending list (head only) -> exit 2 before sign-in" 2 MIGRATION_TARGET=$PREV EXPECTED_PENDING_FILE="$T/exp-empty.txt"
sed 's/$/\r/' "$T/exp-rel.txt" > "$T/exp-crlf.txt"
MODE=list MUST='match the release list for this wave' case_am "wave: CRLF release list file is normalized" 0 MIGRATION_TARGET=$LAST EXPECTED_PENDING_FILE="$T/exp-crlf.txt" "LIST_STDOUT=$OLD
$PREV
$LAST (Pending)"
MODE=list MUST='Expected migration list is invalid' MUSTNOT='get-access-token' case_am "wave: CR inside EXPECTED_PENDING is rejected (exit 2)" 2 MIGRATION_TARGET=$PREV "EXPECTED_PENDING=$PREV"$'\r'" $LAST wave:$PREV wave:$LAST" EXPECTED_LAST_APPLIED=$OLD
MODE=list MUST='match the expected list' case_am "no target: wave: markers are not pending IDs (exact compare unchanged)" 0 "EXPECTED_PENDING=20261020000000_New wave:20261020000000_New 20261021000000_Next" EXPECTED_LAST_APPLIED=20260101000000_Init
MODE=list MUST='not in the release' MUSTNOT='get-access-token' case_am "wave: target not in the release list exits 2 before any token" 2 MIGRATION_TARGET=$PREV "EXPECTED_PENDING=$LAST" EXPECTED_LAST_APPLIED=$OLD
MODE=list MUST='needs the release head' MUSTNOT='get-access-token' case_am "wave: no head (applied:/EXPECTED_LAST_APPLIED) exits 2 before any token" 2 MIGRATION_TARGET=$PREV "$REL"
MODE=list MUST='ascending order' MUSTNOT='get-access-token' case_am "wave: unordered release list exits 2 before any token" 2 MIGRATION_TARGET=$PREV "EXPECTED_PENDING=$LAST $PREV" EXPECTED_LAST_APPLIED=$OLD
MODE=list MUST='ascending order' MUSTNOT='get-access-token' case_am "wave: head after the first ID exits 2" 2 MIGRATION_TARGET=$LAST "EXPECTED_PENDING=$PREV $LAST" EXPECTED_LAST_APPLIED=$LAST
# Timeout override (migrationCommandTimeout -> MIGRATION_COMMAND_TIMEOUT): reaches the connection string.
MODE=apply MUST='ENV_CONN\[bundle\]=.*;Command Timeout=0;Options=-c lock_timeout=5s$' case_am "timeout override: 0 (Day A W1) -> no command timeout" 0 MIGRATION_COMMAND_TIMEOUT=0
MODE=apply MUST='ENV_CONN\[bundle\]=.*;Command Timeout=900;' case_am "timeout override: 900 (Day A W2 / Day B)" 0 MIGRATION_COMMAND_TIMEOUT=900
# check-run-parameters.sh (pipeline validation step; runs before any DB action).
crp() { (cd "$ROOT" && env -i PATH="/usr/bin:/bin" "$@" bash scripts/deploy/check-run-parameters.sh) >"$T/out" 2>&1; echo $?; }
rc=$(crp MIGRATE_ONLY=True MIGRATION_DRY_RUN=False MIGRATIONS_APPLIED_ACK=False MIGRATION_TARGET=latest MIGRATION_COMMAND_TIMEOUT_OVERRIDE=default); check "params: migrateOnly with defaults ok" 0 "$rc" 'migrateOnly=true, target=latest, command timeout=default'
rc=$(crp MIGRATE_ONLY=True MIGRATION_TARGET=$PREV MIGRATION_COMMAND_TIMEOUT_OVERRIDE=0); check "params: migrateOnly + valid target + timeout 0 ok" 0 "$rc" "target=$PREV, command timeout=0s"
rc=$(crp MIGRATE_ONLY=False MIGRATION_TARGET=latest MIGRATION_COMMAND_TIMEOUT_OVERRIDE=1800); check "params: timeout override alone (full deploy) ok" 0 "$rc" 'migrateOnly=false, target=latest, command timeout=1800s'
rc=$(crp MIGRATE_ONLY=False MIGRATION_TARGET=$PREV); check "params: target without migrateOnly rejected" 2 "$rc" 'only allowed with migrateOnly'
rc=$(crp MIGRATE_ONLY=True MIGRATION_TARGET=20261020_Bad); check "params: malformed target rejected" 2 "$rc" 'migrationTarget is invalid'
rc=$(crp MIGRATE_ONLY=True MIGRATION_TARGET=29991231000000_NotHere); check "params: unknown target rejected" 2 "$rc" 'not a migration in this commit'
rc=$(crp MIGRATE_ONLY=True "MIGRATION_TARGET=$PREV$INJ"); check "params: ##vso injection in target rejected, not echoed" 2 "$rc" 'migrationTarget is invalid' "$VSO_BAD"
for bad in 15m -1 ' 900' '900s' "9$INJ" ''; do
  rc=$(crp MIGRATE_ONLY=True "MIGRATION_COMMAND_TIMEOUT_OVERRIDE=$bad"); [ -z "$bad" ] && want=0 || want=2
  check "params: timeout override '${bad%%$'\n'*}' -> exit $want" "$want" "$rc" '' "$VSO_BAD"
done
for z in 0 00; do
  rc=$(crp MIGRATE_ONLY=False MIGRATION_TARGET=latest "MIGRATION_COMMAND_TIMEOUT_OVERRIDE=$z"); check "params: timeout override $z without migrateOnly rejected (Security P3)" 2 "$rc" 'only allowed with migrateOnly'
done
rc=$(crp MIGRATE_ONLY=True MIGRATION_TARGET=latest MIGRATION_COMMAND_TIMEOUT_OVERRIDE=0); check "params: timeout 0 with migrateOnly ok (Day A W1)" 0 "$rc" 'command timeout=0s'
rc=$(crp MIGRATE_ONLY=True MIGRATION_DRY_RUN=True); check "params: migrateOnly + migrationDryRun rejected" 2 "$rc" "can't both be set"
rc=$(crp MIGRATE_ONLY=True MIGRATIONS_APPLIED_ACK=True); check "params: migrateOnly + migrationsApplied rejected" 2 "$rc" "can't both be set"
# releasePrechecksOnly (G7 read-only kit precheck): master only, dayA|dayB, no migrate/deploy flags.
crp_pre() { crp RELEASE_PRECHECKS_ONLY=True BUILD_SOURCEBRANCH=refs/heads/master RELEASE_PRECHECKS_PHASE=dayB "$@"; }
rc=$(crp_pre); check "params: releasePrechecksOnly dayB on master ok" 0 "$rc" 'releasePrechecksOnly=true, phase=dayB, branch=refs/heads/master'
rc=$(crp_pre RELEASE_PRECHECKS_PHASE=dayA); check "params: releasePrechecksOnly dayA on master ok" 0 "$rc" 'phase=dayA'
rc=$(crp_pre RELEASE_PRECHECKS_PHASE=dayA-post); check "params: releasePrechecksOnly dayA-post on master ok" 0 "$rc" 'phase=dayA-post, branch=refs/heads/master'
rc=$(crp_pre RELEASE_PRECHECKS_PHASE=dayA-post MIGRATE_ONLY=True); check "params: dayA-post with migrateOnly rejected" 2 "$rc" "releasePrechecksOnly and migrateOnly can't both be set"
rc=$(crp_pre RELEASE_PRECHECKS_PHASE=dayA-post MIGRATION_TARGET=20261024180000_AddAppDbRole); check "params: dayA-post with a migrationTarget rejected" 2 "$rc" 'cannot be combined with a migrationTarget'
rc=$(crp_pre RELEASE_PRECHECKS_PHASE=dayA-post MIGRATION_COMMAND_TIMEOUT_OVERRIDE=0); check "params: dayA-post with a timeout override rejected" 2 "$rc" 'cannot be combined with migrationCommandTimeout'
rc=$(crp_pre RELEASE_PRECHECKS_PHASE=dayA-post API_REVISION_ROLLOUT=on); check "params: dayA-post with an API rollout flag rejected" 2 "$rc" 'cannot be combined with an API rollout flag'
rc=$(crp_pre "RELEASE_PRECHECKS_PHASE=dayA-post "); check "params: 'dayA-post ' (trailing space) rejected" 2 "$rc" 'releasePrechecksPhase is invalid'
rc=$(crp RELEASE_PRECHECKS_ONLY=True RELEASE_PRECHECKS_PHASE=dayA-post BUILD_SOURCEBRANCH=refs/heads/dev); check "params: dayA-post on non-master rejected" 2 "$rc" 'only allowed on refs/heads/master'
rc=$(crp_pre RELEASE_PRECHECKS_PHASE=dayB-post); check "params: releasePrechecksOnly dayB-post on master ok" 0 "$rc" 'phase=dayB-post, branch=refs/heads/master'
rc=$(crp_pre RELEASE_PRECHECKS_PHASE=dayB-post MIGRATE_ONLY=True); check "params: dayB-post with migrateOnly rejected" 2 "$rc" "releasePrechecksOnly and migrateOnly can't both be set"
rc=$(crp_pre RELEASE_PRECHECKS_PHASE=dayB-post MIGRATION_TARGET=20261024180000_AddAppDbRole); check "params: dayB-post with a migrationTarget rejected" 2 "$rc" 'cannot be combined with a migrationTarget'
rc=$(crp_pre RELEASE_PRECHECKS_PHASE=dayB-post API_REVISION_ROLLOUT=on); check "params: dayB-post with an API rollout flag rejected" 2 "$rc" 'cannot be combined with an API rollout flag'
rc=$(crp_pre "RELEASE_PRECHECKS_PHASE=dayB-post "); check "params: 'dayB-post ' (trailing space) rejected" 2 "$rc" 'releasePrechecksPhase is invalid'
rc=$(crp_pre RELEASE_PRECHECKS_PHASE=dayC-w3t-verify); check "params: releasePrechecksOnly dayC-w3t-verify on master ok" 0 "$rc" 'phase=dayC-w3t-verify, branch=refs/heads/master'
rc=$(crp_pre RELEASE_PRECHECKS_PHASE=dayC-w3t-verify MIGRATE_ONLY=True); check "params: dayC-w3t-verify with migrateOnly rejected" 2 "$rc" "releasePrechecksOnly and migrateOnly can't both be set"
rc=$(crp_pre RELEASE_PRECHECKS_PHASE=dayC-w3t-verify MIGRATION_TARGET=20261024180000_AddAppDbRole); check "params: dayC-w3t-verify with a migrationTarget rejected" 2 "$rc" 'cannot be combined with a migrationTarget'
rc=$(crp_pre RELEASE_PRECHECKS_PHASE=dayC-w3t-verify API_REVISION_ROLLOUT=on); check "params: dayC-w3t-verify with an API rollout flag rejected" 2 "$rc" 'cannot be combined with an API rollout flag'
rc=$(crp_pre "RELEASE_PRECHECKS_PHASE=dayC-w3t-verify "); check "params: 'dayC-w3t-verify ' (trailing space) rejected" 2 "$rc" 'releasePrechecksPhase is invalid'
# PR-2 dayB-validate + validateStage (required, closed list, no usable default; refused elsewhere).
for st in dayB-preW3 dayB-postW3 dayC-run0; do
  rc=$(crp_pre RELEASE_PRECHECKS_PHASE=dayB-validate VALIDATE_STAGE=$st); check "params: dayB-validate $st on master ok" 0 "$rc" "phase=dayB-validate, validateStage=$st, branch=refs/heads/master"
done
rc=$(crp_pre RELEASE_PRECHECKS_PHASE=dayB-validate); check "params: dayB-validate without validateStage rejected" 2 "$rc" 'validateStage is missing or invalid'
for bad in notSet '' dayB-prew3 'dayB-preW3 ' dayC-run1; do
  rc=$(crp_pre RELEASE_PRECHECKS_PHASE=dayB-validate "VALIDATE_STAGE=$bad"); check "params: dayB-validate validateStage '$bad' rejected" 2 "$rc" 'validateStage is missing or invalid'
done
rc=$(crp_pre RELEASE_PRECHECKS_PHASE=dayB-validate VALIDATE_STAGE=dayB-preW3 MIGRATE_ONLY=True); check "params: dayB-validate with migrateOnly rejected" 2 "$rc" "releasePrechecksOnly and migrateOnly can't both be set"
rc=$(crp_pre RELEASE_PRECHECKS_PHASE=dayB-validate VALIDATE_STAGE=dayB-preW3 MIGRATION_TARGET=20261024180000_AddAppDbRole); check "params: dayB-validate with a migrationTarget rejected" 2 "$rc" 'cannot be combined with a migrationTarget'
rc=$(crp_pre RELEASE_PRECHECKS_PHASE=dayB-validate VALIDATE_STAGE=dayB-preW3 API_REVISION_ROLLOUT=on); check "params: dayB-validate with an API rollout flag rejected" 2 "$rc" 'cannot be combined with an API rollout flag'
rc=$(crp_pre RELEASE_PRECHECKS_PHASE=dayB-validate VALIDATE_STAGE=dayB-preW3 API_TRAFFIC_SHIFT=True); check "params: dayB-validate with apiTrafficShift rejected" 2 "$rc" 'cannot be combined with an API rollout flag'
rc=$(crp_pre "RELEASE_PRECHECKS_PHASE=dayB-validate "); check "params: 'dayB-validate ' (trailing space) rejected" 2 "$rc" 'releasePrechecksPhase is invalid'
for ph in dayA dayB dayA-post dayB-post dayC-w3t-verify; do
  rc=$(crp_pre RELEASE_PRECHECKS_PHASE=$ph VALIDATE_STAGE=dayB-preW3); check "params: validateStage refused with phase $ph" 2 "$rc" 'validateStage is only allowed with releasePrechecksPhase=dayB-validate'
  rc=$(crp_pre RELEASE_PRECHECKS_PHASE=$ph VALIDATE_STAGE=notSet); check "params: phase $ph with the notSet placeholder ok" 0 "$rc" "phase=$ph, branch"
done
rc=$(crp MIGRATE_ONLY=True VALIDATE_STAGE=dayB-preW3); check "params: validateStage refused on a migrateOnly run" 2 "$rc" 'validateStage is only allowed with releasePrechecksOnly'
rc=$(crp VALIDATE_STAGE=dayC-run0); check "params: validateStage refused on a deploy run" 2 "$rc" 'validateStage is only allowed with releasePrechecksOnly'
rc=$(crp VALIDATE_STAGE=notSet); check "params: deploy run with the notSet placeholder ok" 0 "$rc" 'Run parameters OK: migrateOnly=false'
rc=$(crp_pre RELEASE_PRECHECKS_PHASE=dayC); check "params: dayC is not a phase" 2 "$rc" 'releasePrechecksPhase is invalid: use dayA, dayB, dayA-post, dayB-post, dayC-w3t-verify or dayB-validate.'
rc=$(crp RELEASE_PRECHECKS_ONLY=True RELEASE_PRECHECKS_PHASE=dayB BUILD_SOURCEBRANCH=refs/heads/dev); check "params: releasePrechecksOnly on non-master rejected" 2 "$rc" 'only allowed on refs/heads/master'
rc=$(crp RELEASE_PRECHECKS_ONLY=True RELEASE_PRECHECKS_PHASE=dayB); check "params: releasePrechecksOnly without branch rejected" 2 "$rc" 'only allowed on refs/heads/master'
rc=$(crp_pre RELEASE_PRECHECKS_PHASE=dayC); check "params: invalid phase rejected" 2 "$rc" 'releasePrechecksPhase is invalid'
rc=$(crp_pre "RELEASE_PRECHECKS_PHASE=dayB$INJ"); check "params: phase injection rejected, not echoed" 2 "$rc" 'releasePrechecksPhase is invalid' "$VSO_BAD"
rc=$(crp_pre MIGRATE_ONLY=True); check "params: releasePrechecksOnly + migrateOnly rejected" 2 "$rc" "can't both be set"
rc=$(crp_pre MIGRATION_DRY_RUN=True); check "params: releasePrechecksOnly + migrationDryRun rejected" 2 "$rc" "can't both be set"
rc=$(crp_pre MIGRATIONS_APPLIED_ACK=True); check "params: releasePrechecksOnly + migrationsApplied rejected" 2 "$rc" "can't both be set"
rc=$(crp_pre MIGRATION_TARGET=20261024180000_AddAppDbRole); check "params: releasePrechecksOnly + migrationTarget rejected" 2 "$rc" 'cannot be combined with a migrationTarget'
rc=$(crp_pre MIGRATION_COMMAND_TIMEOUT_OVERRIDE=900); check "params: releasePrechecksOnly + migrationCommandTimeout rejected" 2 "$rc" 'cannot be combined with migrationCommandTimeout'
rc=$(crp_pre API_REVISION_ROLLOUT=labeled); check "params: releasePrechecksOnly + apiRevisionRollout rejected" 2 "$rc" 'cannot be combined with an API rollout flag'
rc=$(crp_pre API_TRAFFIC_SHIFT=True); check "params: releasePrechecksOnly + apiTrafficShift rejected" 2 "$rc" 'cannot be combined with an API rollout flag'
rc=$(crp_pre API_SECURITY_FIX=True); check "params: releasePrechecksOnly + apiSecurityFix rejected" 2 "$rc" 'cannot be combined with an API rollout flag'
rc=$(crp_pre API_PREV_BAKE_MINUTES=0); check "params: releasePrechecksOnly + apiPrevBakeMinutes rejected" 2 "$rc" 'cannot be combined with an API rollout flag'

echo "apply-migrations harness: $pass passed, $fail failed"
[ "$fail" = 0 ]
