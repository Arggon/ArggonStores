#!/usr/bin/env bash


















































set -euo pipefail
set +x

mode="${1:-}"
case "$mode" in apply|list|verify) ;; *) echo "usage: $0 apply|list|verify" >&2; exit 2 ;; esac

DOTNET="${DOTNET:-dotnet}"
EF_PROJECT="src/api/ArggonStores.Infrastructure"
EF_STARTUP="src/api/ArggonStores.Api"

AZ="${AZ:-az}"
: "${AZURE_RESOURCE_GROUP:?AZURE_RESOURCE_GROUP must be set}"
PG_SERVER="${PG_SERVER:-postgres-cl-arggonstores}"
PG_DATABASE="${PG_DATABASE:-stores}"


if ! [[ "$PG_SERVER" =~ ^[a-z0-9-]+$ ]]; then
  echo "##vso[task.logissue type=error]PG_SERVER is invalid: use the Azure server name (lowercase letters, digits, '-')." >&2
  exit 2
fi
if ! [[ "$PG_DATABASE" =~ ^[A-Za-z0-9_]+$ ]]; then
  echo "##vso[task.logissue type=error]PG_DATABASE is invalid: use letters, digits or '_'." >&2
  exit 2
fi
MIGRATION_LOCK_TIMEOUT="${MIGRATION_LOCK_TIMEOUT:-5s}"
MIGRATION_COMMAND_TIMEOUT="${MIGRATION_COMMAND_TIMEOUT:-900}"
if ! [[ "$MIGRATION_LOCK_TIMEOUT" =~ ^[0-9]+(ms|s|min)?$ ]]; then
  echo "##vso[task.logissue type=error]MIGRATION_LOCK_TIMEOUT is invalid: use a Postgres duration like 5s, 500ms or 2min (0 = no lock_timeout)." >&2
  exit 2
fi
if ! [[ "$MIGRATION_COMMAND_TIMEOUT" =~ ^[0-9]+$ ]]; then
  echo "##vso[task.logissue type=error]MIGRATION_COMMAND_TIMEOUT is invalid: use whole seconds (default 900; 0 = no command timeout)." >&2
  exit 2
fi
MIGRATION_TARGET="${MIGRATION_TARGET:-}"
case "$MIGRATION_TARGET" in latest|'$('*')') MIGRATION_TARGET="" ;; esac
if [ -n "$MIGRATION_TARGET" ]; then
  if ! [[ "$MIGRATION_TARGET" =~ ^[0-9]{14}_[A-Za-z0-9_]+$ ]]; then
    echo "##vso[task.logissue type=error]MIGRATION_TARGET is invalid: use a migration ID like 20261022142715_Name (digits, '_', letters), or latest." >&2
    exit 2
  fi
  if [ ! -f "$EF_PROJECT/Migrations/$MIGRATION_TARGET.cs" ]; then
    echo "##vso[task.logissue type=error]MIGRATION_TARGET is not a migration in this commit ($EF_PROJECT/Migrations)." >&2
    exit 2
  fi
fi




neutralize() { sed -u 's/##\([vV][sS][oO]\)/#~#\1/g; s/##\[/#~#[/g'; }

mask() { if [ "${TF_BUILD:-}" = "True" ]; then echo "##vso[task.setsecret]$1"; fi; }



prod_connection() {
  local token oid user
  if ! token="$("$AZ" account get-access-token --resource-type oss-rdbms --query accessToken -o tsv 2>/dev/null)" || [ -z "$token" ]; then
    echo "##vso[task.logissue type=error]Could not get an Entra token for Postgres (az account get-access-token --resource-type oss-rdbms); deploy stopped." >&2
    exit 3
  fi
  mask "$token"
  oid="$(cut -d. -f2 <<<"$token" | tr '_-' '/+' | { b="$(cat)"; while [ $(( ${#b} % 4 )) -ne 0 ]; do b="$b="; done; printf '%s' "$b"; } | base64 -d 2>/dev/null | jq -r '.oid // empty' 2>/dev/null || true)"
  [ -n "$oid" ] || { echo "##vso[task.logissue type=error]Entra token has no oid claim; deploy stopped." >&2; exit 3; }
  user="$("$AZ" postgres flexible-server microsoft-entra-admin list -g "$AZURE_RESOURCE_GROUP" -s "$PG_SERVER" \
           --query "[?objectId=='$oid'].principalName | [0]" -o tsv 2>/dev/null || true)"
  if [ -z "$user" ] || [ "$user" = "None" ]; then
    echo "##vso[task.logissue type=error]The deploy service principal (objectId $oid) is not a Microsoft Entra admin on $PG_SERVER; deploy stopped (docs/runbooks/migrate-before-deploy.md)." >&2
    exit 3
  fi
  echo "Postgres Entra sign-in as $user on $PG_SERVER/$PG_DATABASE (lock_timeout=$MIGRATION_LOCK_TIMEOUT, command timeout ${MIGRATION_COMMAND_TIMEOUT}s; 0 = none)" | neutralize
  local conn="Host=$PG_SERVER.postgres.database.azure.com;Port=5432;Database=$PG_DATABASE;Username=$user;Password=$token;SSL Mode=Require;Command Timeout=$MIGRATION_COMMAND_TIMEOUT;Options=-c lock_timeout=$MIGRATION_LOCK_TIMEOUT"
  mask "$conn"
  
  
  export ConnectionStrings__DefaultConnection="$conn"
}



