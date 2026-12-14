#!/usr/bin/env bash
set -euo pipefail

VERSION="${1:?Usage: package-macos.sh <version> <rid: osx-arm64|osx-x64> <arch_label: arm64|x64>}"
RID="${2:?Missing RID}"
ARCH_LABEL="${3:?Missing arch label}"

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$REPO_ROOT"

CLEAN_VER="${VERSION#v}"
NUMERIC_VER="${CLEAN_VER%%-*}"
PUBLISH_DIR="$REPO_ROOT/publish/$RID"
OBF_DIR="$REPO_ROOT/publish/_obf_$RID"
STAGE_DIR="$REPO_ROOT/publish/_dmg_stage_$RID"
OUT_DIR="$REPO_ROOT/release-assets"
APP_NAME="Stardew Valley Mod Manager.app"
APP_BUNDLE="$STAGE_DIR/$APP_NAME"

rm -rf "$PUBLISH_DIR" "$OBF_DIR" "$STAGE_DIR"
mkdir -p "$OUT_DIR"

echo "=== Publish macOS ($RID) v$CLEAN_VER ==="
dotnet publish src/StardewModManager.App/StardewModManager.App.csproj \
  -c Release \
  -r "$RID" \
  --self-contained true \
  -p:Version="$CLEAN_VER" \
  -p:AssemblyVersion="$NUMERIC_VER.0" \
  -p:FileVersion="$NUMERIC_VER.0" \
  -p:PublishSingleFile=false \
  -p:PublishReadyToRun=false \
  -o "$PUBLISH_DIR"

echo "=== Obfuscate Core & App ($RID) ==="
OBF_CFG="$REPO_ROOT/publish/_obfuscar.$RID.xml"
sed -e "s|\$(InPath)|$PUBLISH_DIR|g" -e "s|\$(OutPath)|$OBF_DIR|g" "$REPO_ROOT/obfuscar.xml" > "$OBF_CFG"
dotnet tool run obfuscar.console "$OBF_CFG"
cp -f "$OBF_DIR/StardewModManager.Core.dll" "$PUBLISH_DIR/StardewModManager.Core.dll"
cp -f "$OBF_DIR/StardewModManager.App.dll" "$PUBLISH_DIR/StardewModManager.App.dll"
rm -rf "$OBF_DIR" "$OBF_CFG"
find "$PUBLISH_DIR" -name "*.pdb" -delete

echo "=== Build macOS .app bundle ==="
mkdir -p "$APP_BUNDLE/Contents/MacOS" "$APP_BUNDLE/Contents/Resources"
cp -R "$PUBLISH_DIR/"* "$APP_BUNDLE/Contents/MacOS/"
chmod +x "$APP_BUNDLE/Contents/MacOS/StardewModManager.App"

# Tạo AppIcon.icns từ Assets/app.png
ICONSET_DIR="$REPO_ROOT/publish/_icon_$RID.iconset"
rm -rf "$ICONSET_DIR"
mkdir -p "$ICONSET_DIR"
SRC_PNG="$REPO_ROOT/src/StardewModManager.App/Assets/app.png"
sips -z 16 16     "$SRC_PNG" --out "$ICONSET_DIR/icon_16x16.png" >/dev/null
sips -z 32 32     "$SRC_PNG" --out "$ICONSET_DIR/icon_16x16@2x.png" >/dev/null
sips -z 32 32     "$SRC_PNG" --out "$ICONSET_DIR/icon_32x32.png" >/dev/null
sips -z 64 64     "$SRC_PNG" --out "$ICONSET_DIR/icon_32x32@2x.png" >/dev/null
sips -z 128 128   "$SRC_PNG" --out "$ICONSET_DIR/icon_128x128.png" >/dev/null
sips -z 256 256   "$SRC_PNG" --out "$ICONSET_DIR/icon_128x128@2x.png" >/dev/null
sips -z 256 256   "$SRC_PNG" --out "$ICONSET_DIR/icon_256x256.png" >/dev/null
iconutil -c icns "$ICONSET_DIR" -o "$APP_BUNDLE/Contents/Resources/AppIcon.icns"
rm -rf "$ICONSET_DIR"

cat > "$APP_BUNDLE/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key>
  <string>Stardew Valley Mod Manager</string>
  <key>CFBundleDisplayName</key>
  <string>Stardew Valley Mod Manager</string>
  <key>CFBundleIdentifier</key>
  <string>app.thuc.stardewmodmanager</string>
  <key>CFBundleVersion</key>
  <string>${CLEAN_VER}</string>
  <key>CFBundleShortVersionString</key>
  <string>${CLEAN_VER}</string>
  <key>CFBundleExecutable</key>
  <string>StardewModManager.App</string>
  <key>CFBundlePackageType</key>
  <string>APPL</string>
  <key>CFBundleIconFile</key>
  <string>AppIcon</string>
  <key>NSHighResolutionCapable</key>
  <true/>
</dict>
</plist>
EOF

# Ad-hoc sign để macOS Gatekeeper mở mượt hơn
codesign --force --deep --sign - "$APP_BUNDLE" || true

ln -s /Applications "$STAGE_DIR/Applications"

DMG_OUT="$OUT_DIR/StardewValleyModManager-v${CLEAN_VER}-macos-${ARCH_LABEL}.dmg"
rm -f "$DMG_OUT"
hdiutil create \
  -volname "Stardew Valley Mod Manager" \
  -srcfolder "$STAGE_DIR" \
  -ov \
  -format UDZO \
  "$DMG_OUT"

echo "Built DMG: $DMG_OUT"
