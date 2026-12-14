#!/usr/bin/env bash
set -euo pipefail

VERSION="${1:?Usage: package-linux.sh <version> <rid: linux-x64|linux-arm64> <deb_arch: amd64|arm64> <build_appimage: true|false>}"
RID="${2:?Missing RID}"
DEB_ARCH="${3:?Missing Debian arch}"
BUILD_APPIMAGE="${4:-false}"

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$REPO_ROOT"

CLEAN_VER="${VERSION#v}"
NUMERIC_VER="${CLEAN_VER%%-*}"
ARCH_LABEL="${RID#linux-}"
PUBLISH_DIR="$REPO_ROOT/publish/$RID"
OBF_DIR="$REPO_ROOT/publish/_obf_$RID"
OUT_DIR="$REPO_ROOT/release-assets"

rm -rf "$PUBLISH_DIR" "$OBF_DIR"
mkdir -p "$OUT_DIR"

echo "=== Publish Linux ($RID) v$CLEAN_VER ==="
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
chmod +x "$PUBLISH_DIR/StardewModManager.App"

# 1. Đóng gói .deb (Ubuntu / Debian)
DEB_STAGE="$REPO_ROOT/publish/_deb_$RID"
rm -rf "$DEB_STAGE"
mkdir -p "$DEB_STAGE/DEBIAN" \
         "$DEB_STAGE/opt/stardew-valley-mod-manager" \
         "$DEB_STAGE/usr/bin" \
         "$DEB_STAGE/usr/share/applications" \
         "$DEB_STAGE/usr/share/icons/hicolor/256x256/apps"

cp -R "$PUBLISH_DIR/"* "$DEB_STAGE/opt/stardew-valley-mod-manager/"
ln -s /opt/stardew-valley-mod-manager/StardewModManager.App "$DEB_STAGE/usr/bin/stardew-mod-manager"
cp "$REPO_ROOT/src/StardewModManager.App/Assets/app.png" "$DEB_STAGE/usr/share/icons/hicolor/256x256/apps/stardew-mod-manager.png"

cat > "$DEB_STAGE/usr/share/applications/stardew-mod-manager.desktop" <<EOF
[Desktop Entry]
Name=Stardew Valley Mod Manager
Comment=Quản lý mod Stardew Valley (SMAPI)
Exec=/usr/bin/stardew-mod-manager
Icon=stardew-mod-manager
Terminal=false
Type=Application
Categories=Game;Utility;
EOF

cat > "$DEB_STAGE/DEBIAN/control" <<EOF
Package: stardew-valley-mod-manager
Version: ${NUMERIC_VER}
Section: games
Priority: optional
Architecture: ${DEB_ARCH}
Maintainer: Stardew Valley Mod Manager
Description: Stardew Valley Mod Manager (SMAPI)
 Quản lý mod Stardew Valley: quét manifest.json, bật/tắt mod, cài từ .zip, tự động chuyển đổi XNB sang Content Patcher và khám phá mod mới.
EOF

DEB_OUT="$OUT_DIR/StardewValleyModManager-v${CLEAN_VER}-linux-${ARCH_LABEL}.deb"
dpkg-deb --build --root-owner-group "$DEB_STAGE" "$DEB_OUT"
echo "Built DEB: $DEB_OUT"

# 2. Đóng gói .tar.gz cho x64
if [ "$ARCH_LABEL" = "x64" ]; then
  TAR_OUT="$OUT_DIR/StardewValleyModManager-v${CLEAN_VER}-linux-x64.tar.gz"
  tar -czf "$TAR_OUT" -C "$PUBLISH_DIR" .
  echo "Built TAR.GZ: $TAR_OUT"
fi

# 3. Đóng gói .AppImage cho Steam Deck & mọi distro Linux x64
if [ "$BUILD_APPIMAGE" = "true" ]; then
  APPDIR="$REPO_ROOT/publish/_AppDir_$RID"
  rm -rf "$APPDIR"
  mkdir -p "$APPDIR/usr/bin" "$APPDIR/usr/share/icons/hicolor/256x256/apps"
  cp -R "$PUBLISH_DIR/"* "$APPDIR/usr/bin/"
  cp "$REPO_ROOT/src/StardewModManager.App/Assets/app.png" "$APPDIR/stardew-mod-manager.png"
  cp "$REPO_ROOT/src/StardewModManager.App/Assets/app.png" "$APPDIR/usr/share/icons/hicolor/256x256/apps/stardew-mod-manager.png"

  cat > "$APPDIR/stardew-mod-manager.desktop" <<EOF
[Desktop Entry]
Name=Stardew Valley Mod Manager
Exec=StardewModManager.App
Icon=stardew-mod-manager
Type=Application
Categories=Game;Utility;
EOF

  cat > "$APPDIR/AppRun" <<'EOF'
#!/usr/bin/env bash
HERE="$(dirname "$(readlink -f "${0}")")"
exec "$HERE/usr/bin/StardewModManager.App" "$@"
EOF
  chmod +x "$APPDIR/AppRun"

  APPIMAGETOOL="$REPO_ROOT/publish/appimagetool-x86_64.AppImage"
  if [ ! -f "$APPIMAGETOOL" ]; then
    curl -fSL -o "$APPIMAGETOOL" "https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-x86_64.AppImage"
    chmod +x "$APPIMAGETOOL"
  fi

  APPIMAGE_OUT="$OUT_DIR/StardewValleyModManager-v${CLEAN_VER}-linux-x64.AppImage"
  ARCH=x86_64 APPIMAGE_EXTRACT_AND_RUN=1 "$APPIMAGETOOL" "$APPDIR" "$APPIMAGE_OUT"
  echo "Built AppImage: $APPIMAGE_OUT"
fi
