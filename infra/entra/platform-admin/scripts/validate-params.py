#!/usr/bin/env python3
"""Offline param gate for PlatformAdmin Entra templates (Security P2-3).

Fails if Staging/Production webRedirectUris contain localhost / 127.0.0.1,
or if allowTenantApply is true in a checked-in-style params file.
Does not call Azure / Graph.
"""
from __future__ import annotations

import json
import sys
from pathlib import Path


def main(path: Path) -> int:
    data = json.loads(path.read_text(encoding="utf-8"))
    params = data.get("parameters") or {}
    tier = (params.get("deploymentTier") or {}).get("value", "Development")
    uris = (params.get("webRedirectUris") or {}).get("value") or []
    allow = (params.get("allowTenantApply") or {}).get("value", False)

    errors: list[str] = []
    if allow is True:
        errors.append("allowTenantApply must be false in committed / example params (Gonzalo OK gate)")

    if tier not in ("Development", "Staging", "Production"):
        errors.append(f"deploymentTier must be Development|Staging|Production, got {tier!r}")

    if tier in ("Staging", "Production"):
        for uri in uris:
            low = str(uri).lower()
            if "localhost" in low or "127.0.0.1" in low:
                errors.append(f"{tier} forbids localhost/loopback redirect: {uri}")
            if not low.startswith("https://"):
                errors.append(f"{tier} redirect must be https: {uri}")

    if errors:
        print(f"FAIL {path}:", file=sys.stderr)
        for e in errors:
            print(f"  - {e}", file=sys.stderr)
        return 1
    print(f"OK {path} (tier={tier}, redirects={len(uris)}, allowTenantApply={allow})")
    return 0


if __name__ == "__main__":
    if len(sys.argv) != 2:
        print(f"usage: {sys.argv[0]} <params.json>", file=sys.stderr)
        sys.exit(2)
    sys.exit(main(Path(sys.argv[1])))
