from collections import deque
from dataclasses import dataclass, replace
from pathlib import Path

WORKERS = ("w1", "w2")
INITIAL_STOCK = 3
QUANTITY = 1
SALE_SOURCE = Path(__file__).resolve().parents[2] / "src/api/ArggonStores.Domain/Entities/Sale.cs"
GUARD_TEXT = "if (Status != SaleStatus.Completed)"


@dataclass(frozen=True)
class State:
    db_status: str
    local: tuple
    stock: int
    restores: int
    movements: int
    saved: tuple
    restored: tuple
    late_void: bool


INITIAL = State("Completed", ("unread", "unread"), INITIAL_STOCK, 0, 0, (False, False), (False, False), False)


def source_guard_enabled():
    if not SALE_SOURCE.is_file():
        raise SystemExit(f"FAIL Sale.cs not found at {SALE_SOURCE}")
    return GUARD_TEXT in SALE_SOURCE.read_text(encoding="utf-8")


def put(values, worker, value):
    result = list(values)
    result[WORKERS.index(worker)] = value
    return tuple(result)


def read_sale(state, worker):
    if state.local[WORKERS.index(worker)] != "unread":
        return state
    seen = "completed" if state.db_status == "Completed" else "voided"
    return replace(state, local=put(state.local, worker, seen))


def void_in_memory(state, worker, guard_enabled):
    index = WORKERS.index(worker)
    phase = state.local[index]
    allowed = ("completed",) if guard_enabled else ("completed", "voided")
    if phase not in allowed:
        return state
    return replace(state, local=put(state.local, worker, "voiding"), late_void=state.late_void or phase == "voided")


def restore_stock(state, worker):
    index = WORKERS.index(worker)
    if state.local[index] != "voiding" or state.restored[index]:
        return state
    return replace(
        state,
        stock=state.stock + QUANTITY,
        restores=state.restores + 1,
        movements=state.movements + 1,
        restored=put(state.restored, worker, True),
    )


def save_sale(state, worker):
    index = WORKERS.index(worker)
    if state.local[index] != "voiding" or state.saved[index]:
        return state
    return replace(
        state,
        db_status="Voided",
        local=put(state.local, worker, "done"),
        saved=put(state.saved, worker, True),
    )


def actions(guard_enabled):
    for worker in WORKERS:
        yield f"ReadSale({worker})", lambda s, w=worker: read_sale(s, w)
        yield f"VoidInMemory({worker})", lambda s, w=worker: void_in_memory(s, w, guard_enabled)
        yield f"RestoreStock({worker})", lambda s, w=worker: restore_stock(s, w)
        yield f"SaveSale({worker})", lambda s, w=worker: save_sale(s, w)


def violations(state):
    found = []
    if state.restores > 1:
        found.append("NoDoubleRestore")
    if state.movements > 1:
        found.append("NoDoubleMovement")
    if state.late_void:
        found.append("VoidGuard")
    return found


def is_terminal(state):
    return all(phase in ("done", "voided") for phase in state.local)


def explore(guard_enabled):
    steps = list(actions(guard_enabled))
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
                return sorted(set(broken)), path_to(seen, nxt), len(seen)
    for state in seen:
        if not is_terminal(state):
            return ["NoDeadlock"], path_to(seen, state), len(seen)
    return [], [], len(seen)


def path_to(seen, state):
    result = []
    cursor = state
    while seen[cursor] is not None:
        parent, label = seen[cursor]
        result.append(label)
        cursor = parent
    return list(reversed(result))


def main():
    guard_enabled = source_guard_enabled()
    current_bad, current_path, current_states = explore(guard_enabled)
    broken_bad, broken_path, broken_states = explore(False)
    if not broken_bad:
        print("FAIL broken variant is not caught: the check proves nothing")
        return 1
    if current_bad:
        print(f"FINDING current model violates {', '.join(current_bad)}: {' -> '.join(current_path)}")
        print(f"CHECK broken variant violates {', '.join(broken_bad)}: {' -> '.join(broken_path)}")
        print(f"STATES current {current_states}, broken {broken_states}")
        return 1
    print(f"PASS current model: {current_states} reachable states, no invariant violated")
    print(f"PASS broken variant: {broken_states} states, violates {', '.join(broken_bad)} in {len(broken_path)} steps")
    print(" -> ".join(broken_path))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
