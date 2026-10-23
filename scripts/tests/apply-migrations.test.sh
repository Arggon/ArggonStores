#!/usr/bin/env bash
# Hermetic tests for scripts/deploy/apply-migrations.sh and the #820 migrations gate in
# scripts/deploy/deploy-prod.sh. Fake `dotnet`, bundle, az, aspire, curl, npm and jq shims on
# PATH; no network, no database, no Azure. Needs only bash.
#   scripts/tests/apply-migrations.test.sh [repo-root]
# No `set -e`: every case runs, failures are listed, exit 1 if any failed.
set -uo pipefail
ROOT="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
fail=0; pass=0
SECRET='Host=prod.example;Database=stores;Username=u;Password=S3cr3tP4ss'

# Fake dotnet: records argv (with the password redacted to detect leaks separately),
# builds a fake bundle that records its own args/env and exits with $BUNDLE_EXIT.
mkdir -p "$T/bin"
cat > "$T/bin/dotnet" <<'SH'
#!/usr/bin/env bash
echo "dotnet $*" >> "$LOG"
echo "ENV_CONN=$ConnectionStrings__DefaultConnection" >> "$LOG"
case "$1 $2 $3" in
  "tool restore "*) exit 0 ;;
  "ef migrations list") echo "20260101_Init (Applied)"; echo "20261020_New"; exit "${LIST_EXIT:-0}" ;;
  "ef migrations bundle")
    [ "${BUILD_EXIT:-0}" = 0 ] || exit "$BUILD_EXIT"
    out=""; prev=""; for a in "$@"; do [ "$prev" = "-o" ] && out="$a"; prev="$a"; done
    printf '#!/usr/bin/env bash\necho "bundle $*" >> "$LOG"\nexit ${BUNDLE_EXIT:-0}\n' > "$out"; chmod +x "$out"; exit 0 ;;
esac
exit 0
SH
for t in az curl npm swa; do printf '#!/usr/bin/env bash\necho "%s $*" >> "$LOG"\necho x\n' "$t" > "$T/bin/$t"; done
# aspire = the point of no return: record and stop the script there.
printf '#!/usr/bin/env bash\necho "ASPIRE_DEPLOY" >> "$LOG"\nexit 42\n' > "$T/bin/aspire"
chmod +x "$T/bin/"*

check() { # name expected-exit actual-exit [grep-must] [grep-must-not]
  local ok=1
  [ "$2" = "$3" ] || ok=0
  [ -z "${4:-}" ] || grep -qE -- "$4" "$T/out" || ok=0
  [ -z "${5:-}" ] || ! grep -qE -- "$5" "$T/out" || ok=0
  if [ $ok = 1 ]; then pass=$((pass+1)); echo "ok   $1"; else fail=$((fail+1)); echo "FAIL $1 (exit $3, want $2)"; sed 's/^/     /' "$T/out"; fi
}
am() { (cd "$ROOT" && env -i PATH="$T/bin:/usr/bin:/bin" LOG="$T/log" EF_BUNDLE_DIR="$T" "$@" scripts/deploy/apply-migrations.sh "${MODE}") >"$T/stdout" 2>&1; echo $?; }
run_am() { : > "$T/log"; local name="$1" want="$2"; shift 2; local rc; rc="$(am "$@")"; cat "$T/stdout" "$T/log" > "$T/out"; check "$name" "$want" "$rc" "${MUST:-}" "${MUSTNOT:-}"; MUST=""; MUSTNOT=""; }

