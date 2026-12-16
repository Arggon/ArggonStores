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
cat > clean.cs <<'EOF'
public class T
{
}
EOF
cat > clean.sh <<'EOF'
#!/usr/bin/env bash
echo hi
EOF
git add .
git commit -qm base

cat > clean.cs <<'EOF'
/// #1256 Security: archive-side sanitize for authorize XML.
/// DOCTYPE/DTD/parse failures are handled by the typed FECAE parser.
public class T
{
}
EOF
git add clean.cs
git commit -qm reintroduce-past-comment
out="$(python3 no-comments.py --diff HEAD^1 2>&1)" && rc=0 || rc=$?
[ "$rc" -ne 0 ] || { echo "FAIL: reintroduced security comment accepted" >&2; exit 1; }
grep -q 'clean.cs' <<<"$out" || { echo "FAIL: gate did not name the offending file" >&2; exit 1; }
grep -q 'Delete each comment' <<<"$out" || { echo "FAIL: gate did not name the fix" >&2; exit 1; }

git reset --hard -q HEAD^1
cat > clean.sh <<'EOF'
#!/usr/bin/env bash
echo 'a|##vso[x]'
EOF
git add clean.sh
git commit -qm string-with-hash-and-pipe
python3 no-comments.py --diff HEAD^1 >/dev/null || { echo "FAIL: string content rejected as a comment" >&2; exit 1; }

mkdir -p .opencode/skills/evals/skills/fixtures-dotnet-bases/sample .opencode/skills/evals/skills/results/run
cat > .opencode/skills/evals/skills/fixtures-dotnet-bases/sample/Program.cs <<'EOF'
class T { // weak fixture comment
}
EOF
cat > .opencode/skills/evals/skills/results/run/stderr.txt <<'EOF'
# captured output
EOF
git add .opencode
git commit -qm exempt-eval-data
python3 no-comments.py --diff HEAD^1 >/dev/null || { echo "FAIL: eval fixture/result data rejected by diff gate" >&2; exit 1; }

cd "$ROOT"
bash scripts/ci/check-no-comments.sh || { echo "FAIL: CI check rejected a comment-free branch" >&2; exit 1; }
echo "no-comments diff gate: past comment rejected with named fix, string change accepted"
