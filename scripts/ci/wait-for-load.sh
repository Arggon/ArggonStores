#!/usr/bin/env bash














set -u
max="${LOAD_GUARD_MAX_PER_CPU:-3.0}"
timeout="${LOAD_GUARD_TIMEOUT_SEC:-600}"
interval="${LOAD_GUARD_INTERVAL_SEC:-15}"
src="${LOAD_GUARD_LOADAVG_FILE:-/proc/loadavg}"
sleep_cmd="${LOAD_GUARD_SLEEP:-sleep}"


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
  
  step=$((timeout - waited)); [ "$step" -gt "$interval" ] && step="$interval"
  "$sleep_cmd" "$step"
  waited=$((waited + step))
done