expected_last_migration() {
  find "$EF_PROJECT/Migrations" -maxdepth 1 -name '[0-9]*_*.cs' ! -name '*.Designer.cs' -printf '%f\n' 2>/dev/null \
    | sed 's/\.cs$//' | grep -E '^[0-9]{14}_[A-Za-z0-9_]+$' | sort | tail -n 1
}

"$DOTNET" tool restore >/dev/null





echo "== Restore packages for EF project and startup ($EF_STARTUP)"
"$DOTNET" restore "$EF_STARTUP" --verbosity minimal



read_history() {
  local out rc
  out="$(mktemp)"
  set +e
  "$DOTNET" ef migrations list -p "$EF_PROJECT" -s "$EF_STARTUP" --no-color >"$out" 2>&1
  rc=$?
  set -e
  
  
  
  if [ "$rc" -ne 0 ] || grep -qiE 'Pending status not shown|unable to connect|error occurred (while )?accessing the database|could not connect' "$out"; then
    rm -f "$out"; echo "##vso[task.logissue type=error]Could not read applied migrations from prod (EF migrations list exit $rc)." >&2; exit 1
  fi
  ids="$(grep -oE '^[0-9]{14}_[A-Za-z0-9_]+( \((Pending|Applied)\))?' "$out" || true)"; rm -f "$out"
  last_applied="$(grep -v '(Pending)' <<<"$ids" | sed 's/ (Applied)$//' | grep -E '^[0-9]{14}_' | sort | tail -n 1 || true)"
}

if [ "$mode" = "verify" ]; then
  expected="$(expected_last_migration)"
  [ -n "$expected" ] || { echo "##vso[task.logissue type=error]No migrations found under $EF_PROJECT/Migrations." >&2; exit 1; }
  prod_connection
  read_history
  if [ -n "$MIGRATION_TARGET" ]; then
    
    pending="$(grep '(Pending)' <<<"$ids" | sed 's/ (Pending)$//' | awk -v t="$MIGRATION_TARGET" '$0 <= t' | grep -c . || true)"
    later="$(grep '(Pending)' <<<"$ids" | sed 's/ (Pending)$//' | awk -v t="$MIGRATION_TARGET" '$0 > t' | grep -c . || true)"
    echo "Expected last migration (target):      $MIGRATION_TARGET"
    echo "Last applied migration (prod):         ${last_applied:-none}"
    echo "Pending after the target (allowed):    $later"
    if [ "$pending" != "0" ]; then
      echo "##vso[task.logissue type=error]$pending migration(s) up to the target still pending in prod after apply." >&2; exit 1
    fi
    if [ "$last_applied" != "$MIGRATION_TARGET" ]; then
      echo "##vso[task.logissue type=error]Last applied migration in prod does not match MIGRATION_TARGET." >&2; exit 1
    fi
    echo "Migration history check passed (target)"
    exit 0
  fi
  pending="$(grep -c '(Pending)' <<<"$ids" || true)"
  echo "Expected last migration (this commit): $expected"
  echo "Last applied migration (prod):         ${last_applied:-none}"
  if [ "$pending" != "0" ]; then
    echo "##vso[task.logissue type=error]$pending migration(s) still pending in prod after apply." >&2; exit 1
  fi
  if [ "$last_applied" != "$expected" ]; then
    echo "##vso[task.logissue type=error]Last applied migration in prod does not match this commit's newest migration." >&2; exit 1
  fi
  echo "Migration history check passed"
  exit 0
fi

