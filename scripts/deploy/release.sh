#!/usr/bin/env bash
set -euo pipefail
set +x

SSH="${SSH:-ssh}"
CURL="${CURL:-curl}"
GH="${GH:-gh}"
BUILDX="${BUILDX:-docker buildx}"
JQ="${JQ:-jq}"
SMOKE_SCRIPT="${SMOKE_SCRIPT:-}"
DEPLOY_HOST="${DEPLOY_HOST:-}"
DEPLOY_SSH_USER="${DEPLOY_SSH_USER:-}"
DEPLOY_SSH_PORT="${DEPLOY_SSH_PORT:-22}"
DEPLOY_SSH_KEY_FILE="${DEPLOY_SSH_KEY_FILE:-}"
DEPLOY_KNOWN_HOSTS_FILE="${DEPLOY_KNOWN_HOSTS_FILE:-}"
DEPLOY_STACK_DIR="${DEPLOY_STACK_DIR:-/opt/arggonstores}"
self="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="$(cd "$self/../.." && pwd)"
[ -n "$SMOKE_SCRIPT" ] || SMOKE_SCRIPT="$self/post-deploy-smoke.sh"

usage() {
  cat >&2 <<'USAGE'
usage: release.sh verify-images <commit> <images.env>
               | ship <commit> [keep] | pending <commit> <images.env> | app-env < app.env
               | remote <stack.sh arguments...>
               | dry-run <commit> <images.env> | smoke <staged|live>
               | poll-start <file> | poll-stop <file>
               | fetch-backups [--max-age <hours>] <directory>
USAGE
  exit 2
}

die() { echo "release: $*" >&2; exit 1; }
say() { echo "release: $*"; }

require_host() {
  [ -n "$DEPLOY_HOST" ] && [ -n "$DEPLOY_SSH_USER" ] || die "DEPLOY_HOST and DEPLOY_SSH_USER must be set"
  printf '%s' "$DEPLOY_HOST" | grep -Eq '^[A-Za-z0-9.-]+$' || die "DEPLOY_HOST is not a host name"
  printf '%s' "$DEPLOY_SSH_USER" | grep -Eq '^[a-z_][a-z0-9_-]*$' || die "DEPLOY_SSH_USER is not a user name"
  printf '%s' "$DEPLOY_STACK_DIR" | grep -Eq '^/[A-Za-z0-9._/-]+$' || die "DEPLOY_STACK_DIR must be an absolute path"
  printf '%s' "$DEPLOY_SSH_PORT" | grep -Eq '^[0-9]+$' || die "DEPLOY_SSH_PORT is not a port"
  [ -z "$DEPLOY_SSH_KEY_FILE" ] || [ -r "$DEPLOY_SSH_KEY_FILE" ] || die "the SSH key file is not readable"
  [ -z "$DEPLOY_KNOWN_HOSTS_FILE" ] || [ -r "$DEPLOY_KNOWN_HOSTS_FILE" ] || die "the known hosts file is not readable"
}

ssh_cmd() {
  local -a options=(-o BatchMode=yes -o StrictHostKeyChecking=yes -o ConnectTimeout=20 -p "$DEPLOY_SSH_PORT")
  [ -z "$DEPLOY_SSH_KEY_FILE" ] || options+=(-i "$DEPLOY_SSH_KEY_FILE")
  [ -z "$DEPLOY_KNOWN_HOSTS_FILE" ] || options+=(-o "UserKnownHostsFile=$DEPLOY_KNOWN_HOSTS_FILE")
  "$SSH" "${options[@]}" "$DEPLOY_SSH_USER@$DEPLOY_HOST" "$@"
}

require_commit() {
  printf '%s' "$1" | grep -Eq '^[0-9a-f]{40}$' || die "the commit must be the full sha of a commit on master"
}

