#!/usr/bin/env bash
# Behaviour tests for scripts/ci-agent/box/dotnet-heavy-shim and install-dotnet-shim.sh.
# Hermetic: fake heavy + fake dotnet, no real SDK. Run: scripts/tests/dotnet-heavy-shim.test.sh [repo root]
set -uo pipefail
root="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
shim="$root/scripts/ci-agent/box/dotnet-heavy-shim"
inst="$root/scripts/ci-agent/box/install-dotnet-shim.sh"
pass=0; fail=0
tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT

cat > "$tmp/dotnet" <<'S'
#!/usr/bin/env bash
echo "REAL args=$* held=${HEAVY_LOCK_HELD:-} reuse=$MSBUILDDISABLENODEREUSE srv=$DOTNET_CLI_USE_MSBUILD_SERVER shared=$UseSharedCompilation"
S
# Fake heavy mirrors the real one: exports HEAVY_LOCK_HELD, then runs the command.
cat > "$tmp/heavy" <<'S'
#!/usr/bin/env bash
echo "HEAVY"; [ -n "${HEAVY_LOCK_HELD:-}" ] && echo "NESTED"
export HEAVY_LOCK_HELD=1; exec flock "$DOTNET_SHIM_LOCK" "$@"
S
chmod +x "$tmp/dotnet" "$tmp/heavy"; : > "$tmp/lock"

run() { out="$(env -u HEAVY_LOCK_HELD -u MSBUILDDISABLENODEREUSE DOTNET_SHIM_REAL="$tmp/dotnet" DOTNET_SHIM_HEAVY="$tmp/heavy" DOTNET_SHIM_LOCK="$tmp/lock" "$@" 2>&1)"; rc=$?; }
check() { if eval "$2"; then pass=$((pass+1)); echo "ok   $1"; else fail=$((fail+1)); echo "FAIL $1"; printf '%s\n' "$out" | sed 's/^/     /'; fi; }

for s in build test format publish pack run msbuild restore clean; do
  run "$shim" "$s" -c Release
  check "$s routes through heavy" '[ $rc = 0 ] && grep -q "^HEAVY" <<<"$out" && grep -q "REAL args=$s -c Release held=1" <<<"$out"'
done
run "$shim" -d build
check "subcommand found after host option (-d)" 'grep -q "^HEAVY" <<<"$out"'
for s in --version --info --list-sdks new tool; do
  run "$shim" "$s"
  check "$s passes through" '[ $rc = 0 ] && ! grep -q HEAVY <<<"$out" && grep -q "REAL args=$s" <<<"$out"'
done
run "$shim"
check "no args passes through" '! grep -q HEAVY <<<"$out" && grep -q "REAL args= " <<<"$out"'
run "$shim" info
check "no-reuse env always forced" 'grep -q "reuse=1 srv=0 shared=false" <<<"$out"'
run HEAVY_LOCK_HELD=1 flock "$tmp/lock" "$shim" build
check "recursion guard: inside heavy runs real directly" '! grep -q HEAVY <<<"$out" && grep -q "REAL args=build" <<<"$out"'
# Nested: heavy -> shim -> (heavy again?) must not happen.
run "$tmp/heavy" "$shim" build
check "nested call under heavy does not re-enter heavy (and no false warning)" '! grep -q warning <<<"$out" && [ "$(grep -c HEAVY <<<"$out")" = 1 ] && ! grep -q NESTED <<<"$out"'
run DOTNET_SHIM_HEAVY="$tmp/missing" "$shim" build
check "no heavy: passthrough" '[ $rc = 0 ] && ! grep -q HEAVY <<<"$out" && grep -q "REAL args=build" <<<"$out"'
check "no heavy (ADO container): silent, no warning" '! grep -q warning <<<"$out"'
run DOTNET_SHIM_LOCK="$tmp/nolock" "$shim" build
check "heavy present, lock missing: passthrough + one-line warning" '! grep -q HEAVY <<<"$out" && grep -q "REAL args=build" <<<"$out" && [ "$(grep -c "warning: .*nolock missing" <<<"$out")" = 1 ]'
run DOTNET_SHIM_LOCK="$tmp/nolock" DOTNET_SHIM_HEAVY="$tmp/missing" "$shim" build
check "heavy and lock both missing: silent" '! grep -q warning <<<"$out"'
run DOTNET_SHIM_LOCK="$tmp/nolock" "$shim" --info
check "lock missing, light command: no warning" '! grep -q warning <<<"$out"'
run HEAVY_LOCK_HELD=1 "$shim" build
check "inherited HEAVY_LOCK_HELD with no holder: warns, runs real" 'grep -q "warning: HEAVY_LOCK_HELD is set but" <<<"$out" && grep -q "REAL args=build" <<<"$out" && ! grep -q "^HEAVY" <<<"$out"'
out="$(env -u MSBUILDDISABLENODEREUSE HEAVY_LOCK_HELD=1 DOTNET_SHIM_REAL="$tmp/dotnet" DOTNET_SHIM_HEAVY="$tmp/heavy" DOTNET_SHIM_LOCK="$tmp/lock" flock "$tmp/lock" "$shim" build 2>&1)"; rc=$?
check "HEAVY_LOCK_HELD with real holder: no warning, no deadlock" '[ $rc = 0 ] && ! grep -q warning <<<"$out" && grep -q "REAL args=build" <<<"$out"'
for o in "--roll-forward Major" "--additionalprobingpath /p" "--depsfile x.deps.json" "--runtimeconfig x.json" "--fx-version 10.0.0"; do
  run "$shim" $o build
  check "value host option skipped: $o build -> heavy" 'grep -q "^HEAVY" <<<"$out"'
