#!/usr/bin/env bash
set -uo pipefail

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
WRAPPER="$ROOT/scripts/deploy/deploy-local.sh"
[ -r "$WRAPPER" ] || { echo "missing $WRAPPER" >&2; exit 1; }

T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
REPO="$T/repo"
mkdir -p "$REPO/scripts/deploy" "$T/bin"
pass=0; fail=0
ok() { echo "ok   $1"; pass=$((pass + 1)); }
ko() { echo "FAIL $1"; fail=$((fail + 1)); sed 's/^/     /' "$T/out" 2>/dev/null || true; }
assert() { if "$@"; then ok "$*"; else ko "$*"; fi; }
has() { grep -qF -- "$1" "$T/out"; }
has_re() { grep -qE -- "$1" "$T/out"; }

cat > "$REPO/scripts/deploy/gate.sh" <<'SH'
#!/usr/bin/env bash
name="$(basename "$0" .sh)"
printf 'gate:%s %s\n' "$name" "$*" >> "$LOG"
printf 'ENV DRY_RUN=%s AZURE_RESOURCE_GROUP=%s PG_SERVER=%s PG_DATABASE=%s POSTGRES_EXISTING_SERVER=%s MIGRATIONS_APPLIED=%s API_REVISION_ROLLOUT=%s API_TRAFFIC_SHIFT=%s API_PREV_BAKE_MINUTES=%s API_SECURITY_FIX=%s RELEASE_PRECHECKS_PHASE=%s PGSSLMODE=%s PGSSLROOTCERT=%s SQL_FILE=%s EXPECTED_PENDING=%s EXPECTED_LAST_APPLIED=%s TF_BUILD=%s GITHUB_ACTIONS=%s CI=%s VALIDATE_STAGE=%s RELEASE_PRECHECKS_ONLY=%s MIGRATE_ONLY=%s API_IMAGE_TAG=%s BUILD_SOURCEVERSION=%s BUILD_SOURCEBRANCH=%s DATAPROTECTION_BLOB_URI=%s\n' \
  "${DRY_RUN-<unset>}" "${AZURE_RESOURCE_GROUP-<unset>}" "${PG_SERVER-<unset>}" "${PG_DATABASE-<unset>}" "${POSTGRES_EXISTING_SERVER-<unset>}" \
  "${MIGRATIONS_APPLIED-<unset>}" "${API_REVISION_ROLLOUT-<unset>}" "${API_TRAFFIC_SHIFT-<unset>}" "${API_PREV_BAKE_MINUTES-<unset>}" "${API_SECURITY_FIX-<unset>}" \
  "${RELEASE_PRECHECKS_PHASE-<unset>}" "${PGSSLMODE-<unset>}" "${PGSSLROOTCERT-<unset>}" "${SQL_FILE-<unset>}" "${EXPECTED_PENDING-<unset>}" "${EXPECTED_LAST_APPLIED-<unset>}" "${TF_BUILD-<unset>}" \
  "${GITHUB_ACTIONS-<unset>}" "${CI-<unset>}" "${VALIDATE_STAGE-<unset>}" "${RELEASE_PRECHECKS_ONLY-<unset>}" "${MIGRATE_ONLY-<unset>}" "${API_IMAGE_TAG-<unset>}" "${BUILD_SOURCEVERSION-<unset>}" "${BUILD_SOURCEBRANCH-<unset>}" "${DATAPROTECTION_BLOB_URI-<unset>}" >> "$LOG"
[ "${FAIL_GATE:-}" = "$name" ] && exit 9
if [ "$name" = deploy-prod ]; then
  if [ "$DRY_RUN" = 1 ]; then printf 'DRYRUN_STOP\n' >> "$LOG"; else printf 'MUTATION aspire deploy\n' >> "$LOG"; fi
fi
exit 0
SH
chmod +x "$REPO/scripts/deploy/gate.sh"
for gate in check-run-commit check-run-parameters run-release-prechecks check-prb-app-role apply-migrations check-table-owners deploy-prod; do
  ln -s gate.sh "$REPO/scripts/deploy/$gate.sh"
done

cat > "$T/bin/flock" <<'SH'
#!/usr/bin/env bash
printf 'flock %s\n' "$*" >> "$LOG"
[ "${FLOCK_BUSY:-0}" = 1 ] && exit 1
exit 0
SH
chmod +x "$T/bin/flock"

git -C "$REPO" init -q -b master
git -C "$REPO" config user.email harness@example.invalid
git -C "$REPO" config user.name harness
printf 'one\n' > "$REPO/tracked.txt"
git -C "$REPO" add tracked.txt scripts/deploy
git -C "$REPO" commit -q -m init
git -C "$REPO" update-ref refs/remotes/origin/master HEAD

