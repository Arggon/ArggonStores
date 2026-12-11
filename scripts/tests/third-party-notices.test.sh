#!/usr/bin/env bash

set -uo pipefail

root="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"

python3 -I - "$root" <<'PY'
import copy
import importlib.util
import json
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

root = Path(sys.argv[1])
passed = failed = 0


def check(name, condition, detail=""):
    global passed, failed
    if condition:
        passed += 1
        print(f"ok   {name}")
    else:
        failed += 1
        print(f"FAIL {name}{(' (' + detail + ')') if detail else ''}")


spec = importlib.util.spec_from_file_location(
    "third_party_notices", root / "scripts/oss/third-party-notices.py")
generator = importlib.util.module_from_spec(spec)
spec.loader.exec_module(generator)

key = generator.runtime_version_key
differences = generator.runtime_pack_differences
image_path = generator.RUNTIME_COMPONENTS["src/blazor/ArggonStores.Web"]["notices_in_image"]

TEXT = (
    ".NET Runtime uses third-party libraries.\n"
    "\n"
    "License notice for One\n"
    "--------------------\n"
    "\n"
    "MIT text of one.\n"
    "\n"
    "License notice for One\n"
    "\n"
    "---\n"
    "More text of one.\n"
    "\n"
    "Third party notice for Two -\n"
    "A second line\n"
    "---------------------------\n"
    "\n"
    "Text of two.\n"
    "\n"
    "License for Two\n"
    "\n"
    "John Doe\n"
    "\n"
    "Notice for Three\n"
    "----------------\n"
    "\n"
    "BSD text of three.\n"
)
ONE = (
    "License notice for One\n--------------------\n\nMIT text of one.\n"
    "\nLicense notice for One\n\n---\nMore text of one.\n\n"
)
THREE = "Notice for Three\n----------------\n\nBSD text of three.\n"

live = generator.parse_notices(TEXT)
older = generator.parse_notices(TEXT.replace("\n" + THREE, ""))
lines = TEXT.split("\n")

check("every heading wording in use starts a notice, and only a heading does",
      [component["title"] for component in live["components"]]
      == ["License notice for One", "Third party notice for Two - A second line", "Notice for Three"])
check("each notice is found at the line of its heading",
      [component["line"] for component in live["components"]] == [3, 13, 23])
check("a title written over two lines becomes one title",
      [component["name"] for component in live["components"]] == ["One", "Two - A second line", "Three"])
check("the introduction and the notices cover the whole file, each part once",
      [live["preamble"]] + [component["digest"] for component in live["components"]]
      == [generator.notice_digest("\n".join(lines[before:after]))
          for before, after in ((0, 2), (2, 12), (12, 22), (22, len(lines)))])


def rejected(call):
    try:
        call()
        return False
    except generator.NoticeError:
        return True