verify_images() {
  local commit="${1:-}" out="${2:-}" image subject digest attestations built key owner
  require_commit "$commit"
  [ -n "$out" ] || usage
  owner="$(printf '%s' "${GITHUB_REPOSITORY_OWNER:?}" | tr '[:upper:]' '[:lower:]')"
  umask 077
  : > "$out"
  for image in arggonstores-api arggonstores-web arggonstores-db-scripts arggonstores-backup; do
    case "$image" in
      arggonstores-api) key=API ;;
      arggonstores-web) key=WEB ;;
      arggonstores-db-scripts) key=DB_SCRIPTS ;;
      *) key=BACKUP ;;
    esac
    subject="ghcr.io/$owner/$image"
    digest="$($BUILDX imagetools inspect "$subject:sha-$commit" --format '{{json .Manifest}}' | "$JQ" -r .digest)"
    [ -n "$digest" ] && [ "$digest" != null ] || die "could not resolve $subject:sha-$commit"
    attestations="$("$GH" attestation verify "oci://$subject@$digest" --repo "${GITHUB_REPOSITORY:?}" --format json)" || die "no valid attestation for $subject@$digest"
    built="$(printf '%s' "$attestations" | "$JQ" -r --arg commit "$commit" '[.[] | .verificationResult.statement | select(.predicateType == "https://slsa.dev/provenance/v1") | select(.predicate.buildDefinition.externalParameters.workflow.path == ".github/workflows/release.yml") | select([.predicate.buildDefinition.resolvedDependencies[]?.digest.gitCommit] | index($commit) != null)] | length')"
    [ "${built:-0}" -ge 1 ] || die "$subject@$digest has no provenance from release.yml at commit $commit"
    printf '%s=%s\n' "$key" "$subject@$digest" >> "$out"
    say "$image $subject@$digest provenance verified"
  done
}

ship() {
  local commit="${1:-}" mode="${2:-switch}" remote_cmd
  require_commit "$commit"
  case "$mode" in switch | keep) ;; *) usage ;; esac
  [ "$#" -le 2 ] || usage
  require_host
  remote_cmd="set -e; d='$DEPLOY_STACK_DIR/releases/$commit'; mkdir -p \"\$d\"; tar -C \"\$d\" -xf -"
  if [ "$mode" = keep ]; then
    remote_cmd="$remote_cmd; [ -e '$DEPLOY_STACK_DIR/current' ] || ln -sfn \"\$d\" '$DEPLOY_STACK_DIR/current'"
  else
    remote_cmd="$remote_cmd; ln -sfn \"\$d\" '$DEPLOY_STACK_DIR/current'"
  fi
  tar -C "$root" --transform='s#^scripts/deploy/stack.sh$#stack.sh#' --transform='s#^compose/production#compose#' \
    -cf - scripts/deploy/stack.sh compose/production | ssh_cmd "$remote_cmd"
  if [ "$mode" = keep ]; then say "shipped $commit to $DEPLOY_HOST without replacing current"; else say "shipped $commit to $DEPLOY_HOST"; fi
}

app_env() {
  require_host
  ssh_cmd "umask 077; mkdir -p '$DEPLOY_STACK_DIR/env' && cat > '$DEPLOY_STACK_DIR/env/app.env'"
  say "the API settings were written on $DEPLOY_HOST"
}

forwarded_env() {
  local tls="${STACK_TLS:-acme}"
  case "$tls" in
    acme | internal) ;;
    *) die "STACK_TLS is 'acme' or 'internal'" ;;
  esac
  forwarded="STACK_DIR='$DEPLOY_STACK_DIR' STACK_TLS='$tls'"
  if [ -n "${STACK_PROJECT:-}" ]; then
    printf '%s' "$STACK_PROJECT" | grep -Eq '^[a-z0-9][a-z0-9_-]*$' || die "STACK_PROJECT is a compose project name: digits, lower case letters, '_' and '-'"
    forwarded="$forwarded STACK_PROJECT='$STACK_PROJECT'"
  fi
  if [ -n "${AGE_KEYGEN:-}" ]; then
    printf '%s' "$AGE_KEYGEN" | grep -Eq '^/[A-Za-z0-9._/-]+$' || die "AGE_KEYGEN must be an absolute path"
    forwarded="$forwarded AGE_KEYGEN='$AGE_KEYGEN'"
  fi
}