ENVFILE="$T/prod.env"
cat > "$ENVFILE" <<'EOF'
AZURE_SUBSCRIPTION_ID=11111111-1111-1111-1111-111111111111
AZURE_LOCATION=brazilsouth
JWT_SECRET=HARNESS_SECRET_MARK
MERCADOPAGO_CLIENT_ID=harness-client
MERCADOPAGO_CLIENT_SECRET=HARNESS_MP_SECRET
MERCADOPAGO_PLATFORM_ACCESS_TOKEN=HARNESS_MP_TOKEN
MERCADOPAGO_WEBHOOK_SECRET=HARNESS_WEBHOOK
ADMIN_USERNAME=admin
ADMIN_PASSWORD=HARNESS_ADMIN_PASSWORD
ADMIN_ROLE=Admin
EXPECTED_PENDING=20261125000000_AddHarnessMigration
EXPECTED_LAST_APPLIED=20261124000000_PreviousHarnessMigration
API_IMAGE_TAG=sha-1111111111111111111111111111111111111111
DATAPROTECTION_BLOB_URI=https://stkeys.blob.core.windows.net/dataprotection-keys
EOF
chmod 600 "$ENVFILE"

run_case() {
  local dry="$1"; shift
  local args=("$WRAPPER" --env-file "$ENVFILE")
  [ "$dry" = 1 ] && args+=(--dry-run)
  : > "$T/log"
  ( cd "$T" && env -i PATH="$T/bin:/usr/bin:/bin" LOG="$T/log" ARGGON_DEPLOY_ROOT="$REPO" "$@" bash "${args[@]}" ) > "$T/stdout" 2>&1
  local rc=$?
  cat "$T/stdout" "$T/log" > "$T/out"
  echo "$rc"
}

run_flags() {
  local flags="$1"; shift
  local args=("$WRAPPER" --env-file "$ENVFILE" $flags)
  : > "$T/log"
  ( cd "$T" && env -i PATH="$T/bin:/usr/bin:/bin" LOG="$T/log" ARGGON_DEPLOY_ROOT="$REPO" "$@" bash "${args[@]}" ) > "$T/stdout" 2>&1
  local rc=$?
  cat "$T/stdout" "$T/log" > "$T/out"
  echo "$rc"
}

check_flags() {
  local label="$1" want="$2" flags="$3"; shift 3
  local rc
  rc="$(run_flags "$flags" "$@")"
  if [ "$rc" = "$want" ]; then ok "$label (exit $rc)"; else ko "$label (exit $rc, want $want)"; fi
}

check() {
  local label="$1" want="$2"; shift 2
  local rc
  rc="$(run_case "$@")"
  if [ "$rc" = "$want" ]; then ok "$label (exit $rc)"; else ko "$label (exit $rc, want $want)"; fi
}

check "dry-run rehearses every gate" 0 1
order="$(grep '^gate:' "$T/log" | cut -d' ' -f1 | tr '\n' ' ')"
[ "$order" = 'gate:check-run-commit gate:check-run-parameters gate:run-release-prechecks gate:check-prb-app-role gate:apply-migrations gate:check-table-owners gate:deploy-prod ' ] \
  && ok "gate order matches the ADO deploy stage" || ko "gate order: $order"
flock_line="$(grep -n '^flock ' "$T/log" | head -n 1 | cut -d: -f1)"
gate_line="$(grep -n '^gate:' "$T/log" | head -n 1 | cut -d: -f1)"
[ -n "$flock_line" ] && [ -n "$gate_line" ] && [ "$flock_line" -lt "$gate_line" ] \
  && ok "flock lock is acquired before any gate" || ko "flock must precede gates"
assert has 'flock -n 9'
assert has 'DRY_RUN=1'
assert has 'DRYRUN_STOP'
if has 'MUTATION'; then ko "dry-run made a mutating Azure call"; else ok "dry-run stops before any mutating Azure call"; fi
assert has 'PG_SERVER=postgres-cl-arggonstores'
assert has 'POSTGRES_EXISTING_SERVER=postgres-cl-arggonstores'
assert has 'AZURE_RESOURCE_GROUP=ArggonStoresProd'
assert has 'PG_DATABASE=stores'
assert has 'MIGRATIONS_APPLIED=no'
assert has 'API_REVISION_ROLLOUT=off API_TRAFFIC_SHIFT=false API_PREV_BAKE_MINUTES=10 API_SECURITY_FIX=false'
assert has 'RELEASE_PRECHECKS_PHASE=dayB PGSSLMODE=verify-full PGSSLROOTCERT=system'
assert has 'EXPECTED_PENDING=20261125000000_AddHarnessMigration'
assert has 'TF_BUILD=<unset>'
assert has 'BUILD_SOURCEBRANCH=refs/heads/master'
assert has 'DATAPROTECTION_BLOB_URI=https://stkeys.blob.core.windows.net/dataprotection-keys'
assert has 'SQL_FILE=scripts/db/release-prechecks.sql'
if has_re 'HARNESS_SECRET_MARK|HARNESS_MP_SECRET|HARNESS_MP_TOKEN|HARNESS_WEBHOOK|HARNESS_ADMIN_PASSWORD'; then ko "env-file secrets leaked into output"; else ok "env-file secrets never printed"; fi