folder = Path(tempfile.mkdtemp())
try:
    pack = folder / "THIRD-PARTY-NOTICES.TXT"
    pack.write_bytes(b"\xef\xbb\xbf" + TEXT.replace("\n", "\r\n").encode("utf-8"))
    check("a byte order mark and CRLF line endings change no digest", generator.read_runtime_pack_notices(pack) == live)
    pack.write_bytes(b"\xff\xfe" + TEXT.encode("utf-16-le"))
    check("a file that is not UTF-8 is rejected", rejected(lambda: generator.read_runtime_pack_notices(pack)))

    def pin_of(parsed, version="10.0.14"):
        return {
            "preamble": parsed["preamble"],
            "components": [
                {"title": component["title"], "license": ["MIT"], "notices": {component["digest"]: version}}
                for component in parsed["components"]
            ],
        }

    pinned = pin_of(live)
    check("a pack that matches the pin has no difference", differences(live, pinned, key("10.0.14")) == [])

    added = generator.parse_notices(TEXT + "\nLicense notice for Four\n--------------------\n\nText of four.\n")
    check("a notice the pack adds is reported with its line",
          differences(added, pinned, key("10.0.16")) == ["added: 'Four' (line 28)"])

    dropped = older
    check("a notice the pack drops is reported", differences(dropped, pinned, key("10.0.16")) == ["removed: 'Three'"])

    changed = generator.parse_notices(TEXT.replace("MIT text of one.", "MIT text of one, changed."))
    check("a notice whose text changed is reported with its line",
          differences(changed, pinned, key("10.0.16")) == ["text changed: 'One' (line 3)"])

    retired = copy.deepcopy(pinned)
    retired["components"][2]["until"] = "10.0.14"
    check("a notice recorded as gone that the pack still carries is reported",
          differences(live, retired, key("10.0.16")) == ["back after being recorded as gone: 'Three' (line 23)"])

    younger = copy.deepcopy(pinned)
    younger["components"][2]["since"] = "10.0.16"
    check("a notice recorded from a later runtime may be missing from an older pack",
          differences(dropped, younger, key("10.0.14")) == [])
    check("and has to be in the later pack", differences(dropped, younger, key("10.0.16")) == ["removed: 'Three'"])

    introduction = dict(live, preamble="0" * 64)
    check("a change of the introduction is reported",
          differences(introduction, pinned, key("10.0.16")) == ["the introduction of the file changed"])

    unknown = generator.parse_notices(TEXT.replace("Notice for Three\n", "Attribution notice for Three\n"))
    check("a heading wording the parser does not know never hides text",
          differences(unknown, pinned, key("10.0.16"))
          == ["text changed: 'Two - A second line' (line 13)", "removed: 'Three'"])

    generator.RUNTIME_PACK_PIN_PATH = folder / "runtime-pack-notices.json"

    def refresh(parsed, pin, version):
        report = generator.refresh_runtime_pack_pin(parsed, pin, version, key(version))
        return report, json.loads(generator.RUNTIME_PACK_PIN_PATH.read_text(encoding="utf-8"))

    def notice(pin, name):
        return next(component for component in pin["components"]
                    if generator.notice_name(component["title"]) == name)

    report, pin = refresh(live, {"preamble": "", "components": []}, "10.0.16")
    check("the first refresh records every notice without a license and without a runtime range",
          [component["license"] for component in pin["components"]] == [None] * 3
          and not any("since" in component for component in pin["components"]))
    check("and reports each one as needing a license identifier",
          len(report) == 3 and all(item.startswith("added, it needs a license identifier: ") for item in report))
    check("the notices are written sorted by name",
          [generator.notice_name(component["title"]) for component in pin["components"]]
          == ["One", "Three", "Two - A second line"])

    report, pin = refresh(live, pin_of(older), "10.0.16")
    check("a notice that appears in a later runtime is expected from that runtime on",
          notice(pin, "Three").get("since") == "10.0.16" and notice(pin, "Three")["license"] is None)
    check("and the notices already known keep their license", notice(pin, "One")["license"] == ["MIT"])

    report, pin = refresh(generator.parse_notices(TEXT.replace("Text of two.", "Text of two, changed.")),
                          pin, "10.0.17")
    check("a notice whose text changed keeps every text, each with the runtime that carried it",
          sorted(notice(pin, "Two - A second line")["notices"].values()) == ["10.0.14", "10.0.17"]
          and notice(pin, "Two - A second line")["license"] == ["MIT"])
    check("and the refresh says that the license identifier was kept",
          any(item.startswith("text changed, the license identifier was kept: 'Two - A second line'")
              for item in report))

    gone = generator.parse_notices(TEXT.replace(ONE, ""))
    report, pin = refresh(gone, pin, "10.0.18")
    check("a notice the pack drops is expected until the runtime that dropped it",
          notice(pin, "One")["until"] == "10.0.18")
    check("the refreshed pin matches the pack", differences(gone, pin, key("10.0.18")) == [])
    report, pin = refresh(live, pin, "10.0.19")
    check("a notice that comes back is expected again", "until" not in notice(pin, "One"))

    before = json.dumps(pin, sort_keys=True)
    report, pin = refresh(older, pin, "10.0.14")
    check("refreshing against an older pack changes nothing while the missing notice is recorded from a later runtime",
          json.dumps(pin, sort_keys=True) == before and report == [])

    report, pin = refresh(live, {"preamble": "", "components": []}, "10.0.16")
    report, pin = refresh(older, pin, "10.0.14")
    check("a pin created from the newest runtime records the runtime a missing notice appears from",
          notice(pin, "Three").get("since") == "10.0.16")
    check("and that pin matches both packs",
          differences(older, pin, key("10.0.14")) == [] and differences(live, pin, key("10.0.16")) == [])

    generator.RUNTIME_PACK_PIN_PATH = root / "scripts/oss/runtime-pack-notices.json"

    broken = copy.deepcopy(pin)
    broken["components"][0]["notices"] = {"not-a-digest": "10.0.14"}
    check("a digest that is not written as SHA-256 hex is rejected",
          rejected(lambda: generator.validate_runtime_pack_pin(broken)))
    broken = copy.deepcopy(pin)
    broken["components"][0]["until"] = "ten"
    check("a runtime version that cannot be compared is rejected",
          rejected(lambda: generator.validate_runtime_pack_pin(broken)))
    broken = copy.deepcopy(pin)
    broken["components"][0]["license"] = ["MIT!"]
    check("a license identifier with odd characters is rejected",
          rejected(lambda: generator.validate_runtime_pack_pin(broken)))
    broken = copy.deepcopy(pin)
    broken["components"][0]["license"] = None
    check("a notice that still has no license identifier is valid data",
          not rejected(lambda: generator.validate_runtime_pack_pin(broken)))
    broken["components"].append(copy.deepcopy(broken["components"][0]))
    check("the same notice pinned twice is rejected",
          rejected(lambda: generator.validate_runtime_pack_pin(broken)))

    check("the final stage of the web Dockerfile copies the notices to the declared path",
          not rejected(lambda: generator.verify_runtime_pack_notices_in_image(
              "src/blazor/ArggonStores.Web/Dockerfile", image_path)))

    generator.ROOT = folder
    dockerfile = folder / "Dockerfile"
    dockerfile.write_text(
        "FROM sdk AS build\nFROM nginx\nCOPY --from=build /app/publish/wwwroot /usr/share/nginx/html\n",
        encoding="utf-8", newline="\n")
    check("a Dockerfile that leaves the notices out is rejected",
          rejected(lambda: generator.verify_runtime_pack_notices_in_image("Dockerfile", image_path)))
    dockerfile.write_text(f"FROM sdk AS build\nFROM nginx\nCOPY notices.txt {image_path}\n",
                          encoding="utf-8", newline="\n")
    check("a copy from the build context instead of a stage is rejected",
          rejected(lambda: generator.verify_runtime_pack_notices_in_image("Dockerfile", image_path)))
    dockerfile.write_text(f"FROM sdk AS build\nCOPY notices.txt {image_path}\nFROM nginx\n",
                          encoding="utf-8", newline="\n")
    check("a copy that lands in a build stage is rejected",
          rejected(lambda: generator.verify_runtime_pack_notices_in_image("Dockerfile", image_path)))
    generator.ROOT = root
