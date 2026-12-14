#!/usr/bin/env bash

set -uo pipefail

root="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"

if ! docker compose version >/dev/null 2>&1; then
  echo "deploy-settings: docker compose is required" >&2
  exit 1
fi

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
stack="$root/compose/production"
mkdir -p "$tmp/edge" "$tmp/secrets" "$tmp/env"
: > "$tmp/edge/Caddyfile"
: > "$tmp/secrets/backup-age-identity"
: > "$tmp/env/app.env"
tr -d '\r' < "$stack/.env.example" \
  | sed "s#^STACK_DIR=.*#STACK_DIR=$tmp#; s#^APP_ENV_FILE=.*#APP_ENV_FILE=$tmp/env/app.env#" > "$tmp/stack.env"

JWT_SECRET=harness-only-value-with-more-than-32-characters docker compose -p deploysettingstest -f "$root/docker-compose.yml" \
  config --format json > "$tmp/base.json" 2> "$tmp/base.err" \
  || { echo "FAIL docker compose config rejects the self-hosting compose file: $(head -n 3 "$tmp/base.err")"; exit 1; }

docker compose -p deploysettingstest-prod -f "$stack/docker-compose.yml" --env-file "$tmp/stack.env" \
  --profile blue --profile green config --format json > "$tmp/prod.json" 2> "$tmp/prod.err" \
  || { echo "FAIL docker compose config rejects the production compose file: $(head -n 3 "$tmp/prod.err")"; exit 1; }

python3 -I - "$tmp/base.json" "$tmp/prod.json" "$root" <<'PY'
import json, os, re, sys

base = json.load(open(sys.argv[1]))
prod = json.load(open(sys.argv[2]))
root = sys.argv[3]
passed = failed = 0

def check(name, condition, detail=""):
    global passed, failed
    if condition:
        passed += 1
        print(f"ok   {name}")
    else:
        failed += 1
        print(f"FAIL {name}{(' (' + detail + ')') if detail else ''}")

exceptions = {
    "ConnectionStrings:DefaultConnection":
        'read with configuration.GetConnectionString("DefaultConnection")'
        " in src/api/ArggonStores.Infrastructure/Data/PosDbContextFactory.cs"
        " and src/api/ArggonStores.Infrastructure/Extensions/ServiceCollectionExtensions.cs,"
        " the helper quotes only the leaf name",
    "ForwardedHeaders:KnownNetworks":
        'read as section.GetSection("KnownNetworks") under GetSection("ForwardedHeaders")'
        " in src/api/ArggonStores.Api/ForwardedHeaders/ForwardedHeadersExtensions.cs,"
        " the subsection read quotes only the leaf name",
}

services = base.get("services", {})
if "api" not in services:
    print("FAIL the compose file has an api service")
    sys.exit(1)

prod_services = prod.get("services", {})
for name in ("api-blue", "api-green"):
    if name not in prod_services:
        print(f"FAIL the production compose file has an {name} service")
        sys.exit(1)

compose_keys = {key for key in services["api"].get("environment", {}) if "__" in key}
prod_keys = {
    key
    for svc in ("api-blue", "api-green")
    for key in prod_services[svc].get("environment", {})
    if "__" in key
}
app_env_keys = set()
with open(os.path.join(root, "compose/production/app.env.example"), encoding="utf-8", newline="") as handle:
    for line in handle.read().replace("\r\n", "\n").splitlines():
        if line.strip() and "__" in line.partition("=")[0]:
            app_env_keys.add(line.partition("=")[0])
keys = sorted(compose_keys | prod_keys | app_env_keys)

check("the self-hosting compose file keeps its api settings", len(compose_keys) >= 15, ", ".join(sorted(compose_keys)[:5]))
check("the production compose file keeps its api settings", len(prod_keys) >= 10, ", ".join(sorted(prod_keys)[:5]))
check("app.env.example keeps its api settings", len(app_env_keys) >= 15, ", ".join(sorted(app_env_keys)[:5]))
check("the deploy files keep their settings", len(keys) >= 35, f"found {len(keys)}")

sources = {}
for dirpath, dirnames, filenames in os.walk(os.path.join(root, "src", "api")):
    dirnames[:] = [d for d in dirnames if d not in ("bin", "obj", "Migrations")]
    for name in filenames:
        if name.endswith(".cs"):
            path = os.path.join(dirpath, name)
            with open(path, encoding="utf-8", errors="replace") as handle:
                sources[path] = handle.read()

def quoted(text, literal):
    return re.search(r'"' + re.escape(literal) + r'"', text) is not None

section_candidates = {}
def candidates_of(section):
    if section not in section_candidates:
        literal = re.compile(r'"' + re.escape(section) + r'(?:"|:|__)')
        declared = re.compile(r"\bclass\s+" + re.escape(section))
        section_candidates[section] = [path for path, text in sources.items()
                                       if literal.search(text) or declared.search(text)]
    return section_candidates[section]

def read_directly(segments):
    dotted = ":".join(segments)
    plain = ":".join(s for s in segments if not s.isdigit())
    return any(quoted(text, form) for text in sources.values() for form in {dotted, plain})

def bound_property(segments):
    rest = [s for s in segments[1:] if not s.isdigit()]
    if not rest:
        return False
    leaf = rest[-1]
    declaration = re.compile(r"\b(?:public|internal)\s+[\w?<>\[\],.\s]+?\b" + re.escape(leaf) + r"\s*\{")
    return any(declaration.search(sources[path]) for path in candidates_of(segments[0]))

unread = []
stale = []
listed = []
for key in keys:
    segments = key.split("__")
    plain = ":".join(s for s in segments if not s.isdigit())
    read = read_directly(segments) or bound_property(segments)
    if plain in exceptions:
        listed.append(key)
        if read:
            stale.append(key)
    elif not read:
        unread.append(key)

check("every deploy setting is read by the code or listed with its reason", not unread, ", ".join(unread))
check("no listed exception has become readable by the rules", not stale, ", ".join(stale))
check("every listed exception names a key the deploy files set", len(listed) == len(exceptions),
      ", ".join(sorted(set(exceptions) - {":".join(s for s in k.split("__") if not s.isdigit()) for k in listed})))

print()
print(f"deploy-settings: {passed} passed, {failed} failed")
sys.exit(1 if failed else 0)
PY
