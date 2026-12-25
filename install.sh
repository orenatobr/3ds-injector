#!/bin/bash
# Installs the latest NewerSuperUltimateInjector release for the system it runs on:
#   macOS (Apple silicon)  the .app in /Applications, without the quarantine flag (Gatekeeper rejects the ad-hoc signed app otherwise)
#   Windows (Git Bash, MSYS2, Cygwin)  the .exe in %LOCALAPPDATA%\Programs\NewerSuperUltimateInjector, with a Start Menu shortcut
# On Windows without a bash, use install.ps1.
#
#   curl -fsSL https://raw.githubusercontent.com/orenatobr/NewerSuperUltimateInjector/main/install.sh | bash
#
# Env (for tests and mirrors): INJECTOR_RELEASE_URL (folder with the release files), INJECTOR_OS (Darwin or Windows), INJECTOR_ARCH,
# INJECTOR_APP_DIR (macOS, default /Applications), INJECTOR_INSTALL_DIR (Windows), INJECTOR_NO_SHORTCUT=1 (Windows).
set -euo pipefail
base="${INJECTOR_RELEASE_URL:-https://github.com/orenatobr/NewerSuperUltimateInjector/releases/latest/download}"
# https only, and redirects (GitHub sends downloads to another host) may not leave https; plain http is for a local test server.
# The address must have no user name part (http://127.0.0.1:80@host/ would pass a loose prefix check and reach host).
if [[ "$base" == *@* ]]; then echo "INJECTOR_RELEASE_URL must not contain @." >&2; exit 1; fi
if [[ "$base" =~ ^https://[^/]+(/|$) ]]; then proto='=https'
elif [[ "$base" =~ ^http://(127\.0\.0\.1|localhost)(:[0-9]+)?(/|$) ]]; then proto='=http,https'
else echo "INJECTOR_RELEASE_URL must be https (plain http is only accepted for 127.0.0.1 and localhost)." >&2; exit 1; fi
os="${INJECTOR_OS:-$(uname -s)}"
arch="${INJECTOR_ARCH:-$(uname -m)}"
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT

# download <file name>: the file and its .sha256 sidecar into $tmp, checked
fetch() {
  curl -fL --proto "$proto" --proto-redir '=https' --progress-bar -o "$tmp/$1" "$base/$1"
  curl -fsSL --proto "$proto" --proto-redir '=https' -o "$tmp/$1.sha256" "$base/$1.sha256"
  local want got
  want=$(cut -d" " -f1 "$tmp/$1.sha256")
  if command -v sha256sum >/dev/null 2>&1; then got=$(sha256sum "$tmp/$1" | cut -d" " -f1); else got=$(shasum -a 256 "$tmp/$1" | cut -d" " -f1); fi
  [ "$got" = "$want" ] || { echo "SHA-256 mismatch for $1, aborting" >&2; exit 1; }
}

case "$os" in
  Darwin)
    [ "$arch" = "arm64" ] || { echo "This release is for Apple silicon (arm64); this Mac is $arch." >&2; exit 1; }
    dest="${INJECTOR_APP_DIR:-/Applications}"
    fetch NewerSuperUltimateInjector-macos-arm64.zip
    ditto -x -k "$tmp/NewerSuperUltimateInjector-macos-arm64.zip" "$tmp/out"
    app=$(find "$tmp/out" -maxdepth 2 -name 'NewerSuperUltimateInjector.app' | head -1)
    rm -rf "$dest/NewerSuperUltimateInjector.app"
    ditto "$app" "$dest/NewerSuperUltimateInjector.app"
    xattr -dr com.apple.quarantine "$dest/NewerSuperUltimateInjector.app" 2>/dev/null || true
    echo "Installed: $dest/NewerSuperUltimateInjector.app"
    ;;
  MINGW*|MSYS*|CYGWIN*|Windows*)
    case "$arch" in x86_64|AMD64|amd64|i686) ;; *) echo "This release is for Windows x64; this is $arch." >&2; exit 1 ;; esac
    exe=NewerSuperUltimateInjector-windows-x64.exe
    if [ -n "${INJECTOR_INSTALL_DIR:-}" ]; then dest="$INJECTOR_INSTALL_DIR"
    elif command -v cygpath >/dev/null 2>&1; then dest="$(cygpath -u "$LOCALAPPDATA")/Programs/NewerSuperUltimateInjector"
    else dest="$LOCALAPPDATA/Programs/NewerSuperUltimateInjector"; fi
    fetch "$exe"
    mkdir -p "$dest"
    cp -f "$tmp/$exe" "$dest/NewerSuperUltimateInjector.exe" || { echo "Could not replace the installed app: close NewerSuperUltimateInjector and run this again." >&2; exit 1; }
    if [ -z "${INJECTOR_NO_SHORTCUT:-}" ] && command -v powershell.exe >/dev/null 2>&1; then
      target=$(command -v cygpath >/dev/null 2>&1 && cygpath -w "$dest/NewerSuperUltimateInjector.exe" || echo "$dest/NewerSuperUltimateInjector.exe")
      TARGET="$target" powershell.exe -NoProfile -Command '$lnk = Join-Path ([Environment]::GetFolderPath("Programs")) "NewerSuperUltimateInjector.lnk"; $s = (New-Object -ComObject WScript.Shell).CreateShortcut($lnk); $s.TargetPath = $env:TARGET; $s.WorkingDirectory = Split-Path $env:TARGET; $s.Save()' >/dev/null
    fi
    echo "Installed: $dest/NewerSuperUltimateInjector.exe"
    ;;
  *)
    echo "Unsupported system: $os. NewerSuperUltimateInjector has a macOS (Apple silicon) app and a Windows (x64) exe." >&2
    exit 1
    ;;
esac