done
run "$shim" --roll-forward build app.dll
check "value of --roll-forward named like a subcommand is not the subcommand" '! grep -q "^HEAVY" <<<"$out"'
run "$shim" ./app.dll
check "running a dll passes through" '! grep -q HEAVY <<<"$out"'

# Fallback real dotnet lookup on PATH, skipping the shim itself.
mkdir -p "$tmp/bin" "$tmp/sdk"; cp "$shim" "$tmp/bin/dotnet"; cp "$tmp/dotnet" "$tmp/sdk/dotnet"
out="$(env -u HEAVY_LOCK_HELD DOTNET_SHIM_REAL="$tmp/none" DOTNET_SHIM_HEAVY="$tmp/missing" PATH="$tmp/bin:$tmp/sdk:/usr/bin:/bin" dotnet --info 2>&1)"; rc=$?
check "missing real path falls back to next dotnet on PATH" '[ $rc = 0 ] && grep -q "REAL args=--info" <<<"$out"'
out="$(env -u HEAVY_LOCK_HELD DOTNET_SHIM_REAL="$tmp/none" PATH="$tmp/bin:/usr/bin:/bin" dotnet --info 2>&1)"; rc=$?
check "no real dotnet anywhere: exit 127, no loop" '[ $rc = 127 ] && grep -q "no real dotnet" <<<"$out"'

# Repo copy of heavy keeps the contract the shim relies on.
h="$root/scripts/ci-agent/box/heavy"; out="$(cat "$h")"
check "repo heavy exports HEAVY_LOCK_HELD and flocks /tmp/heavy-build.lock" 'grep -q "export HEAVY_LOCK_HELD=1" "$h" && grep -q "flock /tmp/heavy-build.lock" "$h"'

# Installer
b="$tmp/inst"
out="$(DOTNET_SHIM_BINDIR="$b" bash "$inst" 2>&1)"; rc=$?
check "install creates shim" '[ $rc = 0 ] && [ -x "$b/dotnet" ] && cmp -s "$b/dotnet" "$shim"'
out="$(DOTNET_SHIM_BINDIR="$b" bash "$inst" 2>&1)"; rc=$?
check "install is idempotent" '[ $rc = 0 ] && cmp -s "$b/dotnet" "$shim"'
out="$(DOTNET_SHIM_BINDIR="$b" bash "$inst" --uninstall 2>&1)"; rc=$?
check "uninstall removes shim" '[ $rc = 0 ] && [ ! -e "$b/dotnet" ]'
out="$(DOTNET_SHIM_BINDIR="$b" bash "$inst" --uninstall 2>&1)"; rc=$?
check "uninstall twice is a no-op" '[ $rc = 0 ]'
echo "#!/bin/sh" > "$b/dotnet"
out="$(DOTNET_SHIM_BINDIR="$b" bash "$inst" 2>&1)"; rc=$?
check "install refuses to overwrite a non-shim dotnet" '[ $rc = 1 ] && [ "$(cat "$b/dotnet")" = "#!/bin/sh" ]'
out="$(DOTNET_SHIM_BINDIR="$b" bash "$inst" --uninstall 2>&1)"; rc=$?
check "uninstall leaves a non-shim dotnet alone" '[ -e "$b/dotnet" ]'

echo "passed=$pass failed=$fail"; [ "$fail" = 0 ]
