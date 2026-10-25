#!/usr/bin/env bash
# Hermetic tests for scripts/deploy/apply-migrations.sh and the #820 migrations gate in
# scripts/deploy/deploy-prod.sh. Fake `az`, `dotnet`, bundle, aspire, curl, npm and swa shims
# on PATH; no network, no database, no Azure. Needs bash, base64 and jq.
#   scripts/tests/apply-migrations.test.sh [repo-root]
# No `set -e`: every case runs, failures are listed, exit 1 if any failed.
set -uo pipefail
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
  "containerapp revision list"*) echo "\${AZ_TOP_REV-}"; exit 0 ;;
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
  "ef migrations list") echo "20260101_Init (Applied)"; echo "20261020_New"; [ -z "${LIST_OUT:-}" ] || echo "$LIST_OUT" >&2; exit "${LIST_EXIT:-0}" ;;
  "ef migrations bundle")
    [ "${BUILD_EXIT:-0}" = 0 ] || exit "$BUILD_EXIT"
    out=""; prev=""; for a in "$@"; do [ "$prev" = "-o" ] && out="$a"; prev="$a"; done
    printf '#!/usr/bin/env bash\necho "bundle $*" >> "$LOG"\necho "ENV_CONN[bundle]=$ConnectionStrings__DefaultConnection" >> "$LOG"\n[ -z "${BUNDLE_OUT:-}" ] || echo "$BUNDLE_OUT"\nexit ${BUNDLE_EXIT:-0}\n' > "$out"; chmod +x "$out"; exit 0 ;;
esac
exit 0
SH
for t in curl npm swa; do printf '#!/usr/bin/env bash\necho "%s $*" >> "$LOG"\necho x\n' "$t" > "$T/bin/$t"; done
printf '#!/usr/bin/env bash\necho "ASPIRE_DEPLOY" >> "$LOG"\nenv | grep -E "^Parameters__" | sed "s/^/ASPIRE_ENV /" >> "$LOG"\nexit 42\n' > "$T/bin/aspire"   # point of no return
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

HOSTRE='Host=postgres-zte5gyclyjcfe\.postgres\.database\.azure\.com;Port=5432;Database=stores;Username=arggonstores-prod-deploy;Password='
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
no_leak "list"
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
MODE=apply MUST='^   #~#vso\[task\.setvariable' case_am "apply: leading whitespace before ##vso[ neutralized" 0 "BUNDLE_OUT=$BOUT3"; NOVSO "apply: leading whitespace"
# list (DRY_RUN) output goes through the same filter, stderr included, and keeps its exit code.
LOUT=$'##VSO[task.setvariable variable=MIGRATIONS_APPLIED]yes\n##vso[task.setvariable variable=X]1\n##[error]fake'
MODE=list MUST='^#~#VSO\[task\.setvariable' MUSTNOT='##\[error\]fake' case_am "list: injection in output neutralized (success)" 0 "LIST_OUT=$LOUT"; NOVSO "list: success"
MODE=list MUST='EF migrations list failed' MUSTNOT='##\[error\]fake' case_am "list: failure exit preserved through the filter" 1 LIST_EXIT=3 "LIST_OUT=$LOUT"; NOVSO "list: failure"
# EF exits 0 without a DB connection and says "Pending status not shown": list must fail (#945).
MODE=list MUST='could not read the database' case_am "list: 'Pending status not shown' fails closed" 1 "LIST_OUT=Unable to connect to database: connection refused. Pending status not shown."
MODE=list MUST='could not read the database' case_am "list: connection failure text fails closed" 1 "LIST_OUT=An error occurred while accessing the database. Continuing without the information provided by the database."
# Empty timeouts (ADO passes unset variables as "") mean the defaults, not exit 2.
MODE=apply MUST='lock_timeout=5s, command timeout 900s' MUSTNOT='is invalid' case_am "apply: empty MIGRATION_LOCK_TIMEOUT uses 5s" 0 MIGRATION_LOCK_TIMEOUT=
MODE=apply MUST='Command Timeout=900;' MUSTNOT='is invalid' case_am "apply: empty MIGRATION_COMMAND_TIMEOUT uses 900" 0 MIGRATION_COMMAND_TIMEOUT=
MODE=list MUSTNOT='is invalid' case_am "list: both timeouts empty use the defaults" 0 MIGRATION_LOCK_TIMEOUT= MIGRATION_COMMAND_TIMEOUT=
# ADO matches ##vso[ case-insensitively: mixed-case variants must be neutralized too (case kept).
for V in VSO Vso vSo; do
  BOUT2="42P07: boom
