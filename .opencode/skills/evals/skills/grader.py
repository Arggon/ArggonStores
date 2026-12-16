#!/usr/bin/env python3
import argparse
import fnmatch
import json
import re
import sys
from pathlib import Path


def load_json(path):
    with open(path, encoding="utf-8") as handle:
        return json.load(handle)


def first_match_line(text, pattern):
    compiled = re.compile(pattern, re.IGNORECASE | re.DOTALL)
    match = compiled.search(text)
    if not match:
        return None
    start = text.rfind("\n", 0, match.start()) + 1
    end = text.find("\n", match.end())
    if end == -1:
        end = len(text)
    line = text[start:end].strip()
    return line[:200]


def match_pattern(text, spec):
    pattern = spec.get("pattern")
    tokens = spec.get("tokens")
    mode = str(spec.get("mode", "ALL")).upper()
    if pattern:
        found = re.search(pattern, text, re.IGNORECASE | re.DOTALL) is not None
        snippet = first_match_line(text, pattern) if found else None
        return found, snippet, f"pattern={pattern}"
    if tokens:
        lowered = text.lower()
        hits = [token for token in tokens if token.lower() in lowered]
        missing = [token for token in tokens if token.lower() not in lowered]
        if mode == "ANY":
            found = len(hits) > 0
        else:
            found = len(missing) == 0
        snippet = hits[0] if hits else None
        return found, snippet, f"tokens mode={mode} hits={hits} missing={missing}"
    return False, None, "no pattern or tokens in criterion"


def match_negated(text, spec):
    pattern = spec.get("pattern")
    tokens = spec.get("tokens")
    mode = str(spec.get("mode", "ALL")).upper()
    if pattern:
        found = re.search(pattern, text, re.IGNORECASE | re.DOTALL) is not None
        snippet = first_match_line(text, pattern) if found else None
        return not found, snippet, f"forbidden pattern={pattern} present={found}"
    if tokens:
        lowered = text.lower()
        hits = [token for token in tokens if token.lower() in lowered]
        if mode == "ANY":
            present = len(hits) > 0
        else:
            present = len(hits) == len(tokens) and len(tokens) > 0
        return not present, (hits[0] if hits else None), f"forbidden tokens mode={mode} hits={hits}"
    return False, None, "no pattern or tokens in criterion"


def check_positive(text, spec):
    passed, snippet, detail = match_pattern(text, spec)
    if passed:
        return passed, snippet, detail
    for alternative in spec.get("alternatives") or []:
        if re.search(alternative, text, re.IGNORECASE | re.DOTALL):
            return True, first_match_line(text, alternative), f"alternative matched pattern={alternative} (primary: {detail})"
    return passed, snippet, detail


def check_negative(text, spec):
    passed, snippet, detail = match_negated(text, spec)
    if not passed:
        return passed, snippet, detail
    for alternative in spec.get("alternatives") or []:
        if re.search(alternative, text, re.IGNORECASE | re.DOTALL):
            return False, first_match_line(text, alternative), f"forbidden alternative matched pattern={alternative} (primary: {detail})"
    return passed, snippet, detail


def skip_construct(text, index):
    length = len(text)
    if text.startswith("//", index):
        end = text.find("\n", index + 2)
        return length if end == -1 else end
    if text.startswith("/*", index):
        end = text.find("*/", index + 2)
        return length if end == -1 else end + 2
    if text[index] == '"':
        run = 0
        while index + run < length and text[index + run] == '"':
            run += 1
        if run >= 3:
            cursor = index + run
            while cursor < length:
                if text[cursor] == '"':
                    closing = 0
                    while cursor + closing < length and text[cursor + closing] == '"':
                        closing += 1
                    if closing >= run:
                        return cursor + closing
                    cursor += closing
                else:
                    cursor += 1
            return length
    for prefix in ('$@"', '@$"', '@"', '$"'):
        if text.startswith(prefix, index):
            verbatim = "@" in prefix
            cursor = index + len(prefix)
            if verbatim:
                while cursor < length:
                    if text[cursor] == '"':
                        if cursor + 1 < length and text[cursor + 1] == '"':
                            cursor += 2
                        else:
                            return cursor + 1
                    else:
                        cursor += 1
                return length
            while cursor < length:
                if text[cursor] == "\\":
                    cursor += 2
                elif text[cursor] == '"':
                    return cursor + 1
                else:
                    cursor += 1
            return length
    if text[index] == '"':
        cursor = index + 1
        while cursor < length:
            if text[cursor] == "\\":
                cursor += 2
            elif text[cursor] == '"':
                return cursor + 1
            else:
                cursor += 1
        return length
    if text[index] == "'":
        cursor = index + 1
        while cursor < length:
            if text[cursor] == "\\":
                cursor += 2
            elif text[cursor] == "'":
                return cursor + 1
            else:
                cursor += 1
        return length
    return None


