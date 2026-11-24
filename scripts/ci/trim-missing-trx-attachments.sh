#!/usr/bin/env bash
set -euo pipefail

dir="${1:-}"
if [ -z "$dir" ] || [ ! -d "$dir" ]; then
  echo "trx attachment check: missing results directory: ${dir:-<unset>}" >&2
  exit 2
fi

python3 - "$dir" <<'PY'
import os
import sys
import xml.etree.ElementTree as ET

NS = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"


def q(name):
    return "{%s}%s" % (NS, name)


ET.register_namespace("", NS)
results_dir = sys.argv[1]

for name in sorted(os.listdir(results_dir)):
    if not name.endswith(".trx"):
        continue
    path = os.path.join(results_dir, name)
    tree = ET.parse(path)
    root = tree.getroot()
    deployment = root.find(q("TestSettings") + "/" + q("Deployment"))
    run_root = deployment.get("runDeploymentRoot", "") if deployment is not None else ""
    entries = root.find(q("ResultSummary") + "/" + q("CollectorDataEntries"))
    kept = 0
    removed = 0
    if entries is None:
        print("trx attachments: %s attached=0 skipped=0" % name)
        continue
    for collector in list(entries.findall(q("Collector"))):
        attachments = collector.find(q("UriAttachments"))
        if attachments is None:
            continue
        for attachment in list(attachments.findall(q("UriAttachment"))):
            a = attachment.find(q("A"))
            href = a.get("href") if a is not None else None
            if not href:
                attachments.remove(attachment)
                removed += 1
                continue
            target = os.path.join(results_dir, run_root, "In", href)
            if os.path.isfile(target):
                kept += 1
            else:
                attachments.remove(attachment)
                removed += 1
        if not list(attachments):
            collector.remove(attachments)
        if not list(collector):
            entries.remove(collector)
    if removed:
        if not list(entries):
            summary = root.find(q("ResultSummary"))
            if summary is not None:
                summary.remove(entries)
        tree.write(path, encoding="utf-8", xml_declaration=True)
    print("trx attachments: %s attached=%d skipped=%d" % (name, kept, removed))
PY
