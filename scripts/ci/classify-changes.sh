#!/usr/bin/env bash






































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
if grep -qE '^(scripts/merge-pr\.sh$|scripts/tests/|scripts/ci/|scripts/deploy/|azure-pipelines\.yml$|\.github/workflows/(ci-local|deploy)\.yml$)' <<<"$paths"; then gate=true; fi
if grep -qE '^(scripts/ci/run-local-ci\.sh$|scripts/tests/local-ci-entrypoint\.test\.sh$)' <<<"$paths"; then gate=true; fi
if [ "$reason" = "PullRequest" ] && [ "$merge_ok" = true ] && [ -n "$paths" ] \
  && ! grep -qvE '^(ArggonManager/|docs/.+\.md$|[^/]+\.md$|\.github/ISSUE_TEMPLATE/)' <<<"$paths" \
  && ! grep -qE '^(README|AGENTS|CLAUDE)\.md$' <<<"$paths"; then
  tests=false
fi

if [ "$reason" = "PullRequest" ] && [ "$merge_ok" = true ] && [ -n "$paths" ] \
  && ! grep -qE '(\.cs$|\.csproj$|\.props$|\.targets$|\.slnx?$|\.editorconfig$|(^|/)global\.json$|(^|/)Directory\.(Build|Packages)\.Props$)' <<<"$paths"; then
  format=false
fi

printf 'web=%s\ngate=%s\ntests=%s\nformat=%s\n' "$web" "$gate" "$tests" "$format"
