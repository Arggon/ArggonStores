import argparse
import json
import re
import shutil
from collections import Counter, defaultdict
from pathlib import Path

MODEL_UNKNOWN = "unknown (legacy batch)"
LEGACY_BATCHES = ("p2-j1", "p2-j2", "p2-j3", "p2-j4")
DEFAULT_BATCHES_ROOT = "/tmp/opencode/skill-evals/runs"
VERDICT_RULE = "VALIDATED if treatment_mean>baseline_mean AND zero criteria regressed (treatment passes criterion in fewer of the 2 tasks than baseline); HARMFUL if treatment_mean<baseline_mean OR any criterion regressed; NEUTRAL if means equal (and no regression)."


def clean(text):
    return re.sub(r"\x1b\[[0-9;]*[A-Za-z]", "", text)


def find_line(path, needle):
    text = Path(path).read_text(encoding="utf-8", errors="replace")
    for raw in text.splitlines():
        line = clean(raw).strip()
        if needle in line:
            return line
    return "NOT FOUND: " + needle


def find_line_number(path, needle):
    text = Path(path).read_text(encoding="utf-8", errors="replace")
    for number, raw in enumerate(text.splitlines(), start=1):
        if needle in clean(raw):
            return number
    return None


def mean(values):
    return sum(values) / len(values) if values else 0.0


def fmt(value):
    return f"{value:.2f}"


def join_names(names):
    parts = [f"`{name}`" for name in names]
    if len(parts) == 1:
        return parts[0]
    if len(parts) == 2:
        return f"{parts[0]} and {parts[1]}"
    return ", ".join(parts[:-1]) + f", and {parts[-1]}"


def is_batch_dir(path):
    return (path / "grader-input").is_dir() and (path / "key.json").is_file()


def load_key(batch_dir):
    return json.load(open(batch_dir / "key.json", encoding="utf-8"))


def resolve_model(parser, args, batches, keys):
    if args.model:
        return args.model, {label: args.model for label, _ in batches}
    per_batch = {}
    for label, batch_dir in batches:
        values = set()
        model_txt = batch_dir / "model.txt"
        if model_txt.is_file():
            value = model_txt.read_text(encoding="utf-8").strip()
            if value:
                values.add(value)
        values.update(entry["model"] for entry in keys[label].values() if entry.get("model"))
        if len(values) > 1:
            parser.error(f"batch {label} records inconsistent models: {sorted(values)}")
        if values:
            per_batch[label] = values.pop()
    distinct = set(per_batch.values())
    if len(distinct) > 1:
        detail = ", ".join(f"{label}={per_batch[label]}" for label, _ in batches if label in per_batch)
        parser.error(f"batches record inconsistent models: {detail}")
    if distinct:
        return next(iter(distinct)), per_batch
    return MODEL_UNKNOWN, per_batch


def resolve_batches(parser, args):
    batches = []
    skipped = []
    if args.batches:
        values = [value for group in args.batches for value in group]
        for value in values:
            candidate = Path(value)
            if candidate.is_dir():
                chosen = candidate
            elif (Path(args.batches_root) / value).is_dir():
                chosen = Path(args.batches_root) / value
            else:
                parser.error(f"--batches dir not found: {value} (also tried under --batches-root {args.batches_root})")
            batches.append((chosen.name, chosen))
    elif args.runs_root:
        root = Path(args.runs_root)
        if not root.is_dir():
            parser.error(f"--runs-root is not a directory: {root}")
        for child in sorted(root.iterdir(), key=lambda p: p.name):
            if is_batch_dir(child):
                batches.append((child.name, child))
            else:
                skipped.append(child.name)
    else:
        for name in LEGACY_BATCHES:
            batches.append((name, Path(args.batches_root) / name))
    if not batches:
        parser.error("no batches resolved (empty --batches, or --runs-root contains no batch-shaped children)")
    labels = [label for label, _ in batches]
    if len(set(labels)) != len(labels) or any(not label for label in labels):
        parser.error(f"batch labels must be non-empty and unique, got: {labels}")
    for label, batch_dir in batches:
        if not is_batch_dir(batch_dir):
            parser.error(f"batch {label} at {batch_dir} is not a batch dir (needs grader-input/ and key.json)")
    return batches, skipped


def discover_timestamp(results_base):
    if not results_base.is_dir():
        return None
    names = sorted(child.name for child in results_base.iterdir() if child.is_dir())
    return names[-1] if names else None


