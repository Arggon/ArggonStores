#!/usr/bin/env bash
# E2E infra monitor (#806). Records container lifecycle events (kill/die/oom/stop) and free memory
# on the agent's Docker daemon while the e2e suite runs, so an infra kill (like build 277's Postgres
# SIGKILL) shows up in the job log and the e2e-traces artifact instead of only as API 500s.
#   e2e-infra-monitor.sh start <dir>   start background recorders
#   e2e-infra-monitor.sh stop  <dir>   stop them and print a summary (always exits 0)
set -u
cmd="${1:?start|stop}"; dir="${2:?output dir}"
mkdir -p "$dir"
case "$cmd" in
  start)
    free -m > "$dir/mem-before.txt" 2>&1 || true
    if command -v docker >/dev/null 2>&1; then
      setsid nohup docker events --filter type=container \
        --filter event=kill --filter event=die --filter event=oom --filter event=stop \
        --format '{{.TimeNano}} {{.Action}} name={{.Actor.Attributes.name}} image={{.Actor.Attributes.image}} signal={{.Actor.Attributes.signal}} exitCode={{.Actor.Attributes.exitCode}}' \
        > "$dir/docker-events.txt" 2>&1 < /dev/null &
      echo $! > "$dir/events.pid"
    fi
    setsid nohup bash -c 'while :; do echo "$(date -u +%FT%TZ) $(free -m | awk "/^Mem:/{print \"used=\"\$3\"MiB available=\"\$7\"MiB\"}")"; sleep 15; done' \
      > "$dir/mem-samples.txt" 2>&1 < /dev/null &
    echo $! > "$dir/mem.pid"
    echo "e2e infra monitor started -> $dir"
    ;;
  stop)
    for f in events mem; do
      if [ -f "$dir/$f.pid" ]; then p="$(cat "$dir/$f.pid")"; kill -- "-$p" 2>/dev/null || kill "$p" 2>/dev/null; rm -f "$dir/$f.pid"; fi
    done
    free -m > "$dir/mem-after.txt" 2>&1 || true
    echo "== free memory before =="; cat "$dir/mem-before.txt" 2>/dev/null
    echo "== lowest available memory during e2e =="
    awk -F'available=' '{line=$0; v=$2; sub("MiB","",v); if(min==""||v+0<min+0){min=v;l=line}} END{if(l!="")print l}' "$dir/mem-samples.txt" 2>/dev/null
    echo "== container kill/die/oom/stop events during e2e =="
    if [ -s "$dir/docker-events.txt" ]; then
      while read -r ns rest; do
        case "$ns" in (*[!0-9]*|'') echo "$ns $rest"; continue;; esac
        echo "$(date -u -d "@$((ns / 1000000000))" +%FT%TZ) $rest"
      done < "$dir/docker-events.txt"
      if grep -qE ' oom |signal=9 |exitCode=137' "$dir/docker-events.txt"; then
        echo "##vso[task.logissue type=warning]e2e infra: a container was OOM- or SIGKILL-ed during e2e (see e2e-infra summary, #806)"
      fi
    else
      echo "(none)"
    fi
    if [ -r /dev/kmsg ] || dmesg >/dev/null 2>&1; then
      echo "== kernel OOM lines =="; dmesg 2>/dev/null | grep -iE 'oom|killed process' | tail -20 || true
    fi
    ;;
esac
exit 0