if [ "$mode" = "list" ]; then
  
  
  
  
  exp_pending=""; exp_applied=""; exp_src=""; exp_waves=""
  
  for v in EXPECTED_PENDING EXPECTED_LAST_APPLIED EXPECTED_PENDING_FILE; do
    case "${!v:-}" in '$('*')') printf -v "$v" '%s' "" ;; esac
  done
  EXPECTED_PENDING_FILE="${EXPECTED_PENDING_FILE:-}"
  [ -n "$EXPECTED_PENDING_FILE" ] || { [ ! -f release/expected-pending.txt ] || EXPECTED_PENDING_FILE=release/expected-pending.txt; }
  if [ -n "${EXPECTED_PENDING:-}" ]; then
    exp_pending="$(tr -s ' \t' '\n\n' <<<"$EXPECTED_PENDING" | sed '/^$/d')"; exp_src="EXPECTED_PENDING"
    
    exp_waves="$(sed -n 's/^wave://p' <<<"$exp_pending")"; exp_pending="$(grep -v '^wave:' <<<"$exp_pending" || true)"
  elif [ -n "$EXPECTED_PENDING_FILE" ]; then
    [ -f "$EXPECTED_PENDING_FILE" ] || { echo "##vso[task.logissue type=error]EXPECTED_PENDING_FILE does not exist." >&2; exit 2; }
    
    exp_pending="$(sed 's/#.*//; s/[[:space:]]*$//; s/^[[:space:]]*//' "$EXPECTED_PENDING_FILE" | grep -v '^applied:' | grep -v '^wave:' | sed '/^$/d' || true)"
    exp_waves="$(sed 's/#.*//; s/[[:space:]]*$//; s/^[[:space:]]*//' "$EXPECTED_PENDING_FILE" | sed -n 's/^wave:[[:space:]]*//p')"
    exp_applied="$(sed -n 's/^[[:space:]]*applied:[[:space:]]*\([^[:space:]#]*\).*/\1/p' "$EXPECTED_PENDING_FILE" | tail -n 1)"
    exp_src="$EXPECTED_PENDING_FILE"
  fi
  [ -z "${EXPECTED_LAST_APPLIED:-}" ] || exp_applied="$EXPECTED_LAST_APPLIED"
  idre='^[0-9]{14}_[A-Za-z0-9_]+$'
  for id in $exp_pending $exp_applied $exp_waves; do
    [[ "$id" =~ $idre ]] || { echo "##vso[task.logissue type=error]Expected migration list is invalid: IDs look like 20261022142715_Name (digits, '_', letters)." >&2; exit 2; }
  done
  
  
  
  wave=""
  if [ -n "$MIGRATION_TARGET" ] && [ -z "$exp_src" ]; then
    echo "##vso[task.logissue type=error]A target run (migrateOnly + migrationTarget) needs the release's expected pending list: set EXPECTED_PENDING and EXPECTED_LAST_APPLIED at queue time, or commit release/expected-pending.txt. Deploy stopped before sign-in." >&2
    exit 2
  fi
  if [ -n "$MIGRATION_TARGET" ]; then
    wave=1
    [ -n "$exp_applied" ] || { echo "##vso[task.logissue type=error]A target run's expected list needs the release head: an 'applied:' line in the file, or EXPECTED_LAST_APPLIED." >&2; exit 2; }
    exp_full="$(printf '%s\n' "$exp_applied" $exp_pending)"
    LC_ALL=C sort -C -u <<<"$exp_full" || { echo "##vso[task.logissue type=error]Expected migration list is invalid for a target run: the head and IDs must be unique and in ascending order." >&2; exit 2; }
    grep -qxF -- "$MIGRATION_TARGET" <<<"$exp_pending" || { echo "##vso[task.logissue type=error]MIGRATION_TARGET is not in the release's expected pending list ($exp_src); deploy stopped." >&2; exit 2; }
    
    
    [ -n "$exp_waves" ] || { echo "##vso[task.logissue type=error]A target run's expected list needs its wave boundaries ('wave: <id>' lines, or 'wave:<id>' tokens in EXPECTED_PENDING); deploy stopped before sign-in." >&2; exit 2; }
    LC_ALL=C sort -C -u <<<"$exp_waves" || { echo "##vso[task.logissue type=error]Wave boundaries must be unique and in ascending order." >&2; exit 2; }
    while read -r w; do grep -qxF -- "$w" <<<"$exp_pending" || { echo "##vso[task.logissue type=error]A wave boundary is not on the expected pending list; deploy stopped." >&2; exit 2; }; done <<<"$exp_waves"
    [ "$(tail -n 1 <<<"$exp_waves")" = "$(tail -n 1 <<<"$exp_pending")" ] || { echo "##vso[task.logissue type=error]The last expected pending migration must be a wave boundary (the last wave's head)." >&2; exit 2; }
    grep -qxF -- "$MIGRATION_TARGET" <<<"$exp_waves" || { echo "##vso[task.logissue type=error]MIGRATION_TARGET is not a wave boundary of the release list: target the next wave's head only; deploy stopped before sign-in." >&2; exit 2; }
    wave_start="$(awk -v t="$MIGRATION_TARGET" '$0 < t' <<<"$exp_waves" | tail -n 1)"; wave_start="${wave_start:-$exp_applied}"
  fi

  prod_connection
  echo "== Migrations against prod (read-only; EF marks pending ones '(Pending)')"
  if [ -n "${EF_BUNDLE_DIR:-}" ]; then ldir="$EF_BUNDLE_DIR"; else ldir="$(mktemp -d)"; trap 'rm -rf "$ldir"' EXIT; fi
  llog="$ldir/migrations-list.log"
  set +e
  "$DOTNET" ef migrations list -p "$EF_PROJECT" -s "$EF_STARTUP" --no-color 2>&1 | neutralize | tee "$llog"
  rc=${PIPESTATUS[0]}
  set -e
  [ "$rc" -eq 0 ] || { echo "##vso[task.logissue type=error]EF migrations list failed (exit $rc)." >&2; exit 1; }
  
  
  if grep -qE 'Pending status not shown|An error occurred while accessing the database' "$llog"; then
    echo "##vso[task.logissue type=error]EF could not read the prod migration history (database unreachable or sign-in failed); the pending list is unknown. Deploy stopped." >&2
    exit 1
  fi
  got_pending="$(sed -nE 's/^([0-9]{14}_[A-Za-z0-9_]+) \(Pending\)$/\1/p' "$llog")"
  got_applied="$(sed -nE 's/^([0-9]{14}_[A-Za-z0-9_]+)$/\1/p' "$llog" | tail -n 1)"
  if [ -z "$exp_src" ] && [ -z "$exp_applied" ]; then
    echo "##vso[task.logissue type=warning]No expected pending list (EXPECTED_PENDING / EXPECTED_PENDING_FILE): the list above was not compared."
    exit 0
  fi
  bad=0
  if [ -n "$wave" ]; then
    
    
    start="$(grep -nxF -- "${got_applied:-none}" <<<"$exp_full" | head -n 1 | cut -d: -f1 || true)"
    tpos="$(grep -nxF -- "$MIGRATION_TARGET" <<<"$exp_full" | head -n 1 | cut -d: -f1)"
    spos="$(grep -nxF -- "$wave_start" <<<"$exp_full" | head -n 1 | cut -d: -f1)"
    
    
    if [ -n "$start" ] && [ "$start" -lt "$spos" ]; then
      echo "Prod last applied ${got_applied}; this target's wave starts after $wave_start (target $MIGRATION_TARGET)." | neutralize
      echo "##vso[task.logissue type=error]MIGRATION_TARGET skips a wave: prod has not reached $wave_start yet. Queue the next wave boundary only; nothing applied." >&2
      exit 2
    fi
    
    
    resumed=""; [ -z "$start" ] || [ "$start" -le "$spos" ] || [ "$start" -ge "$tpos" ] || resumed=1
    if [ -z "$start" ] || [ "$start" -ge "$tpos" ]; then
      bad=1; exp_pending="$(tail -n +2 <<<"$exp_full")"
    else
      exp_pending="$(tail -n +"$((start + 1))" <<<"$exp_full")"; exp_applied="$got_applied"
      [ "$got_pending" = "$exp_pending" ] || bad=1
    fi
    if [ "$bad" = 1 ]; then
      { echo "Release list ($exp_src): head $(head -n 1 <<<"$exp_full"), $(($(wc -l <<<"$exp_full") - 1)) migrations; target $MIGRATION_TARGET"
        echo "Actual pending (in order):"; printf '  %s\n' $got_pending; echo "Actual last applied: ${got_applied:-(none)}"
        if [ -z "$start" ]; then echo "Actual last applied is not on the release list."
        elif [ "$start" -ge "$tpos" ]; then echo "The target is already applied (prod is at or past it): nothing to do for this wave; queue the next boundary."
        else echo "Expected pending after the actual last applied (in order):"; printf '  %s\n' $exp_pending; fi
      } | neutralize
      echo "##vso[task.logissue type=error]Pending prod migrations do not match the release's expected list for this wave; deploy stopped." >&2
      exit 1
    fi
    [ -z "$resumed" ] || echo "Resuming a partly applied wave: prod is at $got_applied, after the wave start $wave_start and before the target $MIGRATION_TARGET (same target; finish this wave only)." | neutralize
    echo "Pending migrations match the release list for this wave: start $got_applied, $(wc -w <<<"$exp_pending" | tr -d ' ') pending, $(awk -v t="$MIGRATION_TARGET" '$0 <= t' <<<"$exp_pending" | grep -c .) up to the target $MIGRATION_TARGET" | neutralize
    exit 0
  fi
  if [ -n "$exp_src" ] && [ "$got_pending" != "$exp_pending" ]; then bad=1; fi
  if [ -n "$exp_applied" ] && [ "$got_applied" != "$exp_applied" ]; then bad=1; fi
  if [ "$bad" = 1 ]; then
    { echo "Expected pending (in order):"; printf '  %s\n' $exp_pending; echo "Actual pending (in order):"; printf '  %s\n' $got_pending
      echo "Expected last applied: ${exp_applied:-(not checked)}"; echo "Actual last applied: ${got_applied:-(none)}"; } | neutralize
    echo "##vso[task.logissue type=error]Pending prod migrations do not match the release's expected list; deploy stopped." >&2
    exit 1
  fi
  echo "Pending migrations match the expected list ($(wc -w <<<"$exp_pending" | tr -d ' ') pending; last applied ${got_applied:-none})" | neutralize
  exit 0
