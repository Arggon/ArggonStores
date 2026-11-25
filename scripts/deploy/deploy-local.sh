#!/usr/bin/env bash
set -euo pipefail
set +x

fail() { echo "deploy-local: $*" >&2; exit 1; }
usage() { echo "usage: scripts/deploy/deploy-local.sh --env-file <path> [--dry-run]" >&2; exit 2; }

ROOT="${ARGGON_DEPLOY_ROOT:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
LOCK_FILE=/tmp/arggonstores-deploy.lock
PROD_RG=ArggonStoresProd
PROD_PG_SERVER=postgres-cl-arggonstores
PRECHECKS_PHASE=dayB
PINNED_ASPIRE_VERSION=17.0.0
ALLOWED_KEYS=" AZURE_SUBSCRIPTION_ID AZURE_LOCATION JWT_SECRET MERCADOPAGO_CLIENT_ID MERCADOPAGO_CLIENT_SECRET MERCADOPAGO_PLATFORM_ACCESS_TOKEN MERCADOPAGO_WEBHOOK_SECRET MERCADOPAGO_REDIRECT_URI ADMIN_USERNAME ADMIN_PASSWORD ADMIN_ROLE PUBLIC_ORIGIN API_CUSTOM_DOMAIN API_CUSTOM_DOMAIN_CERTIFICATE API_CUSTOM_DOMAIN_REMOVE API_PUBLIC_HOST TAXES_ENABLED EMAIL_PROVIDER EMAIL_ACS_ENDPOINT EMAIL_FROM_ADDRESS EMAIL_FROM_DISPLAY_NAME EMAIL_AZURE_CLIENT_ID BILLING_ACUSE_EMAIL_DELIVERY_ENABLED BILLING_CONSTANCIA_EMAIL_DELIVERY_ENABLED API_REVISION_ROLLOUT API_TRAFFIC_SHIFT API_PREV_BAKE_MINUTES API_SECURITY_FIX MIGRATIONS_APPLIED EXPECTED_PENDING EXPECTED_LAST_APPLIED MIGRATION_COMMAND_TIMEOUT MIGRATION_LOCK_TIMEOUT "
REQUIRED_KEYS="AZURE_SUBSCRIPTION_ID AZURE_LOCATION JWT_SECRET MERCADOPAGO_CLIENT_ID MERCADOPAGO_CLIENT_SECRET MERCADOPAGO_PLATFORM_ACCESS_TOKEN MERCADOPAGO_WEBHOOK_SECRET ADMIN_USERNAME ADMIN_PASSWORD ADMIN_ROLE EXPECTED_PENDING EXPECTED_LAST_APPLIED"

env_file=""
dry_run=0
while [ "$#" -gt 0 ]; do
  case "$1" in
    --env-file) [ "$#" -ge 2 ] || usage; env_file="$2"; shift 2 ;;
    --env-file=*) env_file="${1#*=}"; shift ;;
    --dry-run) dry_run=1; shift ;;
    *) usage ;;
  esac
done
[ -n "$env_file" ] || usage

unset TF_BUILD BUILD_SOURCEVERSION BUILD_REASON BUILD_SOURCEBRANCH CI GITHUB_ACTIONS AGENT_ID SYSTEM_TEAMFOUNDATIONCOLLECTIONURI