check "real deploy hands off to deploy-prod.sh" 0 0
assert has 'DRY_RUN=0'
assert has 'MUTATION aspire deploy'
if has 'DRYRUN_STOP'; then ko "real run took the dry-run path"; else ok "real run did not take the dry-run path"; fi

cp "$ENVFILE" "$T/rollout.env"
printf 'API_REVISION_ROLLOUT=labeled\nAPI_TRAFFIC_SHIFT=true\nAPI_PREV_BAKE_MINUTES=15\nAPI_SECURITY_FIX=true\n' >> "$T/rollout.env"
ENVFILE="$T/rollout.env"
check "rollout settings are forwarded unchanged" 0 0
assert has 'API_REVISION_ROLLOUT=labeled API_TRAFFIC_SHIFT=true API_PREV_BAKE_MINUTES=15 API_SECURITY_FIX=true'
ENVFILE="$T/prod.env"

chmod 644 "$ENVFILE"
check "world-readable env file is refused" 1 0
assert has 'group/world-accessible'
[ -z "$(grep '^gate:' "$T/log" || true)" ] && ok "no gates ran with a loose env file" || ko "gates ran with a loose env file"
chmod 600 "$ENVFILE"
chmod 640 "$ENVFILE"
check "group-readable env file is refused" 1 0
assert has 'group/world-accessible'
chmod 600 "$ENVFILE"

ln -s "$ENVFILE" "$T/link.env"
ENVFILE="$T/link.env"
check "symlinked env file is refused" 1 0
assert has 'non-symlink'
ENVFILE="$T/prod.env"

git -C "$REPO" checkout -q -b wrong-branch
check "wrong branch is refused" 1 0
assert has 'master branch'
[ -z "$(grep '^gate:' "$T/log" || true)" ] && ok "no gates ran on the wrong branch" || ko "gates ran on the wrong branch"
git -C "$REPO" checkout -q master

printf 'dirty\n' >> "$REPO/tracked.txt"
check "dirty tree is refused" 1 0
assert has 'working tree must be clean'
git -C "$REPO" checkout -q -- tracked.txt

git -C "$REPO" commit -q --allow-empty -m ahead
check "HEAD diverged from origin/master is refused" 1 0
assert has 'is not origin/master'
git -C "$REPO" reset --hard -q origin/master

check "lock contention stops before the gates" 1 0 FLOCK_BUSY=1
assert has 'another deploy holds'
[ -z "$(grep '^gate:' "$T/log" || true)" ] && ok "no gates ran while the lock was held" || ko "gates ran while the lock was held"

check "a failing gate stops the deploy" 9 0 FAIL_GATE=apply-migrations
assert has 'gate:apply-migrations list'
if has 'gate:deploy-prod'; then ko "deploy-prod ran after a failing gate"; else ok "deploy-prod never ran after a failing gate"; fi
if has 'MUTATION'; then ko "a failing gate still mutated Azure"; else ok "a failing gate mutated nothing"; fi

sed 's/^API_IMAGE_TAG=.*/API_IMAGE_TAG=/' "$ENVFILE" > "$T/empty-tag.env"
chmod 600 "$T/empty-tag.env"
ENVFILE="$T/empty-tag.env"
check "an empty API_IMAGE_TAG in the env file is refused" 1 0
assert has 'API_IMAGE_TAG is missing'
ENVFILE="$T/prod.env"
grep -v '^API_IMAGE_TAG=' "$ENVFILE" > "$T/no-tag.env"
chmod 600 "$T/no-tag.env"
ENVFILE="$T/no-tag.env"
check "a missing API_IMAGE_TAG in the env file is refused" 1 0
assert has 'API_IMAGE_TAG is missing'
ENVFILE="$T/prod.env"
grep -v '^DATAPROTECTION_BLOB_URI=' "$ENVFILE" > "$T/no-keystore.env"
chmod 600 "$T/no-keystore.env"
ENVFILE="$T/no-keystore.env"
check "a missing DATAPROTECTION_BLOB_URI in the env file is refused" 1 0
assert has 'DATAPROTECTION_BLOB_URI is missing'
ENVFILE="$T/prod.env"