remote() {
  require_host
  [ "$#" -gt 0 ] || usage
  forwarded_env
  ssh_cmd "$forwarded bash '$DEPLOY_STACK_DIR/current/stack.sh' $(printf '%q ' "$@")"
}

fetch_backups() {
  local dir="" max_age=0 name size sha manifest newest="" stamp epoch age incoming="" rc=0 why
  declare -A sha_of size_of
  local wanted=() skipped=0 fetched=0
  while [ "$#" -gt 0 ]; do
    case "$1" in
      --max-age)
        [ "$#" -gt 1 ] && [ "$max_age" = 0 ] || usage
        printf '%s' "$2" | grep -Eq '^[1-9][0-9]*$' || die "--max-age is a number of hours above zero"
        max_age="$2"; shift 2 ;;
      -*) usage ;;
      *) [ -z "$dir" ] || usage; dir="$1"; shift ;;
    esac
  done
  [ -n "$dir" ] || die "fetch-backups needs the directory that keeps the copies"
  require_host
  umask 077
  mkdir -p "$dir"
  chmod 700 "$dir"
  manifest="$(remote backup-list)"
  while IFS=$'\t' read -r name size sha; do
    [ -n "$name" ] || continue
    printf '%s' "$name" | grep -Eq '^(db|keys)-[0-9]{8}T[0-9]{6}Z\.age$' || die "$name is not a backup of this stack"
    printf '%s' "$sha" | grep -Eq '^[0-9a-f]{64}$' || die "$name came without its checksum"
    printf '%s' "$size" | grep -Eq '^[0-9]+$' || die "$name came without its size"
    case "$name" in
      db-*) if [[ "$name" > "$newest" ]]; then newest="$name"; fi ;;
    esac
    if [ -f "$dir/$name" ] && [ "$(sha256sum < "$dir/$name" | cut -d' ' -f1)" = "$sha" ]; then
      skipped=$((skipped + 1))
    else
      sha_of["$name"]="$sha"
      size_of["$name"]="$size"
      wanted+=("$name")
    fi
  done <<< "$manifest"
  [ -n "$newest" ] || die "the host keeps no dump yet"
  if [ "$max_age" -gt 0 ]; then
    stamp="${newest#db-}"
    stamp="${stamp%.age}"
    epoch="$(date -u -d "${stamp:0:4}-${stamp:4:2}-${stamp:6:2}T${stamp:9:2}:${stamp:11:2}:${stamp:13:2}Z" +%s)" || die "cannot read the date of $newest"
    age=$(( ($(date +%s) - epoch) / 3600 ))
    [ "$age" -le "$max_age" ] || die "the newest dump on the host is ${age}h old ($newest): the nightly backup of the host is not running"
  fi
  if [ "${#wanted[@]}" -gt 0 ]; then
    incoming="$dir/.incoming.$$"
    rm -rf "$incoming"
    mkdir -m 700 "$incoming"
    remote backup-tar "${wanted[@]}" | tar -xf - -C "$incoming" || { rm -rf "$incoming"; die "the backups did not arrive from $DEPLOY_HOST"; }
    for name in "${wanted[@]}"; do
      if [ ! -f "$incoming/$name" ]; then rm -rf "$incoming"; die "$name did not arrive; it was not kept"; fi
      if [ "$(stat -c %s "$incoming/$name")" != "${size_of[$name]}" ]; then rm -rf "$incoming"; die "$name arrived with another size; it was not kept"; fi
      if [ "$(sha256sum < "$incoming/$name" | cut -d' ' -f1)" != "${sha_of[$name]}" ]; then rm -rf "$incoming"; die "$name arrived damaged; it was not kept"; fi
      chmod 600 "$incoming/$name"
      mv -f "$incoming/$name" "$dir/$name"
      fetched=$((fetched + 1))
    done
    rm -rf "$incoming"
  fi
  say "copied $fetched file(s) to $dir, $skipped were already there; the newest dump is $newest"
}

dbscripts_of() {
  local value
  value="$(sed -n 's/^DB_SCRIPTS=//p' "$1" | tail -n 1 | tr -d '\r')"
  [ -n "$value" ] || die "$1 has no DB_SCRIPTS; run verify-images first"
  printf '%s' "$value"
}

