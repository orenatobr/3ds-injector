#!/bin/bash
# Builds dist/NewerSuperUltimateInjector-windows-x64.exe (one self-contained file, with its runtime and native libraries) and its .sha256.
# Runs on macOS, Linux and Windows (Git Bash). Env: VERSION (default: the VERSION file).
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
VERSION="${VERSION:-$(tr -d '[:space:]' < "$ROOT/VERSION")}"
DIST="$ROOT/dist"
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
mkdir -p "$DIST"
rm -f "$DIST/NewerSuperUltimateInjector-windows-x64.exe" "$DIST/NewerSuperUltimateInjector-windows-x64.exe.sha256"

dotnet publish "$ROOT/src/Injector.App"${TEMPLATE:+ -p:GbaTemplate="$TEMPLATE"} -c Release -r win-x64 --self-contained true \
  -p:Version="$VERSION" -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o "$WORK/out" -v q
cp "$WORK/out/NewerSuperUltimateInjector.exe" "$DIST/NewerSuperUltimateInjector-windows-x64.exe"
# a plain line feed, as in the macOS checksum: PowerShell and sha256sum -c both read it
if command -v sha256sum >/dev/null 2>&1; then h=$(sha256sum "$DIST/NewerSuperUltimateInjector-windows-x64.exe" | cut -d' ' -f1); else h=$(shasum -a 256 "$DIST/NewerSuperUltimateInjector-windows-x64.exe" | cut -d' ' -f1); fi
printf '%s  NewerSuperUltimateInjector-windows-x64.exe\n' "$h" > "$DIST/NewerSuperUltimateInjector-windows-x64.exe.sha256"
echo "built $DIST/NewerSuperUltimateInjector-windows-x64.exe"
