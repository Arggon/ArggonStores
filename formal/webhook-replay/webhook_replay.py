from collections import deque
from dataclasses import dataclass, replace

WORKERS = ("w1", "w2")
MAX_CLOCK = 6
LEASE_SECONDS = 2
MAX_ATTEMPTS = 2
MAX_REQUEUES = 2


@dataclass(frozen=True)
class State:
    status: str
    payload: str
    lease: str
    owner: str
    lease_until: int
    retry: int
    requeues: int
    clock: int
    stolen: bool
    cosmetic_retry_reset: bool


INITIAL = State("none", "p1", "-", "-", 0, 0, 0, 0, False, False)


def delivery_key(payload):
    return "k1" if payload in ("p1", "p2") else "k2"


def add(s):
    if s.status != "none":
        return s
    return replace(s, status="Pending", payload="p1")


def requeue(s, use_delivery_key):
    incoming = "p2" if s.payload == "p1" else "p1"
    if use_delivery_key:
        if delivery_key(s.payload) == delivery_key(incoming):
            return s
        return replace(s, payload=incoming)
    if s.status not in ("Processed", "Processing"):
        return s
    count = min(s.requeues + 1, MAX_REQUEUES + 1)
    if s.status == "Processing":
        return replace(
            s,
            lease="-",
            owner="-",
            lease_until=0,
            retry=0,
            requeues=count,
            payload=incoming,
            stolen=True,
        )
    return replace(
        s,
        status="Pending",
        lease="-",
        owner="-",
        lease_until=0,
        retry=0,
        requeues=count,
        payload=incoming,
        cosmetic_retry_reset=s.retry > 0,
    )


def claim(s, worker):
    fresh_processing = s.status == "Processing" and s.clock < s.lease_until
    if s.status == "Pending":
        return replace(
            s,
            status="Processing",
            lease=worker,
            owner=worker,
            lease_until=s.clock + LEASE_SECONDS,
        )
    if s.status == "Processing" and not fresh_processing:
        return replace(
            s,
            lease=worker,
            owner=worker,
            lease_until=s.clock + LEASE_SECONDS,
        )
    return s


def save_outcome(s, outcome):
    if s.status != "Processing" or s.lease == "-" or s.clock >= s.lease_until:
        return s
    if outcome == "Processed":
        return replace(s, status="Processed", lease="-", owner="-", lease_until=0)
    next_retry = min(s.retry + 1, MAX_ATTEMPTS)
    if next_retry >= MAX_ATTEMPTS:
        return replace(s, status="Failed", retry=next_retry, lease="-", owner="-", lease_until=0)
    return replace(s, status="Pending", retry=next_retry, lease="-", owner="-", lease_until=0)


def clock_tick(s):
    if s.clock >= MAX_CLOCK:
        return s
    return replace(s, clock=s.clock + 1)


def actions(use_delivery_key):
    yield "AddAsync", lambda s: add(s)
    yield "RequeueOnNewDeliveryAsync", lambda s: requeue(s, use_delivery_key)
    for worker in WORKERS:
        yield f"ClaimPendingAsync({worker})", lambda s, w=worker: claim(s, w)
    yield "SaveOutcomeAsync(Processed)", lambda s: save_outcome(s, "Processed")
    yield "SaveOutcomeAsync(Failed)", lambda s: save_outcome(s, "Failed")
    yield "ClockTick", lambda s: clock_tick(s)


def violations(s):
    found = []
    if s.requeues > MAX_REQUEUES:
        found.append("RequeueCap")
    if s.cosmetic_retry_reset:
        found.append("NoCosmeticRetryReset")
    if s.stolen:
        found.append("NoLeaseSteal")
    if s.status == "Processing" and s.clock < s.lease_until and s.lease != s.owner:
        found.append("SingleLeaseOwner")
    return found


def explore(use_delivery_key):
    steps = list(actions(use_delivery_key))
    seen = {INITIAL: None}
    queue = deque([INITIAL])
    while queue:
        state = queue.popleft()
        for name, step in steps:
            nxt = step(state)
            if nxt == state or nxt in seen:
                continue
            seen[nxt] = (state, name)
            queue.append(nxt)
            broken = violations(nxt)
            if broken:
                path = []
                cursor = nxt
                while seen[cursor] is not None:
                    parent, label = seen[cursor]
                    path.append(label)
                    cursor = parent
                return sorted(set(broken)), list(reversed(path)), len(seen)
    return [], [], len(seen)


def main():
    current_bad, current_path, current_states = explore(True)
    broken_bad, broken_path, broken_states = explore(False)
    if current_bad:
        print(f"FAIL current model violates {', '.join(current_bad)}: {' -> '.join(current_path)}")
        return 1
    if not broken_bad:
        print("FAIL broken variant is not caught: the model proves nothing")
        return 1
    print(f"PASS current model: {current_states} reachable states, no invariant violated")
    print(f"PASS replay: broken variant violates {', '.join(broken_bad)} in {len(broken_path)} steps")
    print(" -> ".join(broken_path))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
