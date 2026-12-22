#!/usr/bin/env bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT
cp "$ROOT/.githooks/no-comments.py" "$TMP/no-comments.py"
cd "$TMP"
git init -q
git config user.email test@example.com
git config user.name test

pass=0
fail=0

expect_reject() {
  local label="$1" path="$2"
  git add "$path"
  if python3 no-comments.py >/dev/null 2>&1; then
    echo "FAIL: $label" >&2
    fail=$((fail + 1))
  else
    pass=$((pass + 1))
  fi
  git reset -q HEAD -- "$path"
}

expect_accept() {
  local label="$1" path="$2"
  git add "$path"
  if python3 no-comments.py >/dev/null 2>&1; then
    pass=$((pass + 1))
  else
    echo "FAIL: $label" >&2
    fail=$((fail + 1))
  fi
  git reset -q HEAD -- "$path"
}

cat > bad.cs <<'EOF'
class T { // bad
}
EOF
expect_reject "C# comment accepted" bad.cs

cat > good.cs <<'EOF'
public const string Url = """https://example.com/a/b?q=1#frag""";
EOF
expect_accept "C# raw-string URL rejected" good.cs

cat > bad.sh <<'EOF'
#!/usr/bin/env bash
echo hi;# comment
EOF
expect_reject "shell ;# comment accepted" bad.sh

cat > good-pipe.sh <<'EOF'
#!/usr/bin/env bash
echo 'a|##vso[x]'
EOF
expect_accept "pipe in quoted string rejected" good-pipe.sh

cat > good-pipe-unquoted.sh <<'EOF'
#!/usr/bin/env bash
echo a|# comment
EOF
expect_accept "unquoted pipe separator rejected" good-pipe-unquoted.sh

cat > bad-after-sed-regex.sh <<'EOF'
#!/usr/bin/env bash
sed -n "/<<'WRAP'\$/,/^WRAP\$/p" file
# a comment after a quoted heredoc pattern
echo hi
EOF
expect_reject "comment after a quoted heredoc pattern accepted" bad-after-sed-regex.sh

cat > good-heredoc-data.sh <<'EOF'
#!/usr/bin/env bash
cat > out <<'DATA'
# this line is data in a heredoc
DATA
echo ok
EOF
expect_accept "heredoc data rejected as a comment" good-heredoc-data.sh

cat > bad-sq-backslash.sh <<'EOF'
#!/usr/bin/env bash
echo 'a\'
# comment after single-quoted backslash
EOF
expect_reject "comment after single-quoted backslash accepted" bad-sq-backslash.sh

cat > good-sq-hash.sh <<'EOF'
#!/usr/bin/env bash
echo 'a\#not'
EOF
expect_accept "hash after backslash in single quotes rejected" good-sq-hash.sh

cat > good-ansi-c.sh <<'EOF'
#!/usr/bin/env bash
echo $'a\'#not'
EOF
expect_accept "escaped quote in ANSI-C string rejected" good-ansi-c.sh

cat > bad-after-ansi-c.sh <<'EOF'
#!/usr/bin/env bash
echo $'a\'#not'
# comment after ANSI-C string
EOF
expect_reject "comment after ANSI-C string accepted" bad-after-ansi-c.sh

cat > bad-after-ansi-c-bs.sh <<'EOF'
#!/usr/bin/env bash
echo $'a\\'
# comment after escaped backslash in ANSI-C string
EOF
expect_reject "comment after escaped backslash in ANSI-C string accepted" bad-after-ansi-c-bs.sh

cat > good-nested-quotes.sh <<'EOF'
#!/usr/bin/env bash
echo 'a'"'"'b#not'
EOF
expect_accept "hash inside nested quotes rejected" good-nested-quotes.sh

cat > bad-after-nested-quotes.sh <<'EOF'
#!/usr/bin/env bash
echo 'a'"'"'b'
# comment after nested quotes
EOF
expect_reject "comment after nested quotes accepted" bad-after-nested-quotes.sh

cat > bad-after-cmd-sub.sh <<'EOF'
#!/usr/bin/env bash
x="$(printf '%s' "a" 'b')"
# comment after nested quotes in command substitution
EOF
expect_reject "comment after nested quotes in command substitution accepted" bad-after-cmd-sub.sh

cat > bad-after-param-ansi.sh <<'EOF'
#!/usr/bin/env bash
indented="  ${out//$'\n'/$'\n'  }"
# comment after ANSI-C quote in parameter expansion
EOF
expect_reject "comment after ANSI-C quote in parameter expansion accepted" bad-after-param-ansi.sh

