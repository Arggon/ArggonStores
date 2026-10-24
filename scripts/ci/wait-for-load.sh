#!/usr/bin/env bash
# Load guard for self-hosted agents (#806). arggon-box shares a heavily loaded host: at
# 1-minute load averages of 300-580 (8 CPUs) Postgres got SIGKILLed, Npgsql/Testcontainers
# timed out and the agent lost contact with ADO (builds 277, 287, 290, 294, 342). Starting the
# DB-backed test steps into such a spike only burns the step's retry. This waits, bounded,
# for the 1-minute load per CPU to drop below a threshold, logging each sample.
# It never fails the job: on timeout it warns and lets the tests run anyway.
#
# Env (all optional):
#   LOAD_GUARD_MAX_PER_CPU   threshold for load1 / CPUs   (default 3.0)
#   LOAD_GUARD_TIMEOUT_SEC   max total wait               (default 600)
#   LOAD_GUARD_INTERVAL_SEC  seconds between samples      (default 15)
#   LOAD_GUARD_LOADAVG_FILE  loadavg source (tests)       (default /proc/loadavg)
#   LOAD_GUARD_CPUS          CPU count override (tests)   (default: online CPUs)
#   LOAD_GUARD_SLEEP         sleep command (tests)        (default sleep)
set -u
max="${LOAD_GUARD_MAX_PER_CPU:-3.0}"
timeout="${LOAD_GUARD_TIMEOUT_SEC:-600}"
interval="${LOAD_GUARD_INTERVAL_SEC:-15}"
src="${LOAD_GUARD_LOADAVG_FILE:-/proc/loadavg}"
sleep_cmd="${LOAD_GUARD_SLEEP:-sleep}"
# /proc/loadavg in a container is the HOST's load, so divide by the host's online CPUs,
# not the container's cgroup quota.
cpus="${LOAD_GUARD_CPUS:-$(getconf _NPROCESSORS_ONLN 2>/dev/null || nproc 2>/dev/null || echo 1)}"
case "$cpus" in (''|*[!0-9]*|0) cpus=1;; esac
case "$timeout" in (''|*[!0-9]*) timeout=600;; esac
case "$interval" in (''|*[!0-9]*|0) interval=15;; esac
if ! printf '%s' "$max" | grep -qE '^[0-9]+(\.[0-9]+)?$' || awk -v m="$max" 'BEGIN{exit !(m <= 0)}'; then
  echo "##vso[task.logissue type=warning]load guard: invalid LOAD_GUARD_MAX_PER_CPU='$max'; using 3.0 (#806)"
  max=3.0
fi

waited=0
while :; do
  load1="$(awk '{print $1; exit}' "$src" 2>/dev/null)"
  if ! printf '%s' "$load1" | grep -qE '^[0-9]+(\.[0-9]+)?$'; then
    echo "load guard: cannot read load from $src; not waiting"
    exit 0
  fi
  verdict="$(awk -v l="$load1" -v c="$cpus" -v m="$max" 'BEGIN{p=l/c; printf "%.2f %s", p, (p < m ? "ok" : "high")}')"
  per="${verdict% *}"; state="${verdict#* }"
  echo "load guard: load1=$load1 cpus=$cpus per_cpu=$per threshold=$max waited=${waited}s -> $state"
  if [ "$state" = ok ]; then exit 0; fi
  if [ "$waited" -ge "$timeout" ]; then
    echo "##vso[task.logissue type=warning]load guard: load per CPU still $per (>= $max) after ${timeout}s; starting tests anyway (#806)"
    exit 0
  fi
  # Never overshoot the timeout: the last sleep is only the remaining time.
  step=$((timeout - waited)); [ "$step" -gt "$interval" ] && step="$interval"
  "$sleep_cmd" "$step"
  waited=$((waited + step))
done
