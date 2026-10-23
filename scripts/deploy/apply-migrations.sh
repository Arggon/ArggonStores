#!/usr/bin/env bash
# Gated "apply EF migrations bundle" step for the prod deploy (#820, builds on #734/#808).
# Called by deploy-prod.sh before `aspire deploy`; also runnable by hand from the repo root.
#
#   apply-migrations.sh apply   build an EF Core migrations bundle from this commit and
#                               apply it to prod; exit 0 only when every migration applied.
#   apply-migrations.sh list    read-only: list migrations (pending ones have no "(Applied)").
#                               Used by DRY_RUN. Never writes to the database.
#
# Input: PROD_DB_CONNECTION_STRING (secret in variable group arggonstores-prod). It is
# exported as ConnectionStrings__DefaultConnection with ";Command Timeout=0" appended
# (#799 QA: Npgsql's 30s default cancels CREATE INDEX CONCURRENTLY and leaves an INVALID
# index). The value is never echoed; there is no `set -x` in this file. Under Azure
# Pipelines it is also registered with task.setsecret so any accidental print is masked.
#
# Exit codes: 0 ok, 1 migration/list/build failed, 2 usage, 3 connection string not set.
# Test seams (scripts/tests/apply-migrations.test.sh): DOTNET (default `dotnet`) and
# EF_BUNDLE_DIR (default a mktemp dir).
set -euo pipefail
set +x

mode="${1:-}"
case "$mode" in apply|list) ;; *) echo "usage: $0 apply|list" >&2; exit 2 ;; esac

DOTNET="${DOTNET:-dotnet}"
EF_PROJECT="src/api/ArggonStores.Infrastructure"
EF_STARTUP="src/api/ArggonStores.Api"

conn="${PROD_DB_CONNECTION_STRING:-}"
# ADO passes the literal "$(PROD_DB_CONNECTION_STRING)" when the variable is not defined.
case "$conn" in ''|'$('*) echo "PROD_DB_CONNECTION_STRING is not set (secret in variable group arggonstores-prod)" >&2; exit 3 ;; esac
if [ "${TF_BUILD:-}" = "True" ]; then echo "##vso[task.setsecret]$conn"; fi
case "$conn" in
  *[Cc]ommand[[:space:]]*[Tt]imeout*) conn="$(printf '%s' "$conn" | sed -E 's/[Cc]ommand[[:space:]]*[Tt]imeout[[:space:]]*=[^;]*/Command Timeout=0/')" ;;
  *) conn="${conn%;};Command Timeout=0" ;;
esac
if [ "${TF_BUILD:-}" = "True" ]; then echo "##vso[task.setsecret]$conn"; fi
# No --connection anywhere (#821 review): argv is visible in ps and /proc on the shared agent.
# dotnet ef and the bundle both build the context through PosDbContextFactory, which
# reads this variable.
export ConnectionStrings__DefaultConnection="$conn"
unset PROD_DB_CONNECTION_STRING

"$DOTNET" tool restore >/dev/null

if [ "$mode" = "list" ]; then
  echo "== Migrations against prod (read-only; pending = no '(Applied)')"
  "$DOTNET" ef migrations list -p "$EF_PROJECT" -s "$EF_STARTUP" --no-color
  exit 0
fi

if [ -n "${EF_BUNDLE_DIR:-}" ]; then dir="$EF_BUNDLE_DIR"; else dir="$(mktemp -d)"; trap 'rm -rf "$dir"' EXIT; fi
bundle="$dir/efbundle"
echo "== Build EF migrations bundle (self-contained linux-x64)"
"$DOTNET" ef migrations bundle -p "$EF_PROJECT" -s "$EF_STARTUP" \
  --self-contained -r linux-x64 --configuration Release -o "$bundle" --force --no-color
[ -x "$bundle" ] || { echo "EF bundle was not produced at $bundle" >&2; exit 1; }

echo "== Apply EF migrations bundle to prod"
if ! "$bundle" --no-color; then
  echo "##vso[task.logissue type=error]EF migrations bundle failed; deploy stopped. Re-run from a new process after checking for INVALID indexes (docs/runbooks/migrate-before-deploy.md)." >&2
  exit 1
fi
echo "EF migrations applied"