fi

if [ -n "${EF_BUNDLE_DIR:-}" ]; then dir="$EF_BUNDLE_DIR"; else dir="$(mktemp -d)"; trap 'rm -rf "$dir"' EXIT; fi
bundle="$dir/efbundle"
echo "== Build EF migrations bundle (self-contained linux-x64)"

ConnectionStrings__DefaultConnection="Host=build.invalid;Database=stores" "$DOTNET" ef migrations bundle -p "$EF_PROJECT" -s "$EF_STARTUP" \
  --self-contained -r linux-x64 --configuration Release -o "$bundle" --force --no-color
[ -x "$bundle" ] || { echo "EF bundle was not produced at $bundle" >&2; exit 1; }

echo "== Apply EF migrations bundle to prod${MIGRATION_TARGET:+ (up to target $MIGRATION_TARGET)}"
prod_connection
target_arg=()
if [ -n "$MIGRATION_TARGET" ]; then
  
  
  read_history
  if ! grep -qxF "$MIGRATION_TARGET (Pending)" <<<"$ids" && [ "$last_applied" != "$MIGRATION_TARGET" ]; then
    echo "##vso[task.logissue type=error]MIGRATION_TARGET is already applied and later migrations are applied too: applying it would roll prod back. Nothing applied." >&2
    exit 1
  fi
  target_arg=("$MIGRATION_TARGET")