MODE=apply MUST='^bundle ' run_am "apply: success" 0 PROD_DB_CONNECTION_STRING="$SECRET"
MODE=apply MUST='ENV_CONN=.*Command Timeout=0$' run_am "apply: ConnectionStrings__DefaultConnection exported" 0 PROD_DB_CONNECTION_STRING="$SECRET"
MODE=apply MUST='Timeout=0' MUSTNOT='Timeout=30' run_am "apply: existing Command Timeout overridden" 0 PROD_DB_CONNECTION_STRING="$SECRET;Command Timeout=30"
MODE=apply MUST='-r linux-x64' run_am "apply: self-contained linux-x64 bundle" 0 PROD_DB_CONNECTION_STRING="$SECRET"
MODE=apply MUST='bundle failed; deploy stopped' run_am "apply: bundle failure exits 1" 1 PROD_DB_CONNECTION_STRING="$SECRET" BUNDLE_EXIT=1
MODE=apply MUSTNOT='^bundle' run_am "apply: bundle build failure exits non-zero, nothing applied" 7 PROD_DB_CONNECTION_STRING="$SECRET" BUILD_EXIT=7
MODE=apply MUSTNOT='dotnet' run_am "apply: unset connection exits 3" 3
MODE=apply MUSTNOT='dotnet' run_am "apply: ADO literal \$(VAR) treated as unset" 3 'PROD_DB_CONNECTION_STRING=$(PROD_DB_CONNECTION_STRING)'
MODE=apply MUST='task.setsecret' run_am "apply: masked under ADO" 0 PROD_DB_CONNECTION_STRING="$SECRET" TF_BUILD=True
MODE=list MUST='migrations list' MUSTNOT='bundle' run_am "list: read-only, no bundle built or run" 0 PROD_DB_CONNECTION_STRING="$SECRET"
MODE=bogus run_am "usage error exits 2" 2
# Leak check: the password must never reach stdout/stderr (only the fake's own argv log).
MODE=apply run_am "apply: password not printed by the script" 0 PROD_DB_CONNECTION_STRING="$SECRET"
if grep -q S3cr3tP4ss "$T/stdout"; then fail=$((fail+1)); echo "FAIL password printed"; else pass=$((pass+1)); echo "ok   password absent from script output"; fi

# #821 review: the secret must never be in any fake tool's argv (ps and /proc/*/cmdline).
# ENV_CONN lines are the fake's own env dump, not argv, so they are excluded.
argv_clean() { # name mode extra-env...
  local name="$1"; MODE="$2"; shift 2; : > "$T/log"; am PROD_DB_CONNECTION_STRING="$SECRET" "$@" >/dev/null
  if grep -v '^ENV_CONN=' "$T/log" | grep -q S3cr3tP4ss; then fail=$((fail+1)); echo "FAIL $name: secret in argv"; grep -v '^ENV_CONN=' "$T/log" | sed 's/S3cr3tP4ss/<SECRET>/; s/^/     /'
  elif ! grep -q "${ARGV_EXPECT}" "$T/log"; then fail=$((fail+1)); echo "FAIL $name: expected call not made"
  else pass=$((pass+1)); echo "ok   $name"; fi
}
ARGV_EXPECT='ef migrations list' argv_clean "argv: list path has no secret" list
ARGV_EXPECT='ef migrations bundle' argv_clean "argv: build path has no secret" apply
ARGV_EXPECT='^bundle ' argv_clean "argv: run path has no secret" apply
EF_BUNDLE_DIR= ; : > "$T/log"; (cd "$ROOT" && env -i PATH="$T/bin:/usr/bin:/bin" LOG="$T/log" TMPDIR="$T/tmp" PROD_DB_CONNECTION_STRING="$SECRET" bash -c 'mkdir -p "$TMPDIR"; scripts/deploy/apply-migrations.sh apply' >/dev/null 2>&1)
if [ -z "$(ls -A "$T/tmp")" ]; then pass=$((pass+1)); echo "ok   apply: mktemp bundle dir removed on exit"; else fail=$((fail+1)); echo "FAIL bundle dir left behind"; fi
# setsecret must also cover the rewritten string (existing Command Timeout replaced).
MODE=apply run_am "apply: setsecret for raw value" 0 PROD_DB_CONNECTION_STRING="$SECRET;Command Timeout=30" TF_BUILD=True
if grep -qF "##vso[task.setsecret]$SECRET;Command Timeout=0" "$T/stdout"; then pass=$((pass+1)); echo "ok   apply: setsecret for rewritten value"; else fail=$((fail+1)); echo "FAIL rewritten value not masked"; fi

