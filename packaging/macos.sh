#!/bin/bash
# Builds dist/ThreeDSInjector.app (Apple silicon, self-contained, ad-hoc signed), a zip and its .sha256.
# Upload both files to the release: install.sh downloads the checksum too and stops without it.
# Env: VERSION (default: the VERSION file).
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
VERSION="${VERSION:-$(tr -d '[:space:]' < "$ROOT/VERSION")}"
DIST="$ROOT/dist"
APP="$DIST/ThreeDSInjector.app"
RES="$APP/Contents/Resources"
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT

rm -rf "$APP" "$DIST/ThreeDSInjector-macos-arm64.zip" "$DIST/ThreeDSInjector-macos-arm64.zip.sha256"
mkdir -p "$APP/Contents/MacOS" "$RES/app"

echo "==> publish"
dotnet publish "$ROOT/src/Injector.App" -c Release -r osx-arm64 --self-contained true -p:Version="$VERSION" -p:DebugType=None -p:DebugSymbols=false -o "$WORK/app" -v q
# Managed dlls inside Contents/MacOS would break `codesign --verify --strict`, so the app lives in Resources/app and the
# executable in MacOS is a tiny launcher.
cp -R "$WORK/app/." "$RES/app/"
cat > "$APP/Contents/MacOS/ThreeDSInjector" <<'LAUNCH'
#!/bin/bash
exec "$(cd "$(dirname "$0")/../Resources/app" && pwd)/ThreeDSInjector" "$@"
LAUNCH
chmod +x "$APP/Contents/MacOS/ThreeDSInjector" "$RES/app/ThreeDSInjector"

echo "==> Info.plist and icon"
cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleName</key><string>3DS Injector</string>
<key>CFBundleDisplayName</key><string>3DS Injector</string>
<key>CFBundleIdentifier</key><string>com.orenatobr.threedsinjector</string>
<key>CFBundleExecutable</key><string>ThreeDSInjector</string>
<key>CFBundleIconFile</key><string>ThreeDSInjector</string>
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
iconutil -c icns "$ICONSET" -o "$RES/ThreeDSInjector.icns"

find "$APP" \( -name '._*' -o -name .DS_Store \) -delete
echo "==> ad-hoc signature"
codesign --force --deep --sign - "$APP"
codesign --verify --deep --strict "$APP"

echo "==> zip"
(cd "$DIST" && ditto -c -k --keepParent --norsrc ThreeDSInjector.app ThreeDSInjector-macos-arm64.zip)
(cd "$DIST" && shasum -a 256 ThreeDSInjector-macos-arm64.zip | sed 's#  .*#  ThreeDSInjector-macos-arm64.zip#' > ThreeDSInjector-macos-arm64.zip.sha256)
echo "built $DIST/ThreeDSInjector-macos-arm64.zip"