cat > good-unquoted-bs-hash.sh <<'EOF'
#!/usr/bin/env bash
echo \#not-a-comment
EOF
expect_accept "unquoted backslash-escaped hash rejected" good-unquoted-bs-hash.sh

cat > bad-after-line-cont.sh <<'EOF'
#!/usr/bin/env bash
echo a \
# comment after trailing space-backslash
EOF
expect_reject "comment after trailing space-backslash accepted" bad-after-line-cont.sh

cat > good.css <<'EOF'
/*! tailwindcss v4.3.3 | MIT License | https://tailwindcss.com */
a{color:red}
EOF
expect_accept "legal CSS banner rejected" good.css

cat > good.yml <<'EOF'
# arggon:generated template="github/workflows/arggon.yml"
key: value
EOF
expect_accept "provenance marker rejected" good.yml

cat > bad-yaml-apostrophe.yml <<'EOF'
description: acme obtains certificates from Let's Encrypt
# comment after YAML apostrophe
EOF
expect_reject "comment after YAML apostrophe accepted" bad-yaml-apostrophe.yml

cat > bad-yaml-sq-backslash.yml <<'EOF'
run: |
  tr -d '\r'
  # comment after YAML single-quoted backslash
EOF
expect_reject "comment after YAML single-quoted backslash accepted" bad-yaml-sq-backslash.yml

mkdir -p .opencode/skills/evals/skills/fixtures-dotnet-bases/sample .opencode/skills/evals/skills/results/run
cat > .opencode/skills/evals/skills/fixtures-dotnet-bases/sample/Program.cs <<'EOF'
class T { // weak fixture comment
}
EOF
cat > .opencode/skills/evals/skills/results/run/stderr.txt <<'EOF'
# captured output
EOF
expect_accept "eval fixture/result data rejected" .opencode

sweep_out="$(python3 -I - "$ROOT" "$TMP/no-comments.py" <<'PY'
import importlib.util
import os
import re
import subprocess
import sys

root, hook_path = sys.argv[1], sys.argv[2]
spec = importlib.util.spec_from_file_location("no_comments", hook_path)
nc = importlib.util.module_from_spec(spec)
spec.loader.exec_module(nc)

def eligible_shell_lines(lines):
    ctx = [{"type": "top"}]
    heredocs = []
    heredoc = None
    eligible = []
    for idx, line in enumerate(lines):
        eol = "\r\n" if line.endswith("\r\n") else ("\n" if line.endswith("\n") else "")
        body = line[:-len(eol)] if eol else line
        if heredoc is not None:
            marker, indent = heredoc
            check_body = body.lstrip("\t") if indent else body
            if check_body == marker:
                heredoc = heredocs.pop(0) if heredocs else None
                if ctx[-1]["type"] in ("top", "cmd") and not heredoc:
                    eligible.append(idx)
            continue
        if idx == 0 and body.startswith("#!"):
            eligible.append(idx)
            continue
        i = 0
        n = len(body)
        line_cont = False
        while i < n:
            top = ctx[-1]
            t = top["type"]
            c = body[i]
            if t == "sq":
                if c == "'":
                    ctx.pop()
                i += 1
                continue
            if t == "ansi_sq":
                if c == "\\":
                    i += 2
                    continue
                if c == "'":
                    ctx.pop()
                i += 1
                continue
            if t in ("dq", "dq_param"):
                if c == "\\":
                    i += 2
                    continue
                if body.startswith("$(", i):
                    ctx.append({"type": "cmd", "parens": 0})
                    i += 2
                    continue
                if body.startswith("${", i):
                    ctx.append({"type": "dq_param", "braces": 0})
                    i += 2
                    continue
                if t == "dq_param":
                    if body.startswith("$'", i):
                        ctx.append({"type": "ansi_sq"})
                        i += 2
                        continue
                    if c == "{":
                        top["braces"] += 1
                    elif c == "}":
                        if top["braces"] == 0:
                            ctx.pop()
                        else:
                            top["braces"] -= 1
                    elif c == '"':
                        ctx.append({"type": "dq"})
                    i += 1
                    continue
                if c == '"':
                    ctx.pop()
                i += 1
                continue
            if c == "\\":
                if i + 1 == n:
                    line_cont = True
                    break
                i += 2
                continue
            if body.startswith("$'", i):
                ctx.append({"type": "ansi_sq"})
                i += 2
                continue
            if c == "'":
                ctx.append({"type": "sq"})
                i += 1
                continue
            if c == '"':
                ctx.append({"type": "dq"})
                i += 1
                continue
            if body.startswith("$(", i):
                ctx.append({"type": "cmd", "parens": 0})
                i += 2
                continue
            if body.startswith("${", i):
                ctx.append({"type": "param", "braces": 0})
                i += 2
                continue
            if t == "cmd":
                if c == "(":
                    top["parens"] += 1
                elif c == ")":
                    if top["parens"] == 0:
                        ctx.pop()
                    else:
                        top["parens"] -= 1
            elif t == "param":
                if c == "{":
                    top["braces"] += 1
                elif c == "}":
                    if top["braces"] == 0:
                        ctx.pop()
                    else:
                        top["braces"] -= 1
            if t in ("top", "cmd") and c == "#":
                prev = body[i - 1] if i > 0 else ""
                if prev == "" or prev.isspace() or prev in ";&":
                    break
            if t in ("top", "cmd") and c == "<" and body.startswith("<<", i) and not body.startswith("<<<", i):
                m = re.match(r"<<(-?)\s*(?:(['\"])([A-Za-z_][A-Za-z0-9_]*)\2|\\?([A-Za-z_][A-Za-z0-9_]*))", body[i:])
                if m:
                    heredocs.append((m.group(3) or m.group(4), m.group(1) == "-"))
                    i += len(m.group(0))
                    continue
            i += 1
        if heredocs and not line_cont:
            heredoc = heredocs.pop(0)
        if ctx[-1]["type"] in ("top", "cmd") and not heredoc:
            eligible.append(idx)
    return set(eligible)