fi



blog="$dir/bundle.log"
set +e
"$bundle" "${target_arg[@]}" --no-color 2>&1 | neutralize | tee "$blog"
rc=${PIPESTATUS[0]}
set -e
if [ "$rc" -ne 0 ]; then
  if grep -qE '55P03' "$blog"; then
    echo "##vso[task.logissue type=error]A migration hit lock_timeout ($MIGRATION_LOCK_TIMEOUT): another session holds a lock it needs. Nothing past the failing step was applied. Find the blocker in pg_stat_activity, then re-run (docs/runbooks/migrate-before-deploy.md#timeouts)." >&2
  elif grep -qE '57014|System\.TimeoutException' "$blog"; then
    echo "##vso[task.logissue type=error]A migration exceeded the ${MIGRATION_COMMAND_TIMEOUT}s command timeout (MIGRATION_COMMAND_TIMEOUT). Check for INVALID indexes, then re-run, raising MIGRATION_COMMAND_TIMEOUT (or 0) only for a known-long migration (docs/runbooks/migrate-before-deploy.md#timeouts)." >&2
  fi
  echo "##vso[task.logissue type=error]EF migrations bundle failed; deploy stopped. Re-run from a new process after checking for INVALID indexes (docs/runbooks/migrate-before-deploy.md)." >&2
  exit 1
fi
echo "EF migrations applied"
