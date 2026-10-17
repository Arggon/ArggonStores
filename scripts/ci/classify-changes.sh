#!/usr/bin/env bash
# Classify a PR's changed paths for the path-filtered checks of azure-pipelines.yml
# (`changes` job, step `diff`). Reads newline-separated paths on stdin, as from
# `git diff --name-only --no-renames HEAD^1 HEAD` (both sides of a rename), and
# prints `web=…`, `gate=…`, `tests=…` lines:
#
#   web=true    a Blazor web path or this pipeline changed (css-bundle runs)
#   gate=true   the merge gate, its harnesses or this pipeline changed
#               (merge-pr-harness runs)
#   tests=false ONLY for a PullRequest build with a non-empty change set whose
#               every path is tracker/docs prose: ArggonManager/** or docs/**/*.md.
#               Then ci/e2e short-circuit their steps but still post SUCCESS.
#               Anything else (code, config, scripts, tests, this pipeline,
#               an empty diff, a non-PR build) gives tests=true.
#
# Usage: scripts/ci/classify-changes.sh BUILD_REASON < paths
# Tests: scripts/tests/classify-changes.test.sh
#
# Never pipe into `grep -q` here: under `set -o pipefail`, grep -q exits at its
# first match, the writer gets SIGPIPE (141) on a large list, and the failed
# pipeline flips the verdict (task-ci-skip-tests-on-tracker-only-prs review:
# a 1,000-file code PR got tests=false). Here-strings have no writer process.
set -euo pipefail

reason="${1:-}"
paths="$(cat)"

web=false; gate=false; tests=true
if grep -qE '^(src/blazor/ArggonStores\.Web/|azure-pipelines\.yml$)' <<<"$paths"; then web=true; fi
if grep -qE '^(scripts/merge-pr\.sh$|scripts/tests/|scripts/ci/|azure-pipelines\.yml$)' <<<"$paths"; then gate=true; fi
if [ "$reason" = "PullRequest" ] && [ -n "$paths" ] \
  && ! grep -qvE '^(ArggonManager/|docs/.+\.md$)' <<<"$paths"; then
  tests=false
fi

printf 'web=%s\ngate=%s\ntests=%s\n' "$web" "$gate" "$tests"