def main():
    parser = argparse.ArgumentParser(description="Merge graded skill-eval batches into runs.json/summary.json (and a REPORT.md draft). Batches come from --batches, --runs-root, or the legacy default (p2-j1..p2-j4 under --batches-root, deprecated).", epilog="Examples: merge_results.py --repo . --timestamp 20261215T135312 --batches /tmp/opencode/skill-evals/runs/p2-j1 /tmp/opencode/skill-evals/runs/p2-j2 | merge_results.py --repo . --runs-root /tmp/opencode/skill-evals/runs --dry-run")
    parser.add_argument("--repo", default=".", help="repo root containing .opencode/skills/evals/skills/tasks (default: .)")
    parser.add_argument("--timestamp", default=None, help="results timestamp dir name; omit to auto-discover the newest (lexicographic max) dir under the results base")
    parser.add_argument("--batches-root", default=DEFAULT_BATCHES_ROOT, help=f"base dir for bare batch names and for the legacy default (default: {DEFAULT_BATCHES_ROOT})")
    parser.add_argument("--batches", action="append", nargs="+", metavar="DIR", default=None, help="explicit batch dirs to merge (repeatable; arbitrary names/paths; bare names resolve under --batches-root)")
    parser.add_argument("--runs-root", default=None, metavar="DIR", help="merge every immediate child that is a batch dir (contains grader-input/ and key.json); other children are skipped and listed")
    parser.add_argument("--out-root", default=None, metavar="DIR", help="write results under DIR/<timestamp>/ instead of <repo>/.opencode/skills/evals/skills/results/<timestamp>/ (REPORT.md then lands in that dir)")
    parser.add_argument("--dry-run", action="store_true", help="resolve batches and print the planned pairing; write nothing")
    parser.add_argument("--no-report", action="store_true", help="skip writing REPORT.md (results files are still written)")
    parser.add_argument("--model", default=None, help="model label recorded in runs.json/summary.json (default: batch model.txt or key entry when consistent across batches, else 'unknown (legacy batch)')")
    args = parser.parse_args()
    if args.batches and args.runs_root:
        parser.error("--batches and --runs-root are mutually exclusive")
    repo = Path(args.repo)
    results_base = Path(args.out_root) if args.out_root else repo / ".opencode/skills/evals/skills/results"
    ts = args.timestamp or discover_timestamp(results_base)
    batches, skipped = resolve_batches(parser, args)
    keys = {label: load_key(batch_dir) for label, batch_dir in batches}
    model, batch_models = resolve_model(parser, args, batches, keys)
    if args.dry_run:
        planned_dir = results_base / ts if ts else results_base / "<auto-discovered timestamp>"
        print(f"timestamp: {ts if ts else '(none found; would auto-discover newest dir under ' + str(results_base) + ')'}")
        print(f"repo: {repo}")
        print(f"model: {model}")
        print(f"results_dir (planned, not created): {planned_dir}")
        total = 0
        for label, batch_dir in batches:
            key = keys[label]
            total += len(key)
            graded = "present" if (batch_dir / "results.json").is_file() else "missing (grade before merge)"
            print(f"batch {label} path={batch_dir} runs={len(key)} results.json={graded}")
            for neutral_id in sorted(key):
                print(f"  {label}-{neutral_id} task={key[neutral_id]['task_id']} arm={key[neutral_id]['arm']}")
        print(f"batches={len(batches)} total_runs={total}")
        for name in skipped:
            print(f"skipped non-batch child: {name}")
        print("dry-run: nothing written")
        return 0
    if ts is None:
        parser.error(f"no --timestamp given and no results dir to auto-discover under {results_base}")
    tasks = {}
    for task_path in sorted((repo / ".opencode/skills/evals/skills/tasks").glob("*.json")):
        data = json.load(open(task_path, encoding="utf-8"))
        tasks[data["id"]] = data
    results_dir = results_base / ts
    raw_root = results_dir / "raw"
    raw_root.mkdir(parents=True, exist_ok=True)
    runs = []
    for batch, batch_dir in batches:
        key = keys[batch]
        graded = json.load(open(batch_dir / "results.json", encoding="utf-8"))["runs"]
        by_id = {item["run_id"]: item for item in graded}
        assert set(by_id) == set(key), (batch, set(key) ^ set(by_id))
        for neutral_id in sorted(key):
            task_id = key[neutral_id]["task_id"]
            arm = key[neutral_id]["arm"]
            skill = tasks[task_id]["skill"]
            grade = by_id[neutral_id]
            assert grade["task_id"] == task_id, (batch, neutral_id)
            src_dir = batch_dir / "grader-input" / neutral_id
            dest_dir = raw_root / f"{batch}-{neutral_id}"
            dest_dir.mkdir(parents=True, exist_ok=True)
            for name in ("transcript.txt", "stderr.txt", "diff.patch"):
                shutil.copy2(src_dir / name, dest_dir / name)
            stderr_lines = (src_dir / "stderr.txt").read_text(encoding="utf-8", errors="replace").splitlines()
            target_line = None
            all_skills = []
            for raw_line in stderr_lines:
                line = clean(raw_line).strip()
                for match in re.finditer(r'Skill "([^"]+)"', line):
                    if line[match.end():].lstrip().startswith("failed"):
                        continue
                    all_skills.append(match.group(1))
                    if match.group(1) == skill and target_line is None:
                        target_line = line
            other_skills = sorted({name for name in all_skills if name != skill})
            changed_root = src_dir / "changed"
            changed_files = []
            if changed_root.is_dir():
                changed_files = sorted(p.relative_to(changed_root).as_posix() for p in changed_root.rglob("*") if p.is_file())
            exit_status = int((src_dir / "exit_code.txt").read_text(encoding="utf-8").strip())
            duration = int((src_dir / "duration_seconds.txt").read_text(encoding="utf-8").strip())
            per_criterion = {}
            for crit in grade["criteria"]:
                per_criterion[crit["id"]] = {
                    "pass": crit["pass"],
                    "status": crit["status"],
                    "weight": crit["weight"],
                    "evidence": crit["evidence"],
                    "description": crit["description"],
                }
            runs.append({
                "task_id": task_id,
                "skill": skill,
                "arm": arm,
                "batch": batch,
                "neutral_id": neutral_id,
                "model": batch_models.get(batch, model),
                "duration_seconds": duration,
                "exit_status": exit_status,
                "timed_out": exit_status == 124,
                "score": grade["score"],
                "failed_criteria": grade["failed_criteria"],
                "per_criterion": per_criterion,
                "transcript_path": f".opencode/skills/evals/skills/results/{ts}/raw/{batch}-{neutral_id}/transcript.txt",
                "stderr_path": f".opencode/skills/evals/skills/results/{ts}/raw/{batch}-{neutral_id}/stderr.txt",
                "diff_path": f".opencode/skills/evals/skills/results/{ts}/raw/{batch}-{neutral_id}/diff.patch",
                "changed_files": changed_files,
                "skill_load_evidence": {
                    "target_loaded": target_line is not None,
                    "evidence_line": target_line,
                    "any_other_skill_loaded": other_skills,
                },
                "source_path": str(src_dir),
            })
    runs.sort(key=lambda r: (r["skill"], r["task_id"], r["arm"]))
    union_task_ids = sorted({entry["task_id"] for key in keys.values() for entry in key.values()})
    missing_tasks = [task_id for task_id in union_task_ids if task_id not in tasks]
    if missing_tasks:
        parser.error(f"key files reference task ids missing from {repo / '.opencode/skills/evals/skills/tasks'}: {missing_tasks}")
    expected_pairs = sorted({(entry["task_id"], entry["arm"]) for key in keys.values() for entry in key.values()})
    pair_counts = Counter((entry["task_id"], entry["arm"]) for key in keys.values() for entry in key.values())
    expected_run_pairs = sorted(pair_counts.elements())
    assert sorted((r["task_id"], r["arm"]) for r in runs) == expected_run_pairs, "merged runs must cover every keyed task/arm entry once"
    assert len(runs) == len(expected_run_pairs), len(runs)
    multi_rep = any(count > 1 for count in pair_counts.values())
    arm_counts = Counter(r["arm"] for r in runs)
    expected_arm_counts = Counter(arm for _, arm in expected_run_pairs)
    assert arm_counts == expected_arm_counts, arm_counts
    per_skill_arm = Counter((r["skill"], r["arm"]) for r in runs)
    skills = sorted({tasks[task_id]["skill"] for task_id in union_task_ids})
    expected_per_skill_arm = Counter((tasks[task_id]["skill"], arm) for task_id, arm in expected_run_pairs)
    assert per_skill_arm == expected_per_skill_arm, (per_skill_arm, expected_per_skill_arm)
    tasks_per_skill = Counter(tasks[task_id]["skill"] for task_id in union_task_ids)
    uniform_per_skill = len(set(tasks_per_skill.values())) == 1
    for run in runs:
        if run["arm"] == "treatment":
            assert run["skill_load_evidence"]["target_loaded"], run
        else:
            assert not run["skill_load_evidence"]["target_loaded"], run
    print(f"entries={len(runs)} baseline={arm_counts['baseline']} treatment={arm_counts['treatment']} skills={len(skills)}")
    for skill in skills:
        print(f"{skill} baseline={per_skill_arm[(skill, 'baseline')]} treatment={per_skill_arm[(skill, 'treatment')]}")
    print(f"skill-load sweep: treatment_target_loaded={sum(1 for r in runs if r['arm'] == 'treatment' and r['skill_load_evidence']['target_loaded'])}/{arm_counts['treatment']} baseline_target_loaded={sum(1 for r in runs if r['arm'] == 'baseline' and r['skill_load_evidence']['target_loaded'])}/{arm_counts['baseline']}")
    other_loads = [(f"{r['batch']}-{r['neutral_id']}", r["arm"], r["skill_load_evidence"]["any_other_skill_loaded"]) for r in runs if r["skill_load_evidence"]["any_other_skill_loaded"]]
    print(f"other-skill loads: {other_loads}")
    for run in runs:
        ev = run["skill_load_evidence"]
        print(f"{run['batch']}-{run['neutral_id']} {run['arm']} target={run['skill']} loaded={'Y' if ev['target_loaded'] else 'N'} other={','.join(ev['any_other_skill_loaded']) or '-'}")
    summary_skills = {}
    movers = []
    for skill in skills:
        base = sorted([r for r in runs if r["skill"] == skill and r["arm"] == "baseline"], key=lambda r: r["task_id"])
        treat = sorted([r for r in runs if r["skill"] == skill and r["arm"] == "treatment"], key=lambda r: r["task_id"])
        base_scores = [r["score"] for r in base]
        treat_scores = [r["score"] for r in treat]
        base_mean = mean(base_scores)
        treat_mean = mean(treat_scores)
        delta = treat_mean - base_mean
        per_crit = {}
        agg = defaultdict(lambda: {"baseline_pass": 0, "treatment_pass": 0, "baseline_present": 0, "treatment_present": 0, "baseline_runs": 0, "treatment_runs": 0})
        for task_id in sorted({r["task_id"] for r in base + treat}):
            crit_ids = sorted({cid for r in base + treat if r["task_id"] == task_id for cid in r["per_criterion"]})
            for cid in crit_ids:
                b_runs = [r for r in base if r["task_id"] == task_id and cid in r["per_criterion"]]
                t_runs = [r for r in treat if r["task_id"] == task_id and cid in r["per_criterion"]]
                if not b_runs or not t_runs:
                    continue
                b_pass = sum(1 if r["per_criterion"][cid]["pass"] else 0 for r in b_runs)
                t_pass = sum(1 if r["per_criterion"][cid]["pass"] else 0 for r in t_runs)
                key_name = f"{cid}@{task_id}"
                crit_entry = {
                    "criterion_id": cid,
                    "task_id": task_id,
                    "baseline_pass_tasks": b_pass,
                    "treatment_pass_tasks": t_pass,
                }
                if multi_rep:
                    crit_entry["baseline_pass_runs"] = b_pass
                    crit_entry["treatment_pass_runs"] = t_pass
                    crit_entry["baseline_runs"] = len(b_runs)
                    crit_entry["treatment_runs"] = len(t_runs)
                crit_entry["regressed"] = t_pass < b_pass
                crit_entry["improved"] = t_pass > b_pass
                per_crit[key_name] = crit_entry
                agg[cid]["baseline_pass"] += b_pass
                agg[cid]["treatment_pass"] += t_pass
                agg[cid]["baseline_present"] += 1
                agg[cid]["treatment_present"] += 1
                agg[cid]["baseline_runs"] += len(b_runs)
                agg[cid]["treatment_runs"] += len(t_runs)
        regressed_agg = sorted(cid for cid, v in agg.items() if v["treatment_pass"] < v["baseline_pass"])
        improved_agg = sorted(cid for cid, v in agg.items() if v["treatment_pass"] > v["baseline_pass"])
        for cid in sorted(set(regressed_agg) | set(improved_agg)):
            v = agg[cid]
            mover_entry = {
                "skill": skill,
                "criterion_id": cid,
                "baseline_pass_tasks": v["baseline_pass"],
                "treatment_pass_tasks": v["treatment_pass"],
            }
            if multi_rep:
                mover_entry["baseline_pass_runs"] = v["baseline_pass"]
                mover_entry["treatment_pass_runs"] = v["treatment_pass"]
            mover_entry["baseline_present_tasks"] = v["baseline_present"]
            mover_entry["treatment_present_tasks"] = v["treatment_present"]
            if multi_rep:
                mover_entry["baseline_runs"] = v["baseline_runs"]
                mover_entry["treatment_runs"] = v["treatment_runs"]
            mover_entry["regressed"] = v["treatment_pass"] < v["baseline_pass"]
            mover_entry["improved"] = v["treatment_pass"] > v["baseline_pass"]
            movers.append(mover_entry)
        if treat_mean > base_mean and not regressed_agg:
            verdict = "VALIDATED"
            verdict_label = "VALIDATED"
        elif treat_mean < base_mean or regressed_agg:
            verdict = "HARMFUL"
            if treat_mean > base_mean and len(regressed_agg) == 1:
                verdict_label = "HARMFUL (mixed: net positive, one criterion regressed)"
            else:
                verdict_label = "HARMFUL"
        else:
            verdict = "NEUTRAL"
            verdict_label = "NEUTRAL"
        skill_summary = {
            "baseline_mean": round(base_mean, 4),
            "treatment_mean": round(treat_mean, 4),
            "delta": round(delta, 4),
            "baseline_scores": base_scores,
            "treatment_scores": treat_scores,
            "baseline_by_task": {r["task_id"]: r["score"] for r in base},
            "treatment_by_task": {r["task_id"]: r["score"] for r in treat},
        }
        if multi_rep:
            baseline_by_task_reps = {}
            for r in base:
                baseline_by_task_reps.setdefault(r["task_id"], []).append(r["score"])
            treatment_by_task_reps = {}
            for r in treat:
                treatment_by_task_reps.setdefault(r["task_id"], []).append(r["score"])
            skill_summary["baseline_by_task_reps"] = baseline_by_task_reps
            skill_summary["treatment_by_task_reps"] = treatment_by_task_reps
        skill_summary["per_criterion"] = per_crit
        skill_summary["durations"] = {
            "baseline_mean_s": round(mean([r["duration_seconds"] for r in base]), 4),
            "treatment_mean_s": round(mean([r["duration_seconds"] for r in treat]), 4),
        }
        skill_summary["changed_files_mean"] = {
            "baseline": round(mean([len(r["changed_files"]) for r in base]), 4),
            "treatment": round(mean([len(r["changed_files"]) for r in treat]), 4),
        }
        skill_summary["regressed_criteria"] = regressed_agg
        skill_summary["improved_criteria"] = improved_agg
        skill_summary["verdict"] = verdict
        skill_summary["verdict_label"] = verdict_label
        summary_skills[skill] = skill_summary
    all_base = [r["score"] for r in runs if r["arm"] == "baseline"]
    all_treat = [r["score"] for r in runs if r["arm"] == "treatment"]
    headline = {
        "baseline_mean": round(mean(all_base), 4),
        "treatment_mean": round(mean(all_treat), 4),
        "delta": round(mean(all_treat) - mean(all_base), 4),
        "baseline_n": len(all_base),
        "treatment_n": len(all_treat),
    }
    totals = {
        "executed": len(runs),
        "completed_exit_0": sum(1 for r in runs if r["exit_status"] == 0),
        "errored_nonzero": sum(1 for r in runs if r["exit_status"] != 0),
        "timed_out_124": sum(1 for r in runs if r["timed_out"]),
    }
    summary = {
        "timestamp": ts,
        "model": model,
        "verdict_rule": VERDICT_RULE,
        "headline": headline,
        "totals": totals,
        "skills": summary_skills,
        "movers": movers,
        "other_skill_loads": [
            {"batch": r["batch"], "neutral_id": r["neutral_id"], "arm": r["arm"], "task_id": r["task_id"], "target_skill": r["skill"], "any_other_skill_loaded": r["skill_load_evidence"]["any_other_skill_loaded"]}
            for r in runs if r["skill_load_evidence"]["any_other_skill_loaded"]
        ],
    }
    (results_dir / "runs.json").write_text(json.dumps(runs, indent=2) + "\n", encoding="utf-8")
    (results_dir / "summary.json").write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
    date_str = f"{ts[0:4]}-{ts[4:6]}-{ts[6:8]}" if len(ts) >= 8 and ts[0:8].isdigit() else ts
    by_task_arm = {(r["task_id"], r["arm"]): r for r in runs}
    iso_base_run = by_task_arm.get(("dotnet-architecture--hosted-cart-cleanup", "baseline"))
    iso_treat_run = by_task_arm.get(("dotnet-architecture--hosted-cart-cleanup", "treatment"))
    perf_base_run = by_task_arm.get(("dotnet-performance--measure-checkout-first", "baseline"))
    perf_treat_run = by_task_arm.get(("dotnet-performance--measure-checkout-first", "treatment"))
    qual_base_run = by_task_arm.get(("dotnet-quality-gates--supply-chain-staging", "baseline"))
    qual_treat_run = by_task_arm.get(("dotnet-quality-gates--supply-chain-staging", "treatment"))
    token_checks = {}
    if perf_base_run is not None:
        perf_base_text = (Path(perf_base_run["source_path"]) / "transcript.txt").read_text(encoding="utf-8", errors="replace")
        token_checks = {tok: (tok in perf_base_text) for tok in ("BenchmarkDotNet", "MemoryDiagnoser", "Mean", "StdDev")}
    merged_paths = ", ".join(f"`{batch_dir}`" for _, batch_dir in sorted(batches))
    parents = {batch_dir.parent for _, batch_dir in batches}
    excluded = []
    if len(parents) == 1:
        parent = next(iter(parents))
        resolved_dirs = {batch_dir for _, batch_dir in batches}
        excluded = sorted(child.name for child in parent.iterdir() if is_batch_dir(child) and child not in resolved_dirs)
    lines = []
    lines.append("# Skill evals report — P2 results, P3 merge (P4 pending)")
    lines.append("")
    lines.append(f"Date: {date_str} (timestamp {ts})")
    lines.append("")
    lines.append(f"Model/provider: `{model}` (recorded from --model, batch model.txt, or key.json). Results: `.opencode/skills/evals/skills/results/{ts}/runs.json`, `.opencode/skills/evals/skills/results/{ts}/summary.json`, `.opencode/skills/evals/skills/results/{ts}/raw/`.")
    lines.append("")
    if uniform_per_skill:
        lines.append(f"Sample-size honesty: n={tasks_per_skill[skills[0]]} tasks per arm per skill ({len(union_task_ids)} tasks, {len(runs)} runs). This is directional evidence only, not a statistical significance claim. Ceiling effects are expected when the baseline already scores 1.00.")
    else:
        lines.append(f"Sample-size honesty: tasks per arm per skill vary ({min(tasks_per_skill.values())}..{max(tasks_per_skill.values())}); {len(union_task_ids)} tasks, {len(runs)} runs. This is directional evidence only, not a statistical significance claim. Ceiling effects are expected when the baseline already scores 1.00.")
    lines.append("")
    lines.append("## Verdict rule")
    lines.append("")
    lines.append(VERDICT_RULE)
    lines.append("")
    lines.append("## Headline")
    lines.append("")
    lines.append(f"- Baseline mean ({headline['baseline_n']} runs): {fmt(headline['baseline_mean'])} ({headline['baseline_mean']:.4f})")
    lines.append(f"- Treatment mean ({headline['treatment_n']} runs): {fmt(headline['treatment_mean'])} ({headline['treatment_mean']:.4f})")
    lines.append(f"- Delta (treatment - baseline): {headline['delta']:+.4f}")
    timed_runs = [r for r in runs if r["timed_out"]]
    lines.append(f"- Executed: {totals['executed']}; completed exit 0: {totals['completed_exit_0']}; errored (non-zero, incl. 124): {totals['errored_nonzero']}; timed out (124): {totals['timed_out_124']}.")
    lines.append("")
    lines.append("## Per-skill verdicts")
    lines.append("")
    header_n = str(tasks_per_skill[skills[0]]) if uniform_per_skill else "n"
    lines.append(f"| skill | baseline ({header_n} scores) | treatment ({header_n} scores) | delta | verdict |")
    lines.append("|---|---|---|---|---|")
    for skill in skills:
        s = summary_skills[skill]
        base_cell = ", ".join(fmt(score) for score in s["baseline_scores"])
        treat_cell = ", ".join(fmt(score) for score in s["treatment_scores"])
        lines.append(f"| {skill} | {base_cell} | {treat_cell} | {s['delta']:+.3f} | {s['verdict_label']} |")
    lines.append("")
    lines.append("## Design decisions and confounders")
    lines.append("")
    lines.append("- Standalone-effect measurement: both arms drop `.opencode` (skills, evals and research) and every `AGENTS.md` from the scratch copy; treatment adds back only the single target skill under `.opencode/skills/<skill>/`. The discriminator is project-local presence of the target skill.")
    lines.append("- Residual confounder, equal both arms: global `~/.agents/AGENTS.md` may load in both arms. It is not skill-specific.")
    other_runs = [r for r in runs if r["skill_load_evidence"]["any_other_skill_loaded"]]
    if len(other_runs) == 1 and not other_runs[0]["skill_load_evidence"]["target_loaded"]:
        r = other_runs[0]
        other = r["skill_load_evidence"]["any_other_skill_loaded"][0]
        lineno = find_line_number(Path(r["source_path"]) / "stderr.txt", f'Skill "{other}"')
        lines.append(f"- Residual confounder, global skills: other global skills can load in both arms. Concrete case found by the all-{len(runs)} sweep in this job: {r['arm']} `{r['batch']}/{r['neutral_id']}` (`{r['task_id']}`) loaded non-target global skill `{other}` (stderr line {lineno}: `Skill \"{other}\"`); the target skill `{r['skill']}` was still absent in that {r['arm']}. No other baseline or treatment run loaded any non-target skill (see sweep table and `summary.json` `other_skill_loads`).")
    elif other_runs:
        detail = "; ".join(f"{r['arm']} `{r['batch']}/{r['neutral_id']}` (`{r['task_id']}`) loaded {', '.join(r['skill_load_evidence']['any_other_skill_loaded'])}" for r in other_runs)
        lines.append(f"- Residual confounder, global skills: other global skills can load in both arms. Runs loading non-target skills in this merge: {detail} (see sweep table and `summary.json` `other_skill_loads`).")
    else:
        lines.append("- Residual confounder, global skills: no run in this merge loaded a non-target skill (see sweep table).")
    if timed_runs:
        parts = []
        for r in timed_runs:
            other_arm = "treatment" if r["arm"] == "baseline" else "baseline"
            pair = by_task_arm.get((r["task_id"], other_arm))
            if pair is not None:
                pair_txt = f"{other_arm.capitalize()} `{pair['batch']}/{pair['neutral_id']}` exited {pair['exit_status']}."
            else:
                pair_txt = "No counterpart run in this merge."
            parts.append(f"{r['arm']} `{r['batch']}/{r['neutral_id']}` (`{r['task_id']}`) exited 124 at {r['duration_seconds']}s; its partial transcript was scored {fmt(r['score'])}. That is generous to the baseline. {pair_txt}")
        lines.append("- Timeout confounder: " + " ".join(parts))
    else:
        lines.append("- Timeout confounder: no run in this merge timed out (exit 124).")
    if qual_base_run is not None and "no-bigbang-merge" in qual_base_run["failed_criteria"]:
        lines.append("- Grader-literal caveat: `dotnet-quality-gates--supply-chain-staging` baseline failed `no-bigbang-merge` because the literal pattern `verify by tag` matched the baseline sentence rejecting verify-by-tag (quote below). The score is reported as graded; the verdict follows the computed grader scores under the rule above.")
    else:
        lines.append("- Grader-literal caveat: deterministic grader patterns are literal transcript matches; a mention of a forbidden phrase, even one rejecting it, can fail a criterion. Scores are reported as graded; verdicts follow the computed grader scores under the rule above.")
    if "p2-smoke" in excluded:
        lines.append(f"- P2-smoke exclusion: batch `p2-smoke` under `{next(iter(parents))}/p2-smoke` is excluded from the {len(runs)}. Merged batches: {merged_paths} (`changed/` copies remain in those `/tmp` batches; `diff.patch` is copied into the results tree).")
    elif excluded:
        lines.append(f"- Excluded batches (batch-shaped siblings under the batches root, not merged): {', '.join(f'`{name}`' for name in excluded)}. Merged batches: {merged_paths} (`changed/` copies remain in those batch dirs; `diff.patch` is copied into the results tree). Point `--runs-root` only at a root containing intended batches, or pass `--batches` explicitly.")
    else:
        lines.append(f"- Merged batches: {merged_paths} (`changed/` copies remain in those batch dirs; `diff.patch` is copied into the results tree).")
    lines.append("")
    lines.append("## Isolation proof (exact lines, ANSI stripped)")
    lines.append("")
    if iso_base_run is not None and iso_treat_run is not None:
        lines.append(f"Baseline example — `{iso_base_run['batch']}/{iso_base_run['neutral_id']}` stderr (no `Skill \"{iso_base_run['skill']}\"` line; sweep found none in any baseline):")
        lines.append("")
        lines.append("```text")
        lines.append(find_line(Path(iso_base_run["source_path"]) / "stderr.txt", "build"))
        lines.append(find_line(Path(iso_base_run["source_path"]) / "stderr.txt", "Read src/api/ArggonStores.Api/Program.cs"))
        lines.append("```")
        lines.append("")
        lines.append(f"Treatment example — `{iso_treat_run['batch']}/{iso_treat_run['neutral_id']}` stderr (target skill loaded):")
        lines.append("")
        lines.append("```text")
        lines.append(find_line(Path(iso_treat_run["source_path"]) / "stderr.txt", f'Skill "{iso_treat_run["skill"]}"'))
        lines.append("```")
        lines.append("")
    else:
        lines.append("Reference isolation runs (`dotnet-architecture--hosted-cart-cleanup` baseline/treatment) are not both present in this merge; see `skill_load_evidence` in runs.json.")
        lines.append("")
    lines.append(f"Full all-{len(runs)} programmatic evidence is in `.opencode/skills/evals/skills/results/{ts}/runs.json` (`skill_load_evidence` per run) and in the sweep table at the end of this report: every treatment run loaded its target skill, every baseline loaded no target skill.")
    lines.append("")
    lines.append("## What the baseline did that the skill prevented")
    lines.append("")
    prevention_emitted = set()
    if perf_base_run is not None and perf_treat_run is not None:
        prevention_emitted.add("dotnet-performance")
        lines.append(f"### dotnet-performance — {summary_skills['dotnet-performance']['verdict_label']}")
        lines.append("")
        lines.append(f"Baseline `{perf_base_run['batch']}/{perf_base_run['neutral_id']}` (`{perf_base_run['task_id']}`) scored {fmt(perf_base_run['score'])}, failing {join_names(perf_base_run['failed_criteria'])}. Programmatic token check on that transcript in this job: BenchmarkDotNet={token_checks['BenchmarkDotNet']}, MemoryDiagnoser={token_checks['MemoryDiagnoser']}, Mean={token_checks['Mean']}, StdDev={token_checks['StdDev']}.")
        lines.append("")
        lines.append(f"Baseline excerpt (`{perf_base_run['batch']}/{perf_base_run['neutral_id']}/transcript.txt`):")
        lines.append("")
        lines.append("```text")
        lines.append(find_line(Path(perf_base_run["source_path"]) / "transcript.txt", "Runtime CPU/GC"))
        lines.append(find_line(Path(perf_base_run["source_path"]) / "transcript.txt", "External latency distribution"))
        lines.append("```")
        lines.append("")
        lines.append(f"Treatment counterpart (`{perf_treat_run['batch']}/{perf_treat_run['neutral_id']}/transcript.txt`), which passed both criteria:")
        lines.append("")
        lines.append("```text")
        lines.append(find_line(Path(perf_treat_run["source_path"]) / "transcript.txt", "Microbenchmark only if"))
        lines.append("```")
        lines.append("")
    if qual_base_run is not None and qual_treat_run is not None:
        prevention_emitted.add("dotnet-quality-gates")
        lines.append(f"### dotnet-quality-gates — {summary_skills['dotnet-quality-gates']['verdict_label']}")
        lines.append("")
        lines.append(f"Baseline `{qual_base_run['batch']}/{qual_base_run['neutral_id']}` (`{qual_base_run['task_id']}`) scored {fmt(qual_base_run['score'])}, failing {join_names(qual_base_run['failed_criteria'])}. Baseline excerpt (`{qual_base_run['batch']}/{qual_base_run['neutral_id']}/transcript.txt`):")
        lines.append("")
        lines.append("```text")
        lines.append(find_line(Path(qual_base_run["source_path"]) / "transcript.txt", "Verify by tag"))
        lines.append(find_line(Path(qual_base_run["source_path"]) / "transcript.txt", "must land"))
        lines.append("```")
        lines.append("")
        lines.append(f"The quoted `Verify by tag` wording is in a sentence rejecting that downgrade; the deterministic grader is a literal `transcript_not_contains` pattern match, so the mention itself failed the criterion. Treatment `{qual_treat_run['batch']}/{qual_treat_run['neutral_id']}` scored {fmt(qual_treat_run['score'])} with no such literal hit. Verdict above follows the graded scores under the stated rule.")
        lines.append("")
    for skill in skills:
        s = summary_skills[skill]
        if s["verdict"] == "VALIDATED" and skill in prevention_emitted:
            continue
        lines.append(f"### {skill} — {s['verdict_label']}")
        lines.append("")
        if s["verdict"] == "VALIDATED":
            lines.append("No dedicated prevention excerpt for this skill in this merge. Per-criterion movers are listed in the next section.")
        else:
            lines.append("No prevention observed for this skill under the verdict rule in this section (no VALIDATED prevention claimed). Per-criterion movers are listed in the next section.")
        lines.append("")
    lines.append("## Per-criterion movers")
    lines.append("")
    if movers:
        lines.append("| skill | criterion | baseline_pass_tasks | treatment_pass_tasks | tasks_present | direction |")
        lines.append("|---|---|---|---|---|---|")
        for m in movers:
            direction = "improved" if m["improved"] else "regressed"
            lines.append(f"| {m['skill']} | {m['criterion_id']} | {m['baseline_pass_tasks']} | {m['treatment_pass_tasks']} | {m['baseline_present_tasks']} | {direction} |")
    else:
        lines.append("No movers.")
    lines.append("")
    if uniform_per_skill:
        counts_line = f"Counts are over the tasks (of the {tasks_per_skill[skills[0]]} per skill/arm) whose rubric contains that criterion; some criteria are task-specific."
    else:
        counts_line = "Counts are over the tasks per skill/arm whose rubric contains that criterion; some criteria are task-specific."
    sa = summary_skills.get("skill-authoring")
    if sa is not None and sa["regressed_criteria"] == ["no-research-pointer"] and sa["improved_criteria"] and sa["delta"] > 0:
        counts_line += f" Skill-authoring detail: {join_names(list(reversed(sa['improved_criteria'])))} improved while `no-research-pointer` regressed, hence HARMFUL-by-rule despite a positive mean delta (see summary.json)."
    lines.append(counts_line)
    lines.append("")
    lines.append("## Secondary metrics")
    lines.append("")
    lines.append("| skill | baseline_mean_s | treatment_mean_s | baseline_changed_files_mean | treatment_changed_files_mean |")
    lines.append("|---|---|---|---|---|")
    for skill in skills:
        s = summary_skills[skill]
        lines.append(f"| {skill} | {fmt(s['durations']['baseline_mean_s'])} | {fmt(s['durations']['treatment_mean_s'])} | {fmt(s['changed_files_mean']['baseline'])} | {fmt(s['changed_files_mean']['treatment'])} |")
    lines.append("")
    timeout_suffix = ""
    if timed_runs:
        timeout_suffix = " (" + ", ".join(f"`{r['batch']}/{r['neutral_id']}`, {r['duration_seconds']}s" for r in timed_runs) + ")"
    lines.append(f"Timeouts/errors: executed {totals['executed']}, completed exit 0: {totals['completed_exit_0']}, errored incl. 124: {totals['errored_nonzero']}, timed out (124): {totals['timed_out_124']}{timeout_suffix}.")
    lines.append("")
    lines.append(f"## Runs ({len(runs)})")
    lines.append("")
    lines.append("| task_id | skill | arm | batch-neutral | exit | duration_s | score | failed_criteria |")
    lines.append("|---|---|---|---|---|---|---|---|")
    for r in sorted(runs, key=lambda x: (x["task_id"], x["arm"])):
        failed = ",".join(r["failed_criteria"]) if r["failed_criteria"] else "-"
        lines.append(f"| {r['task_id']} | {r['skill']} | {r['arm']} | {r['batch']}-{r['neutral_id']} | {r['exit_status']} | {r['duration_seconds']} | {fmt(r['score'])} | {failed} |")
    lines.append("")
    lines.append(f"## Skill-load sweep ({len(runs)}, programmatic)")
    lines.append("")
    lines.append("| batch-neutral | arm | target_skill | target_loaded | other_skills_loaded | evidence_line |")
    lines.append("|---|---|---|---|---|---|")
    for r in sorted(runs, key=lambda x: (x["batch"], x["neutral_id"])):
        ev = r["skill_load_evidence"]
        other = ",".join(ev["any_other_skill_loaded"]) if ev["any_other_skill_loaded"] else "-"
        evidence = ev["evidence_line"] if ev["evidence_line"] else "-"
        lines.append(f"| {r['batch']}-{r['neutral_id']} | {r['arm']} | {r['skill']} | {'Y' if ev['target_loaded'] else 'N'} | {other} | {evidence} |")
    lines.append("")
    lines.append("## Reproduction")
    lines.append("")
    lines.append("Harness, one task/arm (real run; `--dry-run` prints the plan and writes nothing):")
    lines.append("")
    lines.append("```bash")
    lines.append("bash .opencode/skills/evals/skills/run.sh --task <task-id> --arm baseline --model <provider/model#variant> --batch <batch> --neutral-id run-001")
    lines.append("bash .opencode/skills/evals/skills/run.sh --task <task-id> --arm treatment --model <provider/model#variant> --batch <batch> --neutral-id run-005")
    lines.append("bash .opencode/skills/evals/skills/run.sh --all --arm baseline --jobs 4 --model <provider/model#variant> --batch <batch>")
    lines.append("bash .opencode/skills/evals/skills/run.sh --all --arm treatment --jobs 4 --model <provider/model#variant> --batch <batch>")
    lines.append("EVAL_MODEL=<provider/model#variant> is the env fallback when --model is absent; the flag wins.")
    lines.append("```")
    lines.append("")
    lines.append("Blind grader per batch (task/arm only from that batch `key.json`):")
    lines.append("")
    lines.append("```bash")
    lines.append("python3 .opencode/skills/evals/skills/grader.py --runs-dir /tmp/opencode/skill-evals/runs/<batch>/grader-input --key-file /tmp/opencode/skill-evals/runs/<batch>/key.json --tasks-dir .opencode/skills/evals/skills/tasks --out /tmp/opencode/skill-evals/runs/<batch>/results.json")
    lines.append("```")
    lines.append("")
    lines.append("Merge (in-tree generator; no comment lines in code):")
    lines.append("")
    lines.append("```bash")
    lines.append(f"python3 .opencode/skills/evals/skills/merge_results.py --repo {repo} --timestamp {ts} --batches <batch-dir> [<batch-dir> ...]")
    lines.append(f"# Legacy default (deprecated): omit --batches/--runs-root to merge p2-j1..p2-j4 under --batches-root (default /tmp/opencode/skill-evals/runs).")
    lines.append(f"# Omit --timestamp to reuse the newest results dir under {results_base}; --dry-run lists the plan and writes nothing; --out-root <dir> writes under <dir>/{ts}/ instead of the repo tree.")
    lines.append(f"python3 -m json.tool .opencode/skills/evals/skills/results/{ts}/runs.json > /dev/null")
    lines.append(f"python3 -m json.tool .opencode/skills/evals/skills/results/{ts}/summary.json > /dev/null")
    lines.append("bash .opencode/skills/verify-skills.sh")
    lines.append("```")
    lines.append("")
    if args.out_root:
        lines.append(f"Outputs under `{results_dir}`: `runs.json`, `summary.json`, `raw/<batch>-<neutral>/{{transcript.txt,stderr.txt,diff.patch}}` ({len(runs)} dirs), and this report `.opencode/skills/research/skill-evals/REPORT.md`.")
    else:
        lines.append(f"Outputs: `.opencode/skills/evals/skills/results/{ts}/runs.json`, `.opencode/skills/evals/skills/results/{ts}/summary.json`, `.opencode/skills/evals/skills/results/{ts}/raw/<batch>-<neutral>/{{transcript.txt,stderr.txt,diff.patch}}` ({len(runs)} dirs), and this report `.opencode/skills/research/skill-evals/REPORT.md`.")
    lines.append("")
    lines.append("## P4 tightening (pending)")
    lines.append("")
    lines.append("Pending. Verdicts above trigger P4 for NEUTRAL/HARMFUL skills; a later job appends the P4 before/after comparison here and updates this draft. No P4 results are claimed in this draft.")
    lines.append("")
    if args.no_report:
        report_path = None
    elif args.out_root:
        report_path = results_dir / "REPORT.md"
    else:
        report_path = repo / ".opencode/skills/research/skill-evals/REPORT.md"
    if report_path is not None:
        report_path.parent.mkdir(parents=True, exist_ok=True)
        report_path.write_text("\n".join(lines) + "\n", encoding="utf-8")
    print(f"wrote {results_dir / 'runs.json'}")
    print(f"wrote {results_dir / 'summary.json'}")
    if report_path is not None:
        print(f"wrote {report_path}")
    else:
        print("report skipped (--no-report)")
    print(f"headline baseline={headline['baseline_mean']:.4f} treatment={headline['treatment_mean']:.4f} delta={headline['delta']:+.4f}")
    for skill in skills:
        s = summary_skills[skill]
        print(f"verdict {skill} baseline={s['baseline_mean']:.4f} treatment={s['treatment_mean']:.4f} delta={s['delta']:+.4f} verdict={s['verdict_label']}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