##${V}[task.setvariable variable=MIGRATIONS_APPLIED]yes"
  for X in 1 0; do
    MODE=apply MUST="^#~#${V}\[task\.setvariable" case_am "apply: ##${V}[ in bundle output neutralized (exit $X)" "$X" "BUNDLE_EXIT=$X" "BUNDLE_OUT=$BOUT2"
    NOVSO "apply: ##${V}[ (exit $X)"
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

# deploy-prod.sh gate (#734 + #820). aspire exits 42, so 42 = reached `aspire deploy`.
dp() { : > "$T/log"; (cd "$ROOT" && env -i PATH="$T/bin:/usr/bin:/bin" LOG="$T/log" EF_BUNDLE_DIR="$T" \
  AZURE_RESOURCE_GROUP=rg AZURE_SUBSCRIPTION_ID=s AZURE_LOCATION=l MERCADOPAGO_REDIRECT_URI=https://x/api/stores/settings/mercadopago/oauth/callback \
  JWT_SECRET=j MERCADOPAGO_CLIENT_ID=a MERCADOPAGO_CLIENT_SECRET=b MERCADOPAGO_PLATFORM_ACCESS_TOKEN=c MERCADOPAGO_WEBHOOK_SECRET=d ADMIN_USERNAME=e ADMIN_PASSWORD=f ADMIN_ROLE=g \
  "$@" bash scripts/deploy/deploy-prod.sh) >"$T/stdout" 2>&1; local rc=$?; cat "$T/stdout" "$T/log" > "$T/out"; echo $rc; }
rc=$(dp MIGRATIONS_APPLIED=no); check "deploy: bundle ok -> gate passes on its own, aspire reached" 42 "$rc" 'EF migrations applied' 'MIGRATIONS_APPLIED is not'
no_leak "deploy"
rc=$(dp 'MIGRATIONS_APPLIED=$(MIGRATIONS_APPLIED)'); check "deploy: ADO literal ack -> auto path, aspire reached" 42 "$rc" 'EF migrations applied'
rc=$(dp MIGRATIONS_APPLIED=no TF_BUILD=True); check "deploy: output variable set for later steps" 42 "$rc" 'setvariable variable=MIGRATIONS_APPLIED;isOutput=true\]yes'
rc=$(dp MIGRATIONS_APPLIED=no BUNDLE_EXIT=1); check "deploy: bundle fails -> stops before aspire" 1 "$rc" '' 'ASPIRE_DEPLOY'
rc=$(dp MIGRATIONS_APPLIED=no AZ_TOKEN_EXIT=1); check "deploy: token fails -> stops before aspire" 3 "$rc" 'Could not get an Entra token' 'ASPIRE_DEPLOY|^bundle '
rc=$(dp MIGRATIONS_APPLIED=no ADMIN_NAME=None); check "deploy: not an Entra admin -> stops before aspire" 3 "$rc" 'not a Microsoft Entra admin' 'ASPIRE_DEPLOY'
rc=$(dp MIGRATIONS_APPLIED=yes); check "deploy: manual ack (runtime parameter) skips the bundle, aspire reached" 42 "$rc" 'manual MIGRATIONS_APPLIED=yes ack' 'get-access-token|^bundle '
rc=$(dp MIGRATIONS_APPLIED=YES BUNDLE_EXIT=1); check "deploy: only lowercase yes skips (YES runs the bundle)" 1 "$rc" '' 'ASPIRE_DEPLOY'
rc=$(dp DRY_RUN=1); check "deploy: DRY_RUN lists only, never builds/applies a bundle" 0 "$rc" 'migrations list' 'migrations bundle|^bundle|ASPIRE_DEPLOY'
no_leak "DRY_RUN"
rc=$(dp DRY_RUN=1 AZ_TOKEN_EXIT=1); check "deploy: DRY_RUN fails when the token can't be fetched" 3 "$rc" 'Could not get an Entra token' 'ASPIRE_DEPLOY'