finally:
    shutil.rmtree(folder, ignore_errors=True)

committed = json.loads((root / "scripts/oss/runtime-pack-notices.json").read_text(encoding="utf-8"))
check("the committed pin is valid", not rejected(lambda: generator.validate_runtime_pack_pin(committed)))

markdown = (root / "THIRD-PARTY-NOTICES.md").read_text(encoding="utf-8")
table = markdown.split("| Notice | License |\n| --- | --- |\n", 1)[1].split("\n\n", 1)[0].split("\n")
rows = {cells[0]: cells[1]
        for cells in ([cell.strip() for cell in row.strip("|").split(" | ")] for row in table)}
expected = {
    generator.notice_name(component["title"]).replace("|", "\\|"): ", ".join(component["license"])
    for component in committed["components"]
    if component.get("until") is None
}
check("THIRD-PARTY-NOTICES.md lists every pinned notice with its license identifier", rows == expected)
check("and names the path of the copy inside the image", f"`{image_path}`" in markdown)

stack = (root / ".github/workflows/ci.yml").read_text(encoding="utf-8").split("  stack:", 1)[1]
check("the stack job of CI compares the copy inside the image with the pack of the same SDK",
      "name: Check the runtime pack notices in the web image" in stack
      and 'test "$pack" = "$image"' in stack and image_path in stack)


def cli(*arguments):
    return subprocess.run([sys.executable, "-I", str(root / "scripts/oss/third-party-notices.py"), *arguments],
                          capture_output=True, text=True).returncode


check("--check and --refresh-runtime-pack exclude each other", cli("--check", "--refresh-runtime-pack") == 2)
check("an unknown argument is rejected", cli("--nonsense") == 2)

print()
print(f"third-party-notices: {passed} passed, {failed} failed")
sys.exit(1 if failed else 0)
PY
