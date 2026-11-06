#!/usr/bin/env bash
# Pins which azure-pipelines.yml jobs demand the ARGGON_HEAVY capability (#806/#838):
# only the DB-heavy jobs (ci, e2e) do; the light jobs and the deploy never do.
# e2e ALSO keeps the #986 arggon-pc-2 pin (its host-network sibling, run-host-network.sh,
# is validated there), so the capability never sends it to an unvalidated agent.
# Hermetic: bash + python3 (stdlib only). Run from anywhere; optional arg: repo root.
set -uo pipefail
root="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
python3 - "$root/azure-pipelines.yml" <<'PY'
import re, sys

text = open(sys.argv[1], encoding="utf-8").read().replace("\r\n", "\n")

# job/deployment name -> body (from its line up to the next job or stage)
jobs = {}
for m in re.finditer(r"^ +- (?:job|deployment): (\S+)\n(.*?)(?=^ +- (?:job|deployment): |^  - stage: |\Z)", text, re.S | re.M):
    jobs[m.group(1)] = m.group(2)

DEMAND = "ARGGON_HEAVY -equals true"
PC2 = "Agent.Name -equals arggon-pc-2"

def job_pool(body):
    """Demand entries of the job-level `pool:` block; [] when the job declares none."""
    lines = body.split("\n")
    for i, line in enumerate(lines):
        if line.strip() != "pool:" or len(line) - len(line.lstrip()) != 6:
            continue
        demands = []
        for child in lines[i + 1:]:
            stripped = child.strip()
            if not stripped or stripped.startswith("#"):
                continue
            if len(child) - len(child.lstrip()) <= 6:
                break
            if stripped.startswith("- "):
                demands.append(stripped[2:].strip())
        return demands
    return []

ok = True
def check(name, cond):
    global ok
    print(("PASS " if cond else "FAIL ") + name)
    ok &= cond

heavy, light = ["ci", "e2e"], ["css_bundle", "merge_pr_harness", "pr_result", "deploy"]
for j in heavy + light:
    check(f"job {j} exists", j in jobs)
for j in heavy:
    check(f"{j} demands the ARGGON_HEAVY capability", DEMAND in job_pool(jobs.get(j, "")))
for j in light:
    check(f"{j} carries no ARGGON_HEAVY demand", "ARGGON_HEAVY" not in jobs.get(j, ""))
check("e2e also keeps the arggon-pc-2 pin", PC2 in job_pool(jobs.get("e2e", "")))
top = text.split("\nstages:", 1)[0]
check("pipeline-level pool carries no ARGGON_HEAVY demand", DEMAND not in top)
check("exactly two ARGGON_HEAVY demands in the file", text.count(DEMAND) == 2)
sys.exit(0 if ok else 1)
PY
rc=$?; echo "pipeline-agent-demands: $([ $rc = 0 ] && echo ok || echo FAILED)"; exit $rc
