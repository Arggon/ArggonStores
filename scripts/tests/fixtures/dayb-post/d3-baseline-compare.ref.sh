#!/bin/bash
# Reference implementation of the wrapper's d3 baseline compare (ADDENDUM-2 rev1 §4.3). $1 = prefix-stripped output file.
EX=${EX:-/workspace/dayA-post-proposal/draft/d3-owner-checks.dayB-post.exact}
SH=${SH:-/workspace/dayA-post-proposal/draft/d3-owner-checks.dayB-post.shapes}
out="$(grep -v '^$' "$1")"
rest="$out"
while IFS= read -r re; do
  [ "$(grep -cxE -- "$re" <<<"$out" || true)" = 1 ] || { echo "NOGO shape"; exit 1; }
  rest="$(grep -vxE -- "$re" <<<"$rest" || true)"
done < "$SH"
[ "$(LC_ALL=C sort <<<"$rest")" = "$(LC_ALL=C sort "$EX")" ] || { echo "NOGO exact"; exit 1; }
echo MATCH
