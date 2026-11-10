#!/usr/bin/env bash
# Validates the manual prod deploy's release-prep runtime parameters (azure-pipelines.yml,
# docs/runbooks/migrate-before-deploy.md#release-prep-parameters) before any DB or Azure action.
# The pipeline inserts this step only when one of them is not at its default, so a default run
# is unchanged. Values arrive ONLY through env (never interpolated into a script) and are never
# echoed: a newline in one could start an ADO ##vso logging command.
#   MIGRATE_ONLY             True|False (the migrateOnly boolean)
#   MIGRATION_DRY_RUN        True|False (migrationDryRun)
#   MIGRATIONS_APPLIED_ACK   True|False (migrationsApplied)
#   MIGRATION_TARGET         latest | a migration ID of this commit (only with migrateOnly)
#   MIGRATION_COMMAND_TIMEOUT_OVERRIDE  default | whole seconds (0 = no command timeout, migrateOnly only)
# Exit 0 ok, 2 invalid.
set -euo pipefail
set +x
err() { echo "##vso[task.logissue type=error]$1" >&2; exit 2; }
is_true() { case "${1:-}" in True|true|TRUE) return 0 ;; *) return 1 ;; esac; }

target="${MIGRATION_TARGET:-latest}"
timeout="${MIGRATION_COMMAND_TIMEOUT_OVERRIDE:-default}"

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
  # Security P3 (#1278): no command timeout only on a migrate-only wave (release plan: Day A W1;
  # a later wave only if the rehearsal needs it), never on a full deploy.
  if [[ "$timeout" =~ ^0+$ ]]; then
    is_true "${MIGRATE_ONLY:-}" || err "migrationCommandTimeout=0 (no command timeout) is only allowed with migrateOnly."
  fi
fi
echo "Run parameters OK: migrateOnly=$(is_true "${MIGRATE_ONLY:-}" && echo true || echo false), target=$([ "$target" = latest ] && echo latest || echo "$target"), command timeout=$([ "$timeout" = default ] && echo 'default (vargroup or 900s)' || echo "${timeout}s")"
