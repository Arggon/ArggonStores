#!/usr/bin/env bash







arggon_sanitize_optional_env() {
  case "${1:-}" in
    ''|'$('*')') printf '%s' '' ;;
    *) printf '%s' "$1" ;;
  esac
}



arggon_optional_param() {
  local name="$1" value
  value="$(arggon_sanitize_optional_env "${2:-}")"
  [ -z "$value" ] || printf 'Parameters__%s=%s' "$name" "$value"
}
