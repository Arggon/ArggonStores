#!/usr/bin/env bash
# Regenerate wwwroot/fonts/material-symbols-outlined.woff2 from the pinned full
# font and src/blazor/ArggonStores.Web/IconFont/icon-names.txt
# (bug-manager-icons-render-as-ligature-text). Run after adding an icon name;
# IconFontSubsetTest fails if the code uses a name the subset lacks or if the
# subset is stale. Needs Python 3 with fonttools and brotli:
#   python3 -m pip install 'fonttools[woff]==4.65.0'
set -euo pipefail
cd "$(dirname "$0")/.."
exec python3 scripts/icon-font/subset_icon_font.py "$@"