check_flags "--prechecks-only stops after the release prechecks" 0 "--dry-run --prechecks-only"
assert has 'gate:run-release-prechecks'
assert has 'RELEASE_PRECHECKS_ONLY=true'
if has 'gate:check-prb-app-role'; then ko "prechecks-only ran past the prechecks"; else ok "prechecks-only ran no gate after the prechecks"; fi
if has 'MUTATION'; then ko "prechecks-only mutated something"; else ok "prechecks-only mutated nothing"; fi

check_flags "an unknown prechecks phase is refused" 1 "--dry-run --prechecks-only --prechecks-phase dayZ"
assert has '--prechecks-phase must be'
check_flags "an unknown validate stage is refused" 1 "--dry-run --prechecks-only --prechecks-phase dayB-validate --validate-stage dayZ"
assert has '--validate-stage must be'
check_flags "prechecks-only and migrate-only together are refused" 1 "--migrate-only --prechecks-only"
assert has 'mutually exclusive'
check_flags "dayB-validate with a validate stage reaches the parameter gate" 0 "--dry-run --prechecks-only --prechecks-phase dayB-validate --validate-stage dayC-run0"
assert has 'VALIDATE_STAGE=dayC-run0'

check_flags "--migrate-only reaches deploy-prod.sh with MIGRATE_ONLY=true" 0 "--migrate-only"
assert has 'MIGRATE_ONLY=true'
assert has 'RELEASE_PRECHECKS_ONLY=false'
assert has 'gate:deploy-prod'
if grep -qE 'apply-migrations\.sh apply' "$WRAPPER"; then ko "the wrapper applies migrations itself"; else ok "the wrapper leaves migrations to deploy-prod.sh"; fi

check_flags "a branch claimed by the caller is replaced by the verified one" 0 "--dry-run" BUILD_SOURCEBRANCH=refs/heads/dev
assert has 'BUILD_SOURCEBRANCH=refs/heads/master'
check_flags "a commit claimed by the caller is dropped" 0 "--dry-run" BUILD_SOURCEVERSION=1111111111111111111111111111111111111111
assert has 'BUILD_SOURCEVERSION=<unset> BUILD_SOURCEBRANCH=refs/heads/master'
check_flags "--ci keeps the GitHub Actions markers for the gates" 0 "--dry-run --ci" GITHUB_ACTIONS=true
assert has 'GITHUB_ACTIONS=true'
check_flags "without --ci the GitHub Actions marker is cleared" 0 "--dry-run" GITHUB_ACTIONS=true
assert has 'GITHUB_ACTIONS=<unset>'
check_flags "an unknown flag is refused" 2 "--dry-run --deploy-everything"

git -C "$REPO" commit -q --allow-empty -m older
older="$(git -C "$REPO" rev-parse HEAD)"
git -C "$REPO" update-ref refs/remotes/origin/master "$older"
git -C "$REPO" commit -q --allow-empty -m newer
git -C "$REPO" update-ref refs/remotes/origin/master "$(git -C "$REPO" rev-parse HEAD)"
git -C "$REPO" checkout -q --detach "$older"
check_flags "a detached HEAD without --allow-commit is refused" 1 "--dry-run"
assert has '--allow-commit <sha> for a specific commit'
check_flags "--allow-commit deploys a commit that is on origin/master" 0 "--dry-run --allow-commit $older"
assert has "BUILD_SOURCEVERSION=$older"
assert has 'BUILD_SOURCEBRANCH=refs/heads/master'
if has 'gate:deploy-prod'; then ok "the allowed commit ran every gate"; else ko "the allowed commit stopped before deploy-prod"; fi
git -C "$REPO" checkout -q master
git -C "$REPO" commit -q --allow-empty -m aside
aside="$(git -C "$REPO" rev-parse HEAD)"
git -C "$REPO" reset -q --hard origin/master
git -C "$REPO" checkout -q --detach "$aside"
check_flags "--allow-commit refuses a commit that is not on origin/master" 1 "--dry-run --allow-commit $aside"
assert has 'is not on origin/master'
git -C "$REPO" checkout -q master

