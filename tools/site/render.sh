#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
DOCS_ASSETS="$REPO_ROOT/docs/assets"

TMP_DIR="$(mktemp -d /tmp/cliptyper-render-XXXXXX)"
trap 'rm -rf "$TMP_DIR"' EXIT

CHROMIUM_BIN="${CHROMIUM_BIN:-chromium}"

render_shot() {
  local url="$1"
  local out="$2"
  local size="$3"
  shift 3
  "$CHROMIUM_BIN" \
    --headless=new \
    --no-sandbox \
    --disable-gpu \
    --hide-scrollbars \
    --force-device-scale-factor=1 \
    --user-data-dir="$TMP_DIR/profile" \
    --window-size="$size" \
    "$@" \
    --screenshot="$out" \
    "$url" >/dev/null 2>&1
}

# 1. Social Preview (1280x640)
render_shot "file://$SCRIPT_DIR/social-preview.html" "$DOCS_ASSETS/social-preview.png" "1280,640"

# 2. Icon 64x64 (transparent background from docs/assets/logo.svg)
LOGO_SVG="$(cat "$DOCS_ASSETS/logo.svg")"
cat > "$TMP_DIR/icon64.html" <<EOF
<!DOCTYPE html>
<html>
<head><meta charset="utf-8"><style>
html,body{margin:0;padding:0;width:64px;height:64px;overflow:hidden;background:transparent;display:grid;place-items:center}
svg{width:64px;height:64px;display:block}
</style></head>
<body>$LOGO_SVG</body>
</html>
EOF
render_shot "file://$TMP_DIR/icon64.html" "$DOCS_ASSETS/icon-64.png" "64,64" "--default-background-color=00000000"

# 3. Apple Touch Icon 180x180 (opaque slate background for iOS)
cat > "$TMP_DIR/apple180.html" <<EOF
<!DOCTYPE html>
<html>
<head><meta charset="utf-8"><style>
html,body{margin:0;padding:0;width:180px;height:180px;overflow:hidden;background:radial-gradient(circle at 30% 25%, #1E293B, #0F172A 72%);display:grid;place-items:center}
svg{width:128px;height:128px;display:block}
</style></head>
<body>$LOGO_SVG</body>
</html>
EOF
render_shot "file://$TMP_DIR/apple180.html" "$DOCS_ASSETS/apple-touch-icon.png" "180,180"

# 4. Optimize real-world proof image (docs/assets/ilo-console.png) from media/github-social-preview.png
if [[ -f "$REPO_ROOT/media/github-social-preview.png" ]]; then
  cat > "$TMP_DIR/ilo.html" <<EOF
<!DOCTYPE html>
<html>
<head><meta charset="utf-8"><style>
html,body{margin:0;padding:0;width:800px;height:400px;overflow:hidden;background:#000}
img{width:800px;height:400px;display:block;object-fit:cover}
</style></head>
<body><img src="file://$REPO_ROOT/media/github-social-preview.png" alt=""></body>
</html>
EOF
  render_shot "file://$TMP_DIR/ilo.html" "$TMP_DIR/ilo-800.png" "800,400"
  ORIG_SIZE=$(wc -c < "$DOCS_ASSETS/ilo-console.png")
  NEW_SIZE=$(wc -c < "$TMP_DIR/ilo-800.png")
  if [[ "$NEW_SIZE" -lt "$ORIG_SIZE" ]]; then
    mv "$TMP_DIR/ilo-800.png" "$DOCS_ASSETS/ilo-console.png"
    echo "Optimized ilo-console.png: ${ORIG_SIZE} -> ${NEW_SIZE} bytes"
  else
    echo "Kept existing ilo-console.png (${ORIG_SIZE} bytes; new was ${NEW_SIZE} bytes)"
  fi
fi

ls -lh "$DOCS_ASSETS/social-preview.png" "$DOCS_ASSETS/icon-64.png" "$DOCS_ASSETS/apple-touch-icon.png" "$DOCS_ASSETS/ilo-console.png"
