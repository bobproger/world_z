#!/bin/sh
# Сборка и снимки: run.sh <профиль> <WxH> <dpr> [ракурсы…]
cd "$(dirname "$0")/../.." || exit 1
npx tsc --noEmit | head -20
npx vite build --logLevel error && timeout 170 node tools/test/shot.mjs .cache/shots "$@" 2>&1 | cut -c1-2500