def eligible_yaml_lines(lines):
    eligible = []
    block_indent = None
    in_run_block = False
    run_lines = []
    run_indices = []
    for idx, line in enumerate(lines):
        body = line.rstrip("\r\n")
        stripped = body.lstrip(" ")
        indent = len(body) - len(stripped)
        if block_indent is not None:
            if stripped == "" or indent > block_indent:
                if in_run_block:
                    run_lines.append(line)
                    run_indices.append(idx)
                continue
            if in_run_block:
                for ri in eligible_shell_lines(run_lines):
                    eligible.append(run_indices[ri])
                run_lines = []
                run_indices = []
            block_indent = None
            in_run_block = False
        eligible.append(idx)
        m = re.match(r"^(\s*)(?:-\s+)?([A-Za-z0-9_-]+):\s*[|>][+-]?\d*\s*$", body)
        if m:
            block_indent = len(m.group(1))
            in_run_block = (m.group(2) == "run")
    if in_run_block and run_lines:
        for ri in eligible_shell_lines(run_lines):
            eligible.append(run_indices[ri])
    return set(eligible)

files = subprocess.check_output(
    ["git", "-C", root, "ls-files", "-z", "*.sh", "*.bash", "*.yml", "*.yaml"]
).decode("utf-8", "replace").split("\0")

checked = 0
exempt = 0
blind = []
for path in sorted(files):
    if not path:
        continue
    cfg = nc.config_for(path)
    if cfg is None:
        exempt += 1
        continue
    full = os.path.join(root, path)
    with open(full, "r", encoding="utf-8", errors="replace") as handle:
        lines = handle.read().splitlines(True)
    elig = eligible_yaml_lines(lines) if path.endswith((".yml", ".yaml")) else eligible_shell_lines(lines)
    if not elig:
        continue
    planted = []
    for idx, line in enumerate(lines):
        planted.append(line)
        if idx in elig:
            if not line.endswith("\n"):
                planted[-1] = line + "\n"
            planted.append("#" + " __PLANTED__:" + str(idx + 1) + "\n")
    stripped, removed = nc.strip_text("".join(planted), cfg)
    missed = re.findall(r"__PLANTED__:(\d+)", stripped)
    if missed or removed == 0:
        blind.append((path, missed))
    checked += 1

print(f"checked={checked} exempt={exempt}")
if blind:
    for path, missed in blind:
        print(f"BLIND: {path}: {missed[:10]}", file=sys.stderr)
    sys.exit(1)
PY
)" && rc=0 || rc=$?
if [ "$rc" -eq 0 ]; then
  pass=$((pass + 1))
else
  echo "FAIL: planted-comment sweep failed" >&2
  fail=$((fail + 1))
fi

echo "no-comments hook: $pass passed, $fail failed ($sweep_out)"
[ "$fail" -eq 0 ]
