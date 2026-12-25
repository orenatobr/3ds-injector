#!/bin/bash
# Builds dist/NewerSuperUltimateInjector.app (Apple silicon, self-contained, ad-hoc signed), a zip and its .sha256.
# Upload both files to the release: install.sh downloads the checksum too and stops without it.
# Env: VERSION (default: the VERSION file); TEMPLATE (path of a GBA Virtual Console CIA to embed: for a private build only, never publish it).
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
VERSION="${VERSION:-$(tr -d '[:space:]' < "$ROOT/VERSION")}"
DIST="$ROOT/dist"
APP="$DIST/NewerSuperUltimateInjector.app"
RES="$APP/Contents/Resources"
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT

rm -rf "$APP" "$DIST/NewerSuperUltimateInjector-macos-arm64.zip" "$DIST/NewerSuperUltimateInjector-macos-arm64.zip.sha256"
mkdir -p "$APP/Contents/MacOS" "$RES/app"

echo "==> publish"
dotnet publish "$ROOT/src/Injector.App"${TEMPLATE:+ -p:GbaTemplate="$TEMPLATE"} -c Release -r osx-arm64 --self-contained true -p:Version="$VERSION" -p:DebugType=None -p:DebugSymbols=false -o "$WORK/app" -v q
# Managed dlls inside Contents/MacOS would break `codesign --verify --strict`, so the app lives in Resources/app and the
# executable in MacOS is a tiny launcher.
cp -R "$WORK/app/." "$RES/app/"
cat > "$APP/Contents/MacOS/NewerSuperUltimateInjector" <<'LAUNCH'
#!/bin/bash
exec "$(cd "$(dirname "$0")/../Resources/app" && pwd)/NewerSuperUltimateInjector" "$@"
LAUNCH
chmod +x "$APP/Contents/MacOS/NewerSuperUltimateInjector" "$RES/app/NewerSuperUltimateInjector"

echo "==> Info.plist and icon"
cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleName</key><string>NewerSuperUltimateInjector</string>
<key>CFBundleDisplayName</key><string>NewerSuperUltimateInjector</string>
<key>CFBundleIdentifier</key><string>com.orenatobr.newersuperultimateinjector</string>
<key>CFBundleExecutable</key><string>NewerSuperUltimateInjector</string>
<key>CFBundleIconFile</key><string>NewerSuperUltimateInjector</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleVersion</key><string>$VERSION</string>
<key>CFBundleShortVersionString</key><string>$VERSION</string>
<key>LSMinimumSystemVersion</key><string>12.0</string>
<key>NSHighResolutionCapable</key><true/>
</dict></plist>
PLIST
ICONSET="$WORK/icon.iconset"
mkdir -p "$ICONSET"
SRC="$ROOT/src/Injector.App/Assets/app.png"
for s in 16 32 128 256 512; do
  sips -z $s $s "$SRC" --out "$ICONSET/icon_${s}x${s}.png" >/dev/null
  sips -z $((s * 2)) $((s * 2)) "$SRC" --out "$ICONSET/icon_${s}x${s}@2x.png" >/dev/null
done
iconutil -c icns "$ICONSET" -o "$RES/NewerSuperUltimateInjector.icns"

find "$APP" \( -name '._*' -o -name .DS_Store \) -delete
echo "==> ad-hoc signature"
codesign --force --deep --sign - "$APP"
codesign --verify --deep --strict "$APP"

echo "==> zip"
(cd "$DIST" && ditto -c -k --keepParent --norsrc NewerSuperUltimateInjector.app NewerSuperUltimateInjector-macos-arm64.zip)
(cd "$DIST" && shasum -a 256 NewerSuperUltimateInjector-macos-arm64.zip | sed 's#  .*#  NewerSuperUltimateInjector-macos-arm64.zip#' > NewerSuperUltimateInjector-macos-arm64.zip.sha256)
echo "built $DIST/NewerSuperUltimateInjector-macos-arm64.zip"