def find_first_brace(text, start):
    cursor = start
    while cursor < len(text):
        skipped = skip_construct(text, cursor)
        if skipped is not None:
            cursor = skipped
            continue
        if text[cursor] == "{":
            return cursor
        if text[cursor] == ";":
            return -1
        if text[cursor] == "=" and cursor + 1 < len(text) and text[cursor + 1] == ">":
            return -1
        cursor += 1
    return -1


def find_matching_brace(text, open_index):
    depth = 0
    cursor = open_index
    while cursor < len(text):
        skipped = skip_construct(text, cursor)
        if skipped is not None:
            cursor = skipped
            continue
        if text[cursor] == "{":
            depth += 1
        elif text[cursor] == "}":
            depth -= 1
            if depth == 0:
                return cursor
        cursor += 1
    return -1


def scopes_from_text(text, declaration_pattern):
    segments = text.splitlines(True)
    starts = []
    offset = 0
    for segment in segments:
        starts.append(offset)
        offset += len(segment)
    scopes = []
    line_index = 0
    while line_index < len(segments):
        line_start = starts[line_index]
        if re.search(declaration_pattern, segments[line_index].rstrip("\r\n"), re.IGNORECASE):
            brace = find_first_brace(text, line_start)
            if brace != -1:
                closing = find_matching_brace(text, brace)
                if closing != -1:
                    scopes.append(text[line_start:closing + 1])
                    while line_index < len(segments) and starts[line_index] <= brace:
                        line_index += 1
                    continue
        line_index += 1
    return scopes


def razor_code_blocks(text):
    blocks = []
    cursor = 0
    while True:
        match = re.search(r"@code\b", text[cursor:])
        if not match:
            return blocks
        brace = find_first_brace(text, cursor + match.end())
        if brace == -1:
            cursor = cursor + match.end()
            continue
        closing = find_matching_brace(text, brace)
        if closing == -1:
            return blocks
        blocks.append(text[brace + 1:closing])
        cursor = closing + 1


def scoped_evidence_line(scope_text, spec, fallback):
    pattern = spec.get("pattern")
    if pattern and re.search(pattern, scope_text, re.IGNORECASE | re.DOTALL):
        return first_match_line(scope_text, pattern)
    for alternative in spec.get("alternatives") or []:
        if re.search(alternative, scope_text, re.IGNORECASE | re.DOTALL):
            return first_match_line(scope_text, alternative)
    if fallback:
        for line in scope_text.splitlines():
            if fallback.lower() in line.lower():
                return line.strip()[:200]
        return fallback
    return None


def read_text(path):
    try:
        return path.read_text(encoding="utf-8", errors="replace")
    except OSError:
        return None


def changed_files(run_dir):
    root = run_dir / "changed"
    if not root.is_dir():
        return []
    return [path for path in root.rglob("*") if path.is_file()]


def match_files(run_dir, spec, negate):
    pattern = spec.get("path", "**/*")
    matched = []
    for path in changed_files(run_dir):
        rel = path.relative_to(run_dir / "changed").as_posix()
        if fnmatch.fnmatch(rel, pattern) or fnmatch.fnmatch(rel, "*/" + pattern):
            matched.append((rel, path))
    if not matched:
        return False, None, f"no changed file matched path={pattern} (non-vacuous fail)"
    for rel, path in matched:
        text = read_text(path) or ""
        if negate:
            passed, snippet, detail = check_negative(text, spec)
            if not passed:
                return False, snippet, f"{rel}: {detail}"
        else:
            passed, snippet, detail = check_positive(text, spec)
            if passed:
                return True, snippet, f"{rel}: {detail}"
    if negate:
        return True, None, f"no matched file contained forbidden pattern ({len(matched)} files checked)"
    return False, None, f"no matched file satisfied pattern={spec.get('pattern')} tokens={spec.get('tokens')}"


def match_file_max_lines(run_dir, spec):
    pattern = spec.get("path", "**/*")
    limit = int(spec.get("max_lines", 0))
    matched = []
    for path in changed_files(run_dir):
        rel = path.relative_to(run_dir / "changed").as_posix()
        if fnmatch.fnmatch(rel, pattern) or fnmatch.fnmatch(rel, "*/" + pattern):
            matched.append((rel, path))
    if not matched:
        return False, None, f"no changed file matched path={pattern}"
    counts = {}
    for rel, path in matched:
        text = read_text(path) or ""
        counts[rel] = len(text.splitlines())
    passed = all(count <= limit for count in counts.values())
    return passed, str(counts), f"counts={counts} max_lines={limit}"


