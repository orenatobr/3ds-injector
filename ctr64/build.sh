#!/bin/bash
# Rebuilds the ctr64 inside the app from source: upstream v0.9.6 + the Mupen64Plus-Next patch it ships with +
# ctr64-3ds-injector.patch, compiled with devkitARM in Docker, then turned into a CIA with makerom.
# Output: <out>/ctr64.elf and <out>/ctr64.cia (the template is made from that CIA with tools/make-template.cs).
#   ctr64/build.sh [out-dir]        needs Docker and git; the first run downloads about 1.5 GB
set -euo pipefail

HERE="$(cd "$(dirname "$0")" && pwd)"
OUT="${1:-$HERE/out}"
WORK="${WORK:-$(mktemp -d)}"
# What the binary is built from is pinned: tags are checked against their commits and the image by its digest. The devkitPro
# libraries (libctru and friends) are installed from devkitPro's package repository inside that image and are not pinned, which
# is why a rebuild can differ in bytes from the shipped template.
CTR64_TAG=v0.9.6
CTR64_COMMIT=7b2a4d2fabba7e92dc120fb9c0998eecf90a99f9
MAKEROM_TAG=makerom-v0.18.4   # makerom from 3DSGuy/Project_CTR (MIT)
MAKEROM_COMMIT=c0488dcb6c3048e6a519716f2b21e2c65859ca75
IMAGE=devkitpro/devkitarm@sha256:116afba8df8453961de2936ffab20dd441edf4d682856c1ec8b0e53d7ed0bbf5
# the libretro core's commit is in ctr64/patches/BASE_COMMIT of the pinned ctr64
mkdir -p "$OUT"

echo "==> upstream ctr64 $CTR64_TAG"
git clone --quiet --depth 1 --branch "$CTR64_TAG" https://github.com/gl91306/ctr64.git "$WORK/src"
[ "$(git -C "$WORK/src" rev-parse HEAD)" = "$CTR64_COMMIT" ] || { echo "ctr64 $CTR64_TAG is not at the expected commit" >&2; exit 1; }
CORE="$WORK/src/third_party/mupen64plus-libretro-nx"
mkdir -p "$WORK/src/third_party"
git clone --quiet https://github.com/libretro/mupen64plus-libretro-nx.git "$CORE"
BASE="$(head -1 "$WORK/src/ctr64/patches/BASE_COMMIT" | awk '{print $1}')"
[[ "$BASE" =~ ^[0-9a-f]{40}$ ]] || { echo "BASE_COMMIT is not a full commit hash" >&2; exit 1; }
git -C "$CORE" checkout --quiet "$BASE"
[ "$(git -C "$CORE" rev-parse HEAD)" = "$BASE" ] || { echo "the core is not at BASE_COMMIT" >&2; exit 1; }
git -C "$CORE" apply --whitespace=nowarn "$WORK/src/ctr64/patches/mupen64plus-libretro-nx.patch"

echo "==> patch for NewerSuperUltimateInjector"
(cd "$WORK/src" && patch -p1 --quiet < "$HERE/ctr64-3ds-injector.patch")

cat > "$WORK/inside.sh" <<'INSIDE'
set -euo pipefail
dkp-pacman -Syu --noconfirm 3ds-dev 3ds-cmake 3ds-curl 3ds-jansson >/dev/null
apt-get update -qq && apt-get install -y -qq git make gcc g++ libc6-dev >/dev/null
cd /w/src
mkdir -p build/3ds/ctr64
cp ctr64/data/vru_model.bin build/3ds/ctr64/
cmake --preset 3ds-release
cmake --build --preset 3ds-release -j"$(nproc)"
cp build/3ds/ctr64/ctr64.elf /out/ctr64.elf

git clone --quiet --depth 1 --branch "$MAKEROM_TAG" https://github.com/3DSGuy/Project_CTR.git /w/pctr
[ "$(git -C /w/pctr rev-parse HEAD)" = "$MAKEROM_COMMIT" ] || { echo "makerom $MAKEROM_TAG is not at the expected commit" >&2; exit 1; }
make -C /w/pctr/makerom deps >/dev/null 2>&1 || true
make -C /w/pctr/makerom -j"$(nproc)" >/dev/null
MAKEROM="$(find /w/pctr/makerom -name makerom -type f -perm -u+x | head -1)"
ver=$(( 0 << 10 | 9 << 4 | 6 ))
"$MAKEROM" -f cia -o /out/ctr64.cia -elf build/3ds/ctr64/ctr64.elf -rsf ctr64/cia/ctr64.rsf \
  -icon build/3ds/ctr64/ctr64.smdh -banner ctr64/cia/banner.bnr -target t -exefslogo -ver "$ver"
INSIDE

echo "==> build (devkitARM in Docker)"
docker run --rm --platform linux/arm64 -e MAKEROM_TAG="$MAKEROM_TAG" -e MAKEROM_COMMIT="$MAKEROM_COMMIT" -v "$WORK:/w" -v "$OUT:/out" "$IMAGE" bash /w/inside.sh
echo "built $OUT/ctr64.elf and $OUT/ctr64.cia"
