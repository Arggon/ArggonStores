import argparse
import glob
import os
import sys
import xml.etree.ElementTree as ET

ASSEMBLIES = {
    "ArggonStores.Domain": 0.70,
    "ArggonStores.Application": 0.50,
    "ArggonStores.Infrastructure": 0.85,
}


def belongs_to_assembly(class_name, assembly):
    return class_name == assembly or class_name.startswith(assembly + ".")


def parse_args(argv):
    parser = argparse.ArgumentParser()
    parser.add_argument("--results-dir", default=os.environ.get("COVERAGE_RESULTS_DIR", ""))
    return parser.parse_args(argv)


def main(argv=None):
    args = parse_args(sys.argv[1:] if argv is None else argv)
    if not args.results_dir:
        print("ERROR: --results-dir or COVERAGE_RESULTS_DIR is required", file=sys.stderr)
        return 1

    reports = sorted(glob.glob(os.path.join(args.results_dir, "*/coverage.cobertura.xml")))
    if not reports:
        print("ERROR: no coverage.cobertura.xml reports found", file=sys.stderr)
        return 1

    totals = {assembly: {"covered": 0, "valid": 0} for assembly in ASSEMBLIES}
    for report in reports:
        root = ET.parse(report).getroot()
        for cls in root.iter("class"):
            class_name = cls.get("name") or ""
            for assembly in ASSEMBLIES:
                if belongs_to_assembly(class_name, assembly):
                    lines = cls.find("lines")
                    class_lines = list(lines) if lines is not None else []
                    totals[assembly]["covered"] += sum(
                        1 for line in class_lines if int(line.get("hits") or 0) > 0
                    )
                    totals[assembly]["valid"] += len(class_lines)
                    break

    failed = False
    summary = ["## Coverage gate", "", "| Assembly | Line coverage | Minimum | Result |", "|---|---|---|---|"]
    for assembly, minimum in ASSEMBLIES.items():
        covered = totals[assembly]["covered"]
        valid = totals[assembly]["valid"]
        if valid == 0:
            print(f"ERROR: no lines measured for {assembly}", file=sys.stderr)
            failed = True
            summary.append(f"| {assembly} | no lines measured | {minimum:.0%} | FAIL |")
            continue
        rate = covered / valid
        result = "FAIL" if rate < minimum else "PASS"
        print(f"{result}: {assembly}: {rate:.2%} ({covered}/{valid}) minimum {minimum:.0%}")
        summary.append(f"| {assembly} | {rate:.2%} ({covered}/{valid}) | {minimum:.0%} | {result} |")
        if rate < minimum:
            failed = True

    step_summary = os.environ.get("GITHUB_STEP_SUMMARY")
    if step_summary:
        with open(step_summary, "a", encoding="utf-8") as handle:
            handle.write("\n".join(summary) + "\n")

    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