backup_of() {
  local value
  value="$(sed -n 's/^BACKUP=//p' "$1" | tail -n 1 | tr -d '\r')"
  [ -n "$value" ] || die "$1 has no BACKUP; run verify-images first"
  printf '%s' "$value"
}

pending() {
  local commit="${1:-}" images="${2:-}"
  require_commit "$commit"
  [ -f "$images" ] || die "the images file is needed; run verify-images first"
  require_host
  forwarded_env
  ssh_cmd "$forwarded bash '$DEPLOY_STACK_DIR/releases/$commit/stack.sh' pending --dbscripts $(printf '%q ' "$(dbscripts_of "$images")")"
}

dry_run() {
  local commit="${1:-}" images="${2:-}"
  require_commit "$commit"
  [ -f "$images" ] || die "the images file is needed; run verify-images first"
  dbscripts_of "$images" > /dev/null
  backup_of "$images" > /dev/null
  require_host
  say "commit $commit"
  grep -E '^[A-Z_]+=' "$images"
  ship "$commit" keep
  pending "$commit" "$images"
  remote backup-image "$(backup_of "$images")"
  if ssh_cmd "test -e '$DEPLOY_STACK_DIR/current/stack.sh'"; then remote plan; else say "nothing is installed on $DEPLOY_HOST yet"; fi
}

host_of() {
  local value="${1#https://}"
  printf '%s' "$value" | grep -Eq '^[A-Za-z0-9.-]+$' || die "an origin is not a host name: '$1'"
  echo "$value"
}

smoke() {
  local target="${1:-}" site api code body out token
  case "$target" in
    live) site="$(host_of "${PUBLIC_ORIGIN:?}")"; api="$(host_of "${PUBLIC_API_ORIGIN:?}")" ;;
    staged) site="$(host_of "${STAGED_ORIGIN:?}")"; api="$(host_of "${STAGED_API_ORIGIN:?}")" ;;
    *) usage ;;
  esac
  code="$("$CURL" -sS --max-time 20 -o /dev/null -w '%{http_code}' "https://$site/")"
  [ "$code" = 200 ] || die "GET https://$site/ returned HTTP $code, want 200"
  for attempt in $(seq 1 30); do
    code="$("$CURL" -s -o /dev/null --max-time 10 -w '%{http_code}' "https://$api/health/ready" || true)"
    [ "$code" = 200 ] && break
    sleep 2
  done
  [ "$code" = 200 ] || die "GET https://$api/health/ready returned HTTP $code after $((attempt * 2)) seconds"
  out="$(mktemp)"
  trap 'rm -f "${out:-}"' EXIT
  body="$("$JQ" -cn --arg username "${ADMIN_USERNAME:?}" --arg password "${ADMIN_PASSWORD:?}" '{username: $username, password: $password}')"
  code="$("$CURL" -sS --max-time 20 -o "$out" -w '%{http_code}' -X POST -H 'Content-Type: application/json' --data-binary @- "https://$api/api/auth/login" <<<"$body")"
  [ "$code" = 200 ] || die "admin login on https://$api returned HTTP $code"
  token="$("$JQ" -r '.accessToken // empty' "$out")"
  [ -n "$token" ] || die "admin login on https://$api returned no accessToken"
  bash "$SMOKE_SCRIPT" auth-read "$api" <<<"$token"
  rm -f "$out"
  bash "$SMOKE_SCRIPT" anon-api "$api"
  SMOKE_SITE_FQDN="$site" bash "$SMOKE_SCRIPT" hsts "$api" /health
  bash "$SMOKE_SCRIPT" ready-mp "$api"
  bash "$SMOKE_SCRIPT" oauth-callback "$api"
  bash "$SMOKE_SCRIPT" webhook-reject "$api"
  say "smokes passed on $target"
}

live_urls() {
  printf '%s\n' "https://$(host_of "${PUBLIC_ORIGIN:?}")/" "https://$(host_of "${PUBLIC_API_ORIGIN:?}")/health/live"
}

