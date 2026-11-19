#!/usr/bin/env bash
# Classify a PR's changed paths for the path-filtered checks of azure-pipelines.yml
# (`ci` job, step `diff`). Reads newline-separated paths on stdin, as from
# `git diff --name-only --no-renames HEAD^1 HEAD` (both sides of a rename), and
# prints `web=…`, `gate=…`, `tests=…`, `format=…` lines:
#
#   web=true    a Blazor web path or this pipeline changed (css-bundle runs)
#   gate=true   the merge gate, its harnesses or this pipeline changed
#               (merge-pr-harness runs)
#   format=false only for a PullRequest build with a non-empty change set whose
#               paths cannot introduce C# formatting/analyzer drift: no .cs,
#               project/props/targets/slnx, .editorconfig or global.json
#               (task-ci-trim-fixed-ci-overhead; anything else keeps format=true).
#   tests=false ONLY for a PullRequest build with a non-empty change set whose
#               every path is tracker/docs prose: ArggonManager/**, docs/**/*.md,
#               a repo-root *.md other than README.md / AGENTS.md / CLAUDE.md
#               (those drive agents, arggon doctor and managed docs, so they always
#               test), or .github/ISSUE_TEMPLATE/**.
#               Then the ci job short-circuits its steps but still posts SUCCESS.
#               Anything else (code, config, scripts, tests, this pipeline,
#               an empty diff, a non-PR build) gives tests=true.
#
# Merge-commit guard (#688, review of #681): tests=false additionally needs
# HEAD to be a two-parent merge whose second parent is the PR's head commit,
# i.e. the refs/pull/N/merge commit, so HEAD^1..HEAD really is the PR's whole
# change set. Otherwise (a build of the PR head itself, a one-parent HEAD, a
# merge of something else, a missing PR sha) HEAD^1..HEAD may be only the last
# commit: a code PR ending in a board commit would look tracker-only. Fail closed.
#
# Usage: scripts/ci/classify-changes.sh BUILD_REASON [PR_SOURCE_SHA HEAD_PARENTS] < paths
#   PR_SOURCE_SHA  $(System.PullRequest.SourceCommitId)
#   HEAD_PARENTS   space-separated parents of HEAD (`git rev-list --parents -n 1 HEAD`
#                  minus the first field)
# Tests: scripts/tests/classify-changes.test.sh
#
# Never pipe into `grep -q` here: under `set -o pipefail`, grep -q exits at its
# first match, the writer gets SIGPIPE (141) on a large list, and the failed
# pipeline flips the verdict (task-ci-skip-tests-on-tracker-only-prs review:
# a 1,000-file code PR got tests=false). Here-strings have no writer process.
set -euo pipefail

reason="${1:-}"
pr_sha="${2:-}"
head_parents="${3:-}"
paths="$(cat)"

merge_ok=false
read -r -a parents <<<"$head_parents" || true
if [ -n "$pr_sha" ] && [ "${#parents[@]}" -eq 2 ] && [ "${parents[1]}" = "$pr_sha" ]; then merge_ok=true; fi

web=false; gate=false; tests=true; format=true
if grep -qE '^(src/blazor/ArggonStores\.Web/|azure-pipelines\.yml$)' <<<"$paths"; then web=true; fi
if grep -qE '^(scripts/merge-pr\.sh$|scripts/tests/|scripts/ci/|scripts/deploy/|azure-pipelines\.yml$)' <<<"$paths"; then gate=true; fi
if [ "$reason" = "PullRequest" ] && [ "$merge_ok" = true ] && [ -n "$paths" ] \
  && ! grep -qvE '^(ArggonManager/|docs/.+\.md$|[^/]+\.md$|\.github/ISSUE_TEMPLATE/)' <<<"$paths" \
  && ! grep -qE '^(README|AGENTS|CLAUDE)\.md$' <<<"$paths"; then
  tests=false
fi
# Format gate: only paths that can carry C# formatting/analyzer drift need it.
if [ "$reason" = "PullRequest" ] && [ "$merge_ok" = true ] && [ -n "$paths" ] \
  && ! grep -qE '(\.cs$|\.csproj$|\.props$|\.targets$|\.slnx?$|\.editorconfig$|(^|/)global\.json$|(^|/)Directory\.(Build|Packages)\.Props$)' <<<"$paths"; then
  format=false
fi

printf 'web=%s\ngate=%s\ntests=%s\nformat=%s\n' "$web" "$gate" "$tests" "$format"
