#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
DOCS_DIR="$REPO_ROOT/docs"
DOCS_ASSETS="$DOCS_DIR/assets"
MEDIA_DIR="$REPO_ROOT/media"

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

# 2. Copy real app icon (256x256)
cp "$MEDIA_DIR/ClipTyper_256.png" "$DOCS_ASSETS/icon-256.png"

# 3. Icon 64x64 (transparent background from media/ClipTyper_256.png)
ffmpeg -y -loglevel error \
  -i "$MEDIA_DIR/ClipTyper_256.png" \
  -vf "scale=64:64:flags=lanczos" \
  "$DOCS_ASSETS/icon-64.png"

# 4. Apple Touch Icon 180x180 (opaque steel-blue background matching the app icon)
cat > "$TMP_DIR/apple180.html" <<EOF
<!DOCTYPE html>
<html>
<head><meta charset="utf-8"><style>
html,body{margin:0;padding:0;width:180px;height:180px;overflow:hidden;background:#6E8AA6;display:grid;place-items:center}
img{width:180px;height:180px;display:block}
</style></head>
<body><img src="file://$MEDIA_DIR/ClipTyper_256.png" alt=""></body>
</html>
EOF
render_shot "file://$TMP_DIR/apple180.html" "$DOCS_ASSETS/apple-touch-icon.png" "180,180"

# 5. Multi-size favicon.ico (16, 32, 48 px extracted from media/ClipTyper.ico)
python3 - "$MEDIA_DIR/ClipTyper.ico" "$DOCS_DIR/favicon.ico" <<'PY'
import struct, sys

src, dst = sys.argv[1], sys.argv[2]
data = open(src, "rb").read()
reserved, ico_type, count = struct.unpack("<HHH", data[:6])
wanted = {16, 32, 48}
frames = []
for i in range(count):
    entry = data[6 + i * 16: 6 + (i + 1) * 16]
    w, h, cc, res, planes, bpp, size, off = struct.unpack("<BBBBHHII", entry)
    dim = w or 256
    if dim in wanted:
        frames.append((entry[:8], data[off:off + size]))

frames.sort(key=lambda item: item[0][0])
offset = 6 + 16 * len(frames)
entries_out = bytearray()
blobs_out = bytearray()
for meta, blob in frames:
    entries_out += meta + struct.pack("<II", len(blob), offset + len(blobs_out))
    blobs_out += blob

with open(dst, "wb") as f:
    f.write(struct.pack("<HHH", reserved, ico_type, len(frames)) + bytes(entries_out) + bytes(blobs_out))
PY

# 6. Optimize real-world proof image (docs/assets/ilo-console.png) from media/github-social-preview.png
if [[ -f "$MEDIA_DIR/github-social-preview.png" ]]; then
  cat > "$TMP_DIR/ilo.html" <<EOF
<!DOCTYPE html>
<html>
<head><meta charset="utf-8"><style>
html,body{margin:0;padding:0;width:800px;height:400px;overflow:hidden;background:#000}
img{width:800px;height:400px;display:block;object-fit:cover}
</style></head>
<body><img src="file://$MEDIA_DIR/github-social-preview.png" alt=""></body>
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

ls -lh "$DOCS_ASSETS/social-preview.png" "$DOCS_ASSETS/icon-256.png" "$DOCS_ASSETS/icon-64.png" "$DOCS_ASSETS/apple-touch-icon.png" "$DOCS_DIR/favicon.ico" "$DOCS_ASSETS/ilo-console.png"