rm "$REPO/scripts/deploy/check-run-parameters.sh"
cp "$ROOT/scripts/deploy/check-run-parameters.sh" "$REPO/scripts/deploy/"
git -C "$REPO" add scripts/deploy/check-run-parameters.sh
git -C "$REPO" commit -q -m real-parameter-gate
pinned="$(git -C "$REPO" rev-parse HEAD)"
git -C "$REPO" update-ref refs/remotes/origin/master "$pinned"
cp "$ENVFILE" "$T/rollout-prechecks.env"
printf 'API_REVISION_ROLLOUT=labeled\n' >> "$T/rollout-prechecks.env"
chmod 600 "$T/rollout-prechecks.env"
ENVFILE="$T/rollout-prechecks.env"
check_flags "the real parameter gate refuses prechecks-only with a rollout flag" 2 "--ci --allow-commit $pinned --dry-run --prechecks-only" GITHUB_ACTIONS=true
assert has 'cannot be combined with an API rollout flag'
if grep -q 'gate:run-release-prechecks' "$T/log"; then ko "the release prechecks ran after the real parameter gate refused"; else ok "no release prechecks ran after the real parameter gate refused"; fi
ENVFILE="$T/prod.env"
check_flags "the real parameter gate accepts prechecks-only from GitHub Actions" 0 "--ci --allow-commit $pinned --dry-run --prechecks-only" GITHUB_ACTIONS=true
assert has 'Run parameters OK: releasePrechecksOnly=true, phase=dayB, branch=refs/heads/master'
assert has 'gate:run-release-prechecks'
if grep -q 'gate:check-prb-app-role' "$T/log"; then ko "prechecks-only ran past the prechecks under the real gate"; else ok "prechecks-only stopped after the prechecks under the real gate"; fi
check_flags "the real parameter gate refuses a migration target outside migrate-only" 2 "--ci --allow-commit $pinned --dry-run --migration-target 20260101000000_NoSuchMigration"
assert has 'migrationTarget is only allowed with migrateOnly'
check_flags "the real parameter gate refuses an unknown migration target" 2 "--ci --allow-commit $pinned --migrate-only --migration-target 20260101000000_NoSuchMigration"
assert has 'migrationTarget is not a migration in this commit'
check_flags "the real parameter gate accepts migrate-only" 0 "--ci --allow-commit $pinned --migrate-only" GITHUB_ACTIONS=true
assert has 'Run parameters OK: migrateOnly=true, target=latest'
assert has 'gate:deploy-prod'
assert has 'MIGRATE_ONLY=true'

grep -v 'JWT_SECRET\|MERCADOPAGO_CLIENT_SECRET' "$ENVFILE" > "$T/missing.env"
chmod 600 "$T/missing.env"
ENVFILE="$T/missing.env"
check "missing required env key is refused" 1 0
assert has 'JWT_SECRET is missing'
ENVFILE="$T/prod.env"

grep -v '^EXPECTED_' "$ENVFILE" > "$T/no-expected.env"
chmod 600 "$T/no-expected.env"
ENVFILE="$T/no-expected.env"
check "a dry-run may run without the expected migration list" 0 1
assert has 'DRYRUN_STOP'
check "a run that can change production must state the expected migrations" 1 0
assert has 'EXPECTED_PENDING is missing'
if grep -q '^gate:' "$T/log"; then ko "gates ran without the expected migration list"; else ok "no gate ran without the expected migration list"; fi
ENVFILE="$T/prod.env"

cp "$ENVFILE" "$T/injected.env"
printf 'TF_BUILD=True\nBUILD_SOURCEVERSION=%s\nPOSTGRES_EXISTING_SERVER=evil.example\nPATH=/evil\n' "$(git -C "$REPO" rev-parse HEAD)" >> "$T/injected.env"
chmod 600 "$T/injected.env"
ENVFILE="$T/injected.env"
check "CI markers and prod parameter overrides in the env file are refused" 1 0
assert has 'is not allowed'
[ -z "$(grep '^gate:' "$T/log" || true)" ] && ok "no gates ran with injected env keys" || ko "gates ran with injected env keys"
ENVFILE="$T/prod.env"

if grep -qE 'apply-migrations\.sh apply|^[[:space:]]*(aspire|az|swa|sudo)[[:space:]]' "$WRAPPER"; then
  ko "wrapper contains a mutating command or applies migrations itself"
else
  ok "wrapper delegates all mutations to deploy-prod.sh"
fi
if grep -qE '^[[:space:]]*git[[:space:]]+(push|commit|fetch|reset|checkout|update-ref)[[:space:]]' "$WRAPPER"; then
  ko "wrapper mutates git state"
else
  ok "wrapper only reads git state"
fi

echo "deploy-local harness: $pass passed, $fail failed"
[ "$fail" -eq 0 ]
