#!/usr/bin/env bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

out="$(bash "$ROOT/scripts/ci/check-webhook-replay.sh")"
grep -q '^PASS current model' <<<"$out" || { echo "FAIL: current model did not pass" >&2; exit 1; }
grep -q '^PASS replay:' <<<"$out" || { echo "FAIL: broken variant was not caught" >&2; exit 1; }
grep -q 'NoLeaseSteal' <<<"$out" || { echo "FAIL: past lease-steal bug was not named" >&2; exit 1; }
grep -q 'AddAsync -> ClaimPendingAsync(w1) -> RequeueOnNewDeliveryAsync' <<<"$out" \
  || { echo "FAIL: counterexample is not the past replay path" >&2; exit 1; }

cp "$ROOT/formal/webhook-replay/webhook_replay.py" "$TMP/webhook_replay.py"
python3 -I - "$TMP/webhook_replay.py" <<'PY'
import sys
path = sys.argv[1]
with open(path, encoding="utf-8") as handle:
    text = handle.read()
old = "    if use_delivery_key:\n        if delivery_key(s.payload) == delivery_key(incoming):\n            return s\n        return replace(s, payload=incoming)\n"
if old not in text:
    raise SystemExit("mutation target missing")
with open(path, "w", encoding="utf-8") as handle:
    handle.write(text.replace(old, ""))
PY
if python3 "$TMP/webhook_replay.py" >/dev/null 2>&1; then
  echo "FAIL: removing the delivery-key guard did not fail the check" >&2
  exit 1
fi

python3 -I - "$ROOT/formal/webhook-replay/webhook_replay.py" <<'PY'
import importlib.util
import sys

spec = importlib.util.spec_from_file_location("model", sys.argv[1])
model = importlib.util.module_from_spec(spec)
spec.loader.exec_module(model)
reached = {model.INITIAL}
queue = [model.INITIAL]
violated = set()
steps = list(model.actions(False))
while queue:
    state = queue.pop(0)
    violated.update(model.violations(state))
    for _, step in steps:
        nxt = step(state)
        if nxt != state and nxt not in reached:
            reached.add(nxt)
            queue.append(nxt)
want = {"NoCosmeticRetryReset", "NoLeaseSteal", "RequeueCap"}
if violated != want:
    raise SystemExit(f"expected {sorted(want)} reachable, got {sorted(violated)}")
PY

echo "webhook replay: current model green, all three invariants reachable in the past bug, guard mutation caught"
