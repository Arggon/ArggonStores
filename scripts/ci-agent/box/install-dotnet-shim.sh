#!/usr/bin/env bash
# Install (or --uninstall) the dotnet heavy shim as ~/.local/bin/dotnet. Idempotent.
# Box only: never run this inside the ADO agent container.
set -euo pipefail
src="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/dotnet-heavy-shim"
bindir="${DOTNET_SHIM_BINDIR:-$HOME/.local/bin}"
dst="$bindir/dotnet"
marker="dotnet-heavy-shim"

if [ "${1:-}" = "--uninstall" ]; then
  if [ -e "$dst" ] && grep -q "$marker" "$dst" 2>/dev/null; then rm -f "$dst"; echo "removed $dst"
  else echo "nothing to remove at $dst"; fi
  exit 0
fi
if [ -e "$dst" ] && ! grep -q "$marker" "$dst" 2>/dev/null; then
  echo "refusing: $dst exists and is not the shim" >&2; exit 1
fi
mkdir -p "$bindir"
install -m 0755 "$src" "$dst.tmp" && mv -f "$dst.tmp" "$dst"
echo "installed $dst"
case ":$PATH:" in *":$bindir:"*) ;; *) echo "warning: $bindir is not on PATH" >&2 ;; esac
