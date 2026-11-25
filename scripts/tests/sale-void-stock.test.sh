#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
OUT="$(cd "$ROOT" && python3 formal/sale-void-stock/sale_void_stock.py || true)"

grep -Fq 'FINDING current model violates' <<< "$OUT"
grep -Fq 'NoDoubleRestore' <<< "$OUT"
grep -Fq 'NoDoubleMovement' <<< "$OUT"
grep -Fq 'ReadSale(w1) -> VoidInMemory(w1) -> RestoreStock(w1) -> ReadSale(w2) -> VoidInMemory(w2) -> RestoreStock(w2)' <<< "$OUT"
grep -Fq 'CHECK broken variant violates VoidGuard' <<< "$OUT"

printf '%s\n' "$OUT"
echo 'PASS sale-void-stock check reports the finding and catches a removed void guard'
