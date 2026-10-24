#!/bin/bash
# Shared helpers for the arggon-box agent scripts. Sourced, not run. Never prints AZP_TOKEN:
# the credential reaches curl as a config on stdin (curl -K -), never in argv or logs.
ADO_ORG="${ADO_ORG:-https://dev.azure.com/ArggonStores}"
ADO_CURL="${ADO_CURL:-curl}"   # overridable for hermetic tests
# ado_get PATH_AND_QUERY -> JSON on stdout; on any failure a clear error on stderr, rc 1.
ado_get() {
  [ -n "${AZP_TOKEN:-}" ] || { echo "ERROR: AZP_TOKEN not set (load .env first)" >&2; return 1; }
  local out
  out="$("$ADO_CURL" -sS -f --max-time 20 -K - "$ADO_ORG/_apis/$1" <<<"user = \":$AZP_TOKEN\"")" \
    || { echo "ERROR: ADO API request failed (network, PAT expired or no pool access): _apis/${1%%\?*}" >&2; return 1; }
  jq -e . >/dev/null 2>&1 <<<"$out" || { echo "ERROR: ADO API returned non-JSON for _apis/${1%%\?*} (PAT expired?)" >&2; return 1; }
  printf '%s\n' "$out"
}
# agent_state NAME -> "<status> <requestId|idle>", or rc 1 with an error.
agent_state() {
  local j r
  j="$(ado_get "distributedtask/pools/1/agents?agentName=$1&includeAssignedRequest=true&api-version=7.1")" || return 1
  r="$(jq -r '.value[0] // empty | "\(.status) \(.assignedRequest.requestId // "idle")"' <<<"$j")" \
    || { echo "ERROR: could not parse agent state" >&2; return 1; }
  [ -n "$r" ] || { echo "ERROR: agent $1 not found in pool 1" >&2; return 1; }
  echo "$r"
}
