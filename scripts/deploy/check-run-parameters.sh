#!/usr/bin/env bash



















set -euo pipefail
set +x
err() { echo "##vso[task.logissue type=error]$1" >&2; exit 2; }
is_true() { case "${1:-}" in True|true|TRUE) return 0 ;; *) return 1 ;; esac; }

target="${MIGRATION_TARGET:-latest}"
timeout="${MIGRATION_COMMAND_TIMEOUT_OVERRIDE:-default}"
phase="${RELEASE_PRECHECKS_PHASE:-}"
stage="${VALIDATE_STAGE:-notSet}"
branch="${BUILD_SOURCEBRANCH:-}"

if is_true "${RELEASE_PRECHECKS_ONLY:-}"; then
  [ "$branch" = "refs/heads/master" ] || err "releasePrechecksOnly is only allowed on refs/heads/master."
  case "$phase" in
    dayA|dayB|dayA-post|dayB-post|dayB-validate) ;;
    *) err "releasePrechecksPhase is invalid: use dayA, dayB, dayA-post, dayB-post or dayB-validate." ;;
  esac
  if [ "$phase" = dayB-validate ]; then
    case "$stage" in
      dayB-preW3|dayB-postW3|dayC-run0) ;;
      *) err "validateStage is missing or invalid: dayB-validate needs dayB-preW3, dayB-postW3 or dayC-run0 (no default)." ;;
    esac
  else
    [ "$stage" = notSet ] || err "validateStage is only allowed with releasePrechecksPhase=dayB-validate."
  fi
  is_true "${MIGRATE_ONLY:-}" && err "releasePrechecksOnly and migrateOnly can't both be set: pick one."
  is_true "${MIGRATION_DRY_RUN:-}" && err "releasePrechecksOnly and migrationDryRun can't both be set: pick one."
  is_true "${MIGRATIONS_APPLIED_ACK:-}" && err "releasePrechecksOnly and migrationsApplied can't both be set: pick one."
  [ "$target" = "latest" ] || err "releasePrechecksOnly cannot be combined with a migrationTarget: it does not migrate."
  [ "$timeout" = "default" ] || err "releasePrechecksOnly cannot be combined with migrationCommandTimeout: it does not migrate."
  rollout="${API_REVISION_ROLLOUT:-off}"
  bake="${API_PREV_BAKE_MINUTES:-10}"
  [ "$rollout" = "off" ] || err "releasePrechecksOnly cannot be combined with an API rollout flag: it does not deploy."
  is_true "${API_TRAFFIC_SHIFT:-}" && err "releasePrechecksOnly cannot be combined with an API rollout flag: it does not deploy."
  [ "$bake" = "10" ] || err "releasePrechecksOnly cannot be combined with an API rollout flag: it does not deploy."
  is_true "${API_SECURITY_FIX:-}" && err "releasePrechecksOnly cannot be combined with an API rollout flag: it does not deploy."
fi

if ! is_true "${RELEASE_PRECHECKS_ONLY:-}"; then
  [ "$stage" = notSet ] || err "validateStage is only allowed with releasePrechecksOnly and releasePrechecksPhase=dayB-validate."
fi
if is_true "${MIGRATE_ONLY:-}"; then
  is_true "${MIGRATION_DRY_RUN:-}" && err "migrateOnly and migrationDryRun can't both be set: pick one."
  is_true "${MIGRATIONS_APPLIED_ACK:-}" && err "migrateOnly and migrationsApplied can't both be set: migrateOnly applies the migrations itself."
fi
if [ "$target" != "latest" ]; then
  is_true "${MIGRATE_ONLY:-}" || err "migrationTarget is only allowed with migrateOnly: a full deploy always migrates to this commit's newest migration."
  [[ "$target" =~ ^[0-9]{14}_[A-Za-z0-9_]+$ ]] || err "migrationTarget is invalid: use a migration ID like 20261022142715_Name (digits, '_', letters), or latest."
  [ -f "src/api/ArggonStores.Infrastructure/Migrations/$target.cs" ] || err "migrationTarget is not a migration in this commit (src/api/ArggonStores.Infrastructure/Migrations)."
fi
if [ "$timeout" != "default" ]; then
  [[ "$timeout" =~ ^[0-9]+$ ]] || err "migrationCommandTimeout is invalid: use whole seconds (0 = no command timeout), or default."
  
  
  if [[ "$timeout" =~ ^0+$ ]]; then
    is_true "${MIGRATE_ONLY:-}" || err "migrationCommandTimeout=0 (no command timeout) is only allowed with migrateOnly."
  fi
fi
if is_true "${RELEASE_PRECHECKS_ONLY:-}"; then
  if [ "$phase" = dayB-validate ]; then
    echo "Run parameters OK: releasePrechecksOnly=true, phase=$phase, validateStage=$stage, branch=refs/heads/master"
  else
    echo "Run parameters OK: releasePrechecksOnly=true, phase=$phase, branch=refs/heads/master"
  fi
else
  echo "Run parameters OK: migrateOnly=$(is_true "${MIGRATE_ONLY:-}" && echo true || echo false), target=$([ "$target" = latest ] && echo latest || echo "$target"), command timeout=$([ "$timeout" = default ] && echo 'default (vargroup or 900s)' || echo "${timeout}s")"
fi