# deploy-prod.sh gate (#734 + #820). aspire exits 42, so 42 = reached `aspire deploy`.
dp() { : > "$T/log"; (cd "$ROOT" && env -i PATH="$T/bin:/usr/bin:/bin" LOG="$T/log" EF_BUNDLE_DIR="$T" \
  AZURE_RESOURCE_GROUP=rg AZURE_SUBSCRIPTION_ID=s AZURE_LOCATION=l MERCADOPAGO_REDIRECT_URI=https://x/api/stores/settings/mercadopago/oauth/callback \
  JWT_SECRET=j MERCADOPAGO_CLIENT_ID=a MERCADOPAGO_CLIENT_SECRET=b MERCADOPAGO_PLATFORM_ACCESS_TOKEN=c MERCADOPAGO_WEBHOOK_SECRET=d ADMIN_USERNAME=e ADMIN_PASSWORD=f ADMIN_ROLE=g \
  "$@" bash scripts/deploy/deploy-prod.sh) >"$T/stdout" 2>&1; local rc=$?; cat "$T/stdout" "$T/log" > "$T/out"; echo $rc; }
# jq is required by the script's tool check; use a shim if the host lacks it.
command -v jq >/dev/null || { printf '#!/usr/bin/env bash\ncat\n' > "$T/bin/jq"; chmod +x "$T/bin/jq"; }
rc=$(dp PROD_DB_CONNECTION_STRING="$SECRET" MIGRATIONS_APPLIED=no); check "deploy: bundle ok -> gate passes on its own, aspire reached" 42 "$rc" 'EF migrations applied' 'MIGRATIONS_APPLIED is not'
rc=$(dp PROD_DB_CONNECTION_STRING="$SECRET" MIGRATIONS_APPLIED=no TF_BUILD=True); check "deploy: output variable set for later steps" 42 "$rc" 'setvariable variable=MIGRATIONS_APPLIED;isOutput=true\]yes'
rc=$(dp PROD_DB_CONNECTION_STRING="$SECRET" BUNDLE_EXIT=1 MIGRATIONS_APPLIED=yes); check "deploy: bundle fails -> stops before aspire, even with manual ack" 1 "$rc" '' 'ASPIRE_DEPLOY'
rc=$(dp MIGRATIONS_APPLIED=no); check "deploy: no connection + no ack -> gate fails" 1 "$rc" 'MIGRATIONS_APPLIED is not' 'ASPIRE_DEPLOY'
rc=$(dp 'MIGRATIONS_APPLIED=$(MIGRATIONS_APPLIED)'); check "deploy: ADO literal ack -> gate fails" 1 "$rc" 'MIGRATIONS_APPLIED is not'
rc=$(dp MIGRATIONS_APPLIED=yes); check "deploy: no connection + manual ack (runtime parameter) -> aspire reached" 42 "$rc" 'manual MIGRATIONS_APPLIED ack' 'bundle'
rc=$(dp DRY_RUN=1 PROD_DB_CONNECTION_STRING="$SECRET"); check "deploy: DRY_RUN lists only, never builds/applies a bundle" 0 "$rc" 'migrations list' 'migrations bundle|^bundle|ASPIRE_DEPLOY'
rc=$(dp DRY_RUN=1); check "deploy: DRY_RUN without connection is fine" 0 "$rc" 'DRY RUN OK' 'ASPIRE_DEPLOY'
grep -q S3cr3tP4ss "$T/stdout" && { fail=$((fail+1)); echo "FAIL deploy printed password"; }

echo "apply-migrations harness: $pass passed, $fail failed"
[ "$fail" = 0 ]