[ -f "$env_file" ] && [ ! -L "$env_file" ] || fail "env file must be a regular, non-symlink file: $env_file"
mode="$(stat -c %a "$env_file")" || fail "cannot read env file permissions: $env_file"
[[ "$mode" =~ ^[0-7]{3,4}$ ]] || fail "unexpected env file mode: $mode"
(( (8#$mode & 077) == 0 )) || fail "env file $env_file is group/world-accessible (mode $mode); chmod 600 it first"

while IFS= read -r line || [ -n "$line" ]; do
  [[ "$line" =~ ^[A-Za-z_][A-Za-z0-9_]*= ]] || fail "env file has an invalid line (use KEY=value with no comments or quotes)"
  key="${line%%=*}"
  value="${line#*=}"
  value="${value%$'\r'}"
  [[ "$ALLOWED_KEYS" == *" $key "* ]] || fail "env file key $key is not allowed in a local deploy (prod identity, CI markers and git overrides are pinned)"
  export "$key=$value"
done < "$env_file"

for key in $REQUIRED_KEYS; do
  [ -n "${!key:-}" ] || fail "$key is missing from the env file"
done

export AZURE_RESOURCE_GROUP="$PROD_RG"
export PG_SERVER="$PROD_PG_SERVER"
export PG_DATABASE=stores
export POSTGRES_EXISTING_SERVER="$PROD_PG_SERVER"
export ASPIRE_CLI_VERSION="$PINNED_ASPIRE_VERSION"
export DRY_RUN="$dry_run"
export MIGRATE_ONLY=false
export MIGRATION_DRY_RUN=false
export RELEASE_PRECHECKS_ONLY=false
export VALIDATE_STAGE=notSet
export MIGRATION_TARGET=latest
export API_REVISION_ROLLOUT="${API_REVISION_ROLLOUT:-off}"
export API_TRAFFIC_SHIFT="${API_TRAFFIC_SHIFT:-false}"
export API_PREV_BAKE_MINUTES="${API_PREV_BAKE_MINUTES:-10}"
export API_SECURITY_FIX="${API_SECURITY_FIX:-false}"
export MIGRATIONS_APPLIED="${MIGRATIONS_APPLIED:-no}"
case "$MIGRATIONS_APPLIED" in yes|no) ;; *) fail "MIGRATIONS_APPLIED must be yes or no" ;; esac

cd "$ROOT" || fail "cannot enter $ROOT"
git rev-parse --git-dir >/dev/null 2>&1 || fail "$ROOT is not a git checkout"
branch="$(git symbolic-ref --quiet --short HEAD || true)"
[ "$branch" = master ] || fail "local deploy requires the master branch (got ${branch:-detached HEAD})"
[ -z "$(git status --porcelain --untracked-files=all)" ] || fail "working tree must be clean before a local deploy"
head_sha="$(git rev-parse HEAD 2>/dev/null || true)"
origin_sha="$(git rev-parse --verify refs/remotes/origin/master 2>/dev/null || true)"
[[ "$head_sha" =~ ^[0-9a-f]{40}$ ]] || fail "cannot read HEAD as a full sha"
[ "$head_sha" = "$origin_sha" ] || fail "HEAD ($head_sha) is not origin/master (${origin_sha:-missing}); fetch origin and re-check first"

exec 9>"$LOCK_FILE" || fail "cannot open $LOCK_FILE"
flock -n 9 || fail "another deploy holds $LOCK_FILE; stop and re-run after it finishes"
echo "== Local deploy lock held: $LOCK_FILE"

echo "== Gate: run commit"
bash scripts/deploy/check-run-commit.sh

echo "== Gate: run parameters"
bash scripts/deploy/check-run-parameters.sh

echo "== Gate: pinned release prechecks ($PRECHECKS_PHASE)"
env -u PGHOST -u PGHOSTADDR -u PGPORT -u PGSERVICE -u PGSERVICEFILE -u PGSYSCONFDIR -u PGDATABASE -u PGUSER -u PGSSLMODE -u PGSSLROOTCERT -u PGSSLCERT -u PGSSLKEY \
  AZURE_RESOURCE_GROUP="$PROD_RG" PG_SERVER="$PROD_PG_SERVER" PG_DATABASE=stores \
  RELEASE_PRECHECKS_PHASE="$PRECHECKS_PHASE" PGSSLMODE=verify-full PGSSLROOTCERT=system AZ=az PSQL=psql \
  SQL_FILE=scripts/db/release-prechecks.sql PIN_FILE=scripts/db/release-prechecks.sha256 \
  D3_SQL_FILE=scripts/db/d3-owner-checks.sql D3_PIN_FILE=scripts/db/d3-owner-checks.sha256 \
  POST_SQL_FILE=scripts/db/release-postchecks.sql POST_PIN_FILE=scripts/db/release-postchecks.sha256 \
  GA_SQL_FILE=scripts/db/grant-assertions.sql GA_PIN_FILE=scripts/db/grant-assertions.sha256 \
  CAR_SQL_FILE='scripts/db/dayc/check-app-role@3e4ad07a-strict-followup.sql' CAR_PIN_FILE='scripts/db/dayc/check-app-role@3e4ad07a-strict-followup.sha256' \
  VALIDATE_SQL_FILE=scripts/db/dayc/validate-prechecks.sql VALIDATE_PIN_FILE=scripts/db/dayc/validate-prechecks.sha256 \
  EXPECTED_MIGRATOR=github-actions-arggonstores EXPECTED_MIGRATOR_OID=fc7e6736-ad57-4d7d-b6b5-b9a68029d9bc \
  EXPECTED_API_LOGIN=api_identity-zte5gyclyjcfe EXPECTED_APP_MEMBER_EXECUTE=api_db_identity-zte5gyclyjcfe \
  bash scripts/deploy/run-release-prechecks.sh

echo "== Gate: PR-B strict app-role and D3 checks"
env -u PGHOST -u PGHOSTADDR -u PGPORT -u PGSERVICE -u PGSERVICEFILE -u PGSYSCONFDIR -u PGDATABASE -u PGUSER -u PGSSLMODE -u PGSSLROOTCERT -u PGSSLCERT -u PGSSLKEY \
  AZURE_RESOURCE_GROUP="$PROD_RG" PG_SERVER="$PROD_PG_SERVER" \
  MIGRATOR=github-actions-arggonstores API_LOGIN=api_db_identity-zte5gyclyjcfe \
  bash scripts/deploy/check-prb-app-role.sh

echo "== Gate: pending prod migrations"
env -u PGHOST -u PGHOSTADDR -u PGPORT -u PGSERVICE -u PGSERVICEFILE -u PGSYSCONFDIR -u PGDATABASE -u PGUSER -u PGSSLMODE -u PGSSLROOTCERT -u PGSSLCERT -u PGSSLKEY \
  AZURE_RESOURCE_GROUP="$PROD_RG" PG_SERVER="$PROD_PG_SERVER" PG_DATABASE=stores AZ=az DOTNET=dotnet \
  EXPECTED_PENDING="$EXPECTED_PENDING" EXPECTED_LAST_APPLIED="$EXPECTED_LAST_APPLIED" \
  bash scripts/deploy/apply-migrations.sh list

echo "== Gate: prod table owners"
env -u PGHOST -u PGHOSTADDR -u PGPORT -u PGSERVICE -u PGSERVICEFILE -u PGSYSCONFDIR -u PGDATABASE -u PGUSER -u PGSSLMODE -u PGSSLROOTCERT -u PGSSLCERT -u PGSSLKEY \
  AZURE_RESOURCE_GROUP="$PROD_RG" PG_SERVER="$PROD_PG_SERVER" PG_DATABASE=stores AZ=az PSQL=psql \
  bash scripts/deploy/check-table-owners.sh

if [ "$dry_run" = 1 ]; then
  echo "== Dry run: deploy-prod.sh read-only checks only"
else
  echo "== Deploy: deploy-prod.sh (migrations, aspire deploy, rollout, smokes)"
fi
DRY_RUN="$dry_run" bash scripts/deploy/deploy-prod.sh
echo "== deploy-local finished (dry_run=$dry_run)"
