# Vendored fonts — provenance manifest

All fonts are self-hosted (issue #296: remove third-party CDN dependencies from the POS frontend).
Fetched from Google Fonts (`fonts.googleapis.com/css2`) using a modern Chrome User-Agent on 2026-09-11;
byte-for-byte copies of the `fonts.gstatic.com` files served for the specified versions.
Update by re-fetching and refreshing the SHA-256 hashes below.

| File | Family | Version | Source | SHA-256 |
|---|---|---|---|---|
| `material-symbols-outlined.woff2` | Material Symbols Outlined (variable: opsz 20–48, wght 100–700, FILL 0–1, GRAD −50–200) | v371 (full set) | https://fonts.gstatic.com/s/materialsymbolsoutlined/ (via css2 API) | `167a5e473546503fdbeff71cd607455adba816e3d99f8e25b27bfafecb20fe4a` |
| `inter-latin.woff2` | Inter (variable, wght 100–900), latin subset | v20 | https://fonts.gstatic.com/s/inter/ (via css2 API) | `3100e775e8616cd2611beecfa23a4263d7037586789b43f035236a2e6fbd4c62` |
| `inter-latin-ext.woff2` | Inter (variable, wght 100–900), latin-ext subset | v20 | https://fonts.gstatic.com/s/inter/ (via css2 API) | `34b9c504cab7a73e37b746343a449132e56cf7b5481af2cb81dc74dcff25c956` |
| `manrope-latin.woff2` | Manrope (variable, wght 200–800), latin subset | v20 | https://fonts.gstatic.com/s/manrope/ (via css2 API) | `a30ddcd349703aff7464c34bef3fffdff405ee50c113440d7c8693c02d210972` |
| `manrope-latin-ext.woff2` | Manrope (variable, wght 200–800), latin-ext subset | v20 | https://fonts.gstatic.com/s/manrope/ (via css2 API) | `3911b66d9f2e005a4b989223405d0e5032619c668597ba467cc76a23c8fffcfb` |

Licenses: Inter & Manrope — SIL OFL 1.1 (`LICENSE-inter.txt`, `LICENSE-manrope.txt`);
Material Symbols Outlined — Apache 2.0 (`LICENSE-material-symbols.txt`).

`@font-face` declarations live in `src/blazor/ArggonStores.Web/Styles/app.css`.