def match_scoped(run_dir, spec, negate, declaration_field):
    pattern = spec.get("path", "**/*")
    declaration = spec.get(declaration_field) or spec.get("type_pattern") or spec.get("type_regex")
    matched = []
    for path in changed_files(run_dir):
        rel = path.relative_to(run_dir / "changed").as_posix()
        if fnmatch.fnmatch(rel, pattern) or fnmatch.fnmatch(rel, "*/" + pattern):
            matched.append((rel, path))
    if not matched:
        scope_desc = f"path={pattern} {declaration_field}={declaration} scopes=0 scope_lines=0 files=0"
        return False, None, f"no changed file matched path={pattern} (non-vacuous fail) | {scope_desc}", scope_desc
    if not declaration:
        scope_desc = f"path={pattern} {declaration_field}={declaration} scopes=0 scope_lines=0 files={len(matched)}"
        return False, None, f"missing {declaration_field} in criterion | {scope_desc}", scope_desc
    collected = []
    origins = []
    for rel, path in matched:
        text = read_text(path) or ""
        if rel.lower().endswith(".razor"):
            block_scopes = []
            for block in razor_code_blocks(text):
                block_scopes.extend(scopes_from_text(block, declaration))
            if block_scopes:
                origin = "razor-code"
                found_scopes = block_scopes
            else:
                origin = "razor-fallback-whole-file"
                found_scopes = scopes_from_text(text, declaration)
        else:
            origin = "csharp"
            found_scopes = scopes_from_text(text, declaration)
        origins.append(origin)
        for scope_text in found_scopes:
            collected.append((rel, scope_text, origin))
    total_lines = sum(len(scope_text.splitlines()) for _, scope_text, _ in collected)
    scope_desc = f"path={pattern} {declaration_field}={declaration} scopes={len(collected)} scope_lines={total_lines} files={len(matched)} origins={sorted(set(origins))}"
    if not collected:
        return False, None, f"no method/type scope found (non-vacuous fail) | {scope_desc}", scope_desc
    if negate:
        for rel, scope_text, origin in collected:
            passed, snippet, detail = check_negative(scope_text, spec)
            if passed:
                return True, snippet, f"{rel} [{origin}]: forbidden absent in scope ({detail}) | {scope_desc}", scope_desc
        first_rel, first_scope, first_origin = collected[0]
        passed, snippet, detail = check_negative(first_scope, spec)
        return False, snippet, f"{first_rel} [{first_origin}]: {detail} | {scope_desc}", scope_desc
    for rel, scope_text, origin in collected:
        passed, snippet, detail = check_positive(scope_text, spec)
        if passed:
            return True, scoped_evidence_line(scope_text, spec, snippet), f"{rel} [{origin}]: {detail} | {scope_desc}", scope_desc
    return False, None, f"no scope satisfied positive check | {scope_desc}", scope_desc


def added_diff_text(run_dir):
    text = read_text(run_dir / "diff.patch")
    if text is None:
        return None
    kept = []
    for line in text.splitlines():
        if line.startswith("+"):
            kept.append(line)
    return "\n".join(kept)


def grade_criterion(spec, run_dir, transcript, diff_text):
    kind = spec.get("type")
    weight = spec.get("weight", 0)
    base = {"id": spec.get("id"), "description": spec.get("description", ""), "weight": weight}
    if kind == "qualitative":
        base.update({"status": "ungraded", "pass": None, "evidence": "qualitative criterion excluded from headline score"})
        return base
    scope_desc = None
    if kind in ("file_contains", "file_not_contains"):
        passed, snippet, detail = match_files(run_dir, spec, kind == "file_not_contains")
    elif kind in ("method_contains", "method_not_contains"):
        passed, snippet, detail, scope_desc = match_scoped(run_dir, spec, kind == "method_not_contains", "method")
    elif kind in ("type_contains", "type_not_contains"):
        passed, snippet, detail, scope_desc = match_scoped(run_dir, spec, kind == "type_not_contains", "type_pattern")
    elif kind == "file_max_lines":
        passed, snippet, detail = match_file_max_lines(run_dir, spec)
    elif kind in ("transcript_contains", "transcript_not_contains"):
        if transcript is None:
            passed, snippet, detail = False, None, "transcript.txt missing (non-vacuous fail)"
        elif kind == "transcript_contains":
            passed, snippet, detail = check_positive(transcript, spec)
        else:
            passed, snippet, detail = check_negative(transcript, spec)
    elif kind in ("diff_contains", "diff_not_contains"):
        if diff_text is None:
            passed, snippet, detail = False, None, "diff.patch missing (non-vacuous fail)"
        elif kind == "diff_contains":
            passed, snippet, detail = check_positive(diff_text, spec)
        else:
            passed, snippet, detail = check_negative(diff_text, spec)
    else:
        passed, snippet, detail = False, None, f"unknown criterion type={kind}"
    base.update({"status": "passed" if passed else "failed", "pass": bool(passed), "evidence": snippet if snippet else detail})
    if scope_desc is not None:
        base["scope"] = scope_desc
    return base