poll_once() {
  local url="$1" out code why
  out="$("$CURL" -s -o /dev/null --max-time 5 -w '%{http_code} %{exitcode} %{errormsg}' "$url" 2>/dev/null || true)"
  code="${out%% *}"
  why="curl did not say why"
  case "$out" in
    "") code=000 ;;
    *" "*) code="${out%% *}"; why="${out#* }" ;;
  esac
  case "$why" in
    '%{exitcode}'*) why="this curl does not report why" ;;
  esac
  case "$code" in
    200) return 0 ;;
    000) printf '%s (curl exit %s)' "$code" "$why" ;;
    *) printf '%s' "$code" ;;
  esac
  return 1
}

poll_probe() {
  local url="$1" first="" second="" rc=0
  first="$(poll_once "$url")" || rc=$?
  [ "$rc" = 0 ] && return 0
  case "$first" in
    000*) ;;
    *) printf '%s' "$first"; return 1 ;;
  esac
  rc=0; second="$(poll_once "$url")" || rc=$?
  if [ "$rc" = 0 ]; then printf '%s' "$first"; return 2; fi
  printf '%s, again %s' "$first" "$second"
  return 1
}

poll_start() {
  local file="${1:-}" url why rc=0
  [ -n "$file" ] || usage
  : > "$file"
  : > "$file.failing"
  for url in $(live_urls); do
    rc=0; why="$(poll_probe "$url")" || rc=$?
    [ "$rc" = 1 ] && printf '%s %s\n' "$why" "$url" >> "$file.failing"
  done
  (
    while :; do
      for url in $(live_urls); do
        rc=0; why="$(poll_probe "$url")" || rc=$?
        case "$rc" in
          2) printf '%s retried %s, then 200 %s\n' "$(date -u +%H:%M:%S)" "$why" "$url" >> "$file" ;;
          1) printf '%s %s %s\n' "$(date -u +%H:%M:%S)" "$why" "$url" >> "$file" ;;
        esac
      done
      sleep 0.5
    done
  ) > /dev/null 2>&1 < /dev/null &
  echo $! > "$file.pid"
  say "polling the live hosts; stop with poll-stop"
  if [ -s "$file.failing" ]; then say "the live hosts were not answering before the change; their failures will be listed, and will not fail the run: $(tr '\n' ';' < "$file.failing" | sed 's/;\$//')"; fi
}

poll_stop() {
  local file="${1:-}" pid failing="" hard retried
  [ -n "$file" ] && [ -f "$file.pid" ] || usage
  pid="$(cat "$file.pid")"
  kill "$pid" 2>/dev/null || true
  wait "$pid" 2>/dev/null || true
  rm -f "$file.pid"
  [ -s "$file.failing" ] && failing=1
  rm -f "$file.failing"
  if [ -s "$file" ]; then
    cat "$file"
    hard="$(grep -c -v ' retried 000 ' "$file" || true)"
    retried="$(grep -c ' retried 000 ' "$file" || true)"
    if [ "$hard" -gt 0 ]; then
      if [ -n "$failing" ]; then
        say "the live hosts failed $hard request(s) while the stack changed, and they were failing before it; the smokes on the live hosts tell whether they answer now"
      else
        die "the live hosts failed $hard request(s) while the stack changed"
      fi
    elif [ "$retried" -gt 0 ]; then
      say "warning: $retried request(s) to the live hosts got no answer and answered at once when sent again, while the stack changed; Caddy drops a few connections at a reload that changes the server, an open issue: https://github.com/caddyserver/caddy/issues/8461"
    fi
  fi
  say "no request to the live hosts failed"
}

cmd="${1:-}"
[ "$#" -gt 0 ] && shift
case "$cmd" in
  verify-images) verify_images "$@" ;;
  ship) ship "$@" ;;
  app-env) app_env ;;
  remote) remote "$@" ;;
  pending) pending "$@" ;;
  dry-run) dry_run "$@" ;;
  smoke) smoke "$@" ;;
  poll-start) poll_start "$@" ;;
  poll-stop) poll_stop "$@" ;;
  fetch-backups) fetch_backups "$@" ;;
  *) usage ;;
esac
