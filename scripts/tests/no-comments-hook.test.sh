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
cat > bad.cs <<'EOF'
class T { // bad
}
EOF
git add bad.cs
if python3 no-comments.py >/dev/null 2>&1; then
    echo "FAIL: C# comment accepted" >&2
    exit 1
fi
git reset -q HEAD -- bad.cs
cat > good.cs <<'EOF'
public const string Url = """https://example.com/a/b?q=1#frag""";
EOF
git add good.cs
python3 no-comments.py >/dev/null 2>&1 || { echo "FAIL: C# raw-string URL rejected" >&2; exit 1; }
git reset -q HEAD -- good.cs
cat > bad.sh <<'EOF'
#!/usr/bin/env bash
echo hi;# comment
EOF
git add bad.sh
if python3 no-comments.py >/dev/null 2>&1; then
    echo "FAIL: shell ;# comment accepted" >&2
    exit 1
fi
git reset -q HEAD -- bad.sh
cat > good-pipe.sh <<'EOF'
#!/usr/bin/env bash
echo 'a|##vso[x]'
EOF
git add good-pipe.sh
python3 no-comments.py >/dev/null 2>&1 || { echo "FAIL: pipe in quoted string rejected" >&2; exit 1; }
git reset -q HEAD -- good-pipe.sh
cat > good-pipe-unquoted.sh <<'EOF'
#!/usr/bin/env bash
echo a|# comment
EOF
git add good-pipe-unquoted.sh
python3 no-comments.py >/dev/null 2>&1 || { echo "FAIL: unquoted pipe separator rejected" >&2; exit 1; }
git reset -q HEAD -- good-pipe-unquoted.sh
cat > bad-after-sed-regex.sh <<'EOF'
#!/usr/bin/env bash
sed -n "/<<'WRAP'\$/,/^WRAP\$/p" file
# a comment after a quoted heredoc-looking pattern
echo hi
EOF
git add bad-after-sed-regex.sh
if python3 no-comments.py >/dev/null 2>&1; then
    echo "FAIL: comment after a quoted heredoc pattern accepted" >&2
    exit 1
fi
git reset -q HEAD -- bad-after-sed-regex.sh
cat > good-heredoc-data.sh <<'EOF'
#!/usr/bin/env bash
cat > out <<'DATA'
# this line is data in a heredoc
DATA
echo ok
EOF
git add good-heredoc-data.sh
python3 no-comments.py >/dev/null 2>&1 || { echo "FAIL: heredoc data rejected as a comment" >&2; exit 1; }
git reset -q HEAD -- good-heredoc-data.sh
cat > good.css <<'EOF'
/*! tailwindcss v4.3.3 | MIT License | https://tailwindcss.com */
a{color:red}
EOF
git add good.css
python3 no-comments.py >/dev/null 2>&1 || { echo "FAIL: legal CSS banner rejected" >&2; exit 1; }
git reset -q HEAD -- good.css
cat > good.yml <<'EOF'
# arggon:generated template="github/workflows/arggon.yml"
key: value
EOF
git add good.yml
python3 no-comments.py >/dev/null 2>&1 || { echo "FAIL: provenance marker rejected" >&2; exit 1; }
git reset -q HEAD -- good.yml
mkdir -p .opencode/skills/evals/skills/fixtures-dotnet-bases/sample .opencode/skills/evals/skills/results/run
cat > .opencode/skills/evals/skills/fixtures-dotnet-bases/sample/Program.cs <<'EOF'
class T { // weak fixture comment
}
EOF
cat > .opencode/skills/evals/skills/results/run/stderr.txt <<'EOF'
# captured output
EOF
git add .opencode
python3 no-comments.py >/dev/null 2>&1 || { echo "FAIL: eval fixture/result data rejected" >&2; exit 1; }
git reset -q HEAD -- .opencode
echo "no-comments hook: accept/reject fixtures passed"