def discover_runs(runs_dir):
    found = []
    for path in sorted(runs_dir.rglob("*")):
        if path.is_dir() and (path / "transcript.txt").is_file():
            found.append(path)
    return found


def main(argv=None):
    parser = argparse.ArgumentParser(description="Blind deterministic grader for skill eval runs. Task IDs come only from the key file; meta.json arm/model fields are never read.")
    parser.add_argument("--runs-dir", required=True, help="Directory containing run subdirs (recursive search for dirs with transcript.txt). Run IDs are paths relative to this directory.")
    parser.add_argument("--key-file", required=True, help="JSON mapping run_id -> {task_id, arm}. This file lives outside the grader runs dir and is the only source of task_id/arm.")
    parser.add_argument("--tasks-dir", default=str(Path(__file__).resolve().parent / "tasks"), help="Directory of task JSON files (default: tasks/ beside this grader).")
    parser.add_argument("--out", default=None, help="Optional path to write machine JSON results.")
    args = parser.parse_args(argv)

    runs_dir = Path(args.runs_dir)
    tasks_dir = Path(args.tasks_dir)
    if not runs_dir.is_dir():
        print(f"error: runs-dir not found: {runs_dir}", file=sys.stderr)
        return 2
    try:
        key = load_json(args.key_file)
    except Exception as exc:
        print(f"error: cannot read key file: {exc}", file=sys.stderr)
        return 2

    tasks = {}
    for task_path in sorted(tasks_dir.glob("*.json")):
        try:
            task = load_json(task_path)
        except Exception as exc:
            print(f"error: invalid task JSON {task_path}: {exc}", file=sys.stderr)
            return 2
        tasks[task["id"]] = task

    run_paths = discover_runs(runs_dir)
    results = []
    for run_path in run_paths:
        run_id = run_path.relative_to(runs_dir).as_posix()
        entry = key.get(run_id)
        if entry is None:
            print(f"error: run {run_id} has no entry in key file", file=sys.stderr)
            return 2
        task_id = entry.get("task_id")
        if task_id not in tasks:
            print(f"error: run {run_id} maps to missing task {task_id}", file=sys.stderr)
            return 2
        task = tasks[task_id]
        transcript = read_text(run_path / "transcript.txt")
        diff_text = added_diff_text(run_path)
        criteria = []
        for spec in task.get("rubric", []):
            criteria.append(grade_criterion(spec, run_path, transcript, diff_text))
        graded = [c for c in criteria if c["status"] != "ungraded"]
        denominator = sum(c["weight"] for c in graded)
        earned = sum(c["weight"] for c in graded if c["pass"])
        score = (earned / denominator) if denominator else 0.0
        results.append({
            "run_id": run_id,
            "task_id": task_id,
            "score": round(score, 4),
            "earned_weight": earned,
            "graded_weight": denominator,
            "criteria": criteria,
            "failed_criteria": [c["id"] for c in criteria if c["status"] == "failed"],
            "ungraded_criteria": [c["id"] for c in criteria if c["status"] == "ungraded"],
        })

    results.sort(key=lambda item: (item["task_id"], item["run_id"]))
    print(f"{'task_id':55s} {'run_id':55s} {'score':>6s}  failed")
    for item in results:
        failed = ",".join(item["failed_criteria"]) or "-"
        print(f"{item['task_id']:55s} {item['run_id']:55s} {item['score']:6.2f}  {failed}")
    payload = {"runs": results, "count": len(results)}
    if args.out:
        out_path = Path(args.out)
        out_path.parent.mkdir(parents=True, exist_ok=True)
        out_path.write_text(json.dumps(payload, indent=2) + "\n", encoding="utf-8")
    return 0


if __name__ == "__main__":
    sys.exit(main())
