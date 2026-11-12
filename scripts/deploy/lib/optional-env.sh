#!/usr/bin/env bash
# ADO leaves an undefined variable-group variable as the literal "$(NAME)", and a pipeline mapping
# can feed an env var from a different macro (e.g. EMAIL_AZURE_CLIENT_ID: $(AZURE_CLIENT_ID)).
# Forwarding such a literal to `aspire deploy` persists it into the Container App env: on
# 2026-11-12 that broke the API's managed-identity Postgres auth (deploy run 1651, /health/ready
# 503 at the post-deploy smoke; task-deploy-env-guard-unexpanded-values). Treat ANY whole-value
# "$(...)" as "not supplied". Sourced by scripts/deploy/deploy-prod.sh and the shell harness.

arggon_sanitize_optional_env() {
  case "${1:-}" in
    ''|'$('*')') printf '%s' '' ;;
    *) printf '%s' "$1" ;;
  esac
}

# arggon_optional_param <name> <value> -> "Parameters__<name>=<value>", or nothing when the value
# is unset/unexpanded. Never print the value in logs from the caller.
arggon_optional_param() {
  local name="$1" value
  value="$(arggon_sanitize_optional_env "${2:-}")"
  [ -z "$value" ] || printf 'Parameters__%s=%s' "$name" "$value"
}