# PR-B opt-in (#945): same params as a normal deploy, plus the pin only when opted in.
rc=$(dp MIGRATIONS_APPLIED=yes); check "deploy: normal deploy has no api-prev-revision, automigrate false" 42 "$rc" '^ASPIRE_ENV Parameters__db_automigrate=false$' '^ASPIRE_ENV Parameters__api[-_]prev[-_]revision='
rc=$(dp MIGRATIONS_APPLIED=yes); check "deploy: normal deploy keeps forwarded-headers" 42 "$rc" '^ASPIRE_ENV Parameters__forwarded-headers-known-networks=10.0.0.0/8$'
rc=$(dp MIGRATIONS_APPLIED=yes PRB_PREV_REVISION=api--old AZ_TOP_REV=api--old); check "deploy: PRB opt-in adds the pin" 42 "$rc" '^ASPIRE_ENV Parameters__api-prev-revision=api--old$'
rc=$(dp MIGRATIONS_APPLIED=yes PRB_PREV_REVISION=api--old AZ_TOP_REV=api--old); check "deploy: PRB opt-in keeps forwarded-headers" 42 "$rc" '^ASPIRE_ENV Parameters__forwarded-headers-known-networks=10.0.0.0/8$'
rc=$(dp MIGRATIONS_APPLIED=yes PRB_PREV_REVISION=api--old AZ_TOP_REV=api--old); check "deploy: PRB opt-in passes seeddata false" 42 "$rc" '^ASPIRE_ENV Parameters__db_seeddata=false$'
rc=$(dp MIGRATIONS_APPLIED=yes PRB_PREV_REVISION=api--old AZ_TOP_REV=api--old Parameters__db_automigrate=true); check "deploy: PRB opt-in still forces db_automigrate=false" 42 "$rc" '^ASPIRE_ENV Parameters__db_automigrate=false$' '^ASPIRE_ENV Parameters__db_automigrate=true'
rc=$(dp MIGRATIONS_APPLIED=yes TAXES_ENABLED=False PRB_PREV_REVISION=api--old AZ_TOP_REV=api--old); check "deploy: PRB opt-in keeps the taxes kill-switch" 42 "$rc" '^ASPIRE_ENV Parameters__taxes-enabled=false$'
rc=$(dp MIGRATIONS_APPLIED=yes PRB_PREV_REVISION=api--old AZ_TOP_REV=api--new); check "deploy: PRB opt-in aborts when OLD_REV isn't at 100%" 1 "$rc" 'not the revision at 100% traffic' 'ASPIRE_DEPLOY'
rc=$(dp MIGRATIONS_APPLIED=yes PRB_PREV_REVISION=api--old); check "deploy: PRB opt-in aborts when no revision is at 100%" 1 "$rc" 'not the revision at 100% traffic' 'ASPIRE_DEPLOY'
rc=$(dp MIGRATIONS_APPLIED=yes 'Parameters__api-prev-revision=api--stray' Parameters__api_prev_revision=api--stray); check "deploy: stray api-prev-revision warned and stripped" 42 "$rc" 'WARNING: Parameters__api-prev-revision' '^ASPIRE_ENV Parameters__api[-_]prev[-_]revision='

echo "apply-migrations harness: $pass passed, $fail failed"
[ "$fail" = 0 ]
