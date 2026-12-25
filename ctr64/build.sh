#!/bin/bash
# Rebuilds the ctr64 inside the app from source: upstream v0.9.6 + the Mupen64Plus-Next patch it ships with +
# ctr64-3ds-injector.patch, compiled with devkitARM in Docker, then turned into a CIA with makerom.
# Output: <out>/ctr64.elf and <out>/ctr64.cia (the template is made from that CIA with tools/make-template.cs).
#   ctr64/build.sh [out-dir]        needs Docker and git; the first run downloads about 1.5 GB
set -euo pipefail

HERE="$(cd "$(dirname "$0")" && pwd)"
OUT="${1:-$HERE/out}"
WORK="${WORK:-$(mktemp -d)}"
CTR64_TAG=v0.9.6
MAKEROM_TAG=makerom-v0.18.4   # makerom from 3DSGuy/Project_CTR (MIT)
mkdir -p "$OUT"

echo "==> upstream ctr64 $CTR64_TAG"
git clone --quiet --depth 1 --branch "$CTR64_TAG" https://github.com/gl91306/ctr64.git "$WORK/src"
CORE="$WORK/src/third_party/mupen64plus-libretro-nx"
mkdir -p "$WORK/src/third_party"
git clone --quiet https://github.com/libretro/mupen64plus-libretro-nx.git "$CORE"
git -C "$CORE" checkout --quiet "$(head -1 "$WORK/src/ctr64/patches/BASE_COMMIT" | awk '{print $1}')"
git -C "$CORE" apply --whitespace=nowarn "$WORK/src/ctr64/patches/mupen64plus-libretro-nx.patch"

echo "==> patch for 3DS Injector"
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
make -C /w/pctr/makerom deps >/dev/null 2>&1 || true
make -C /w/pctr/makerom -j"$(nproc)" >/dev/null
MAKEROM="$(find /w/pctr/makerom -name makerom -type f -perm -u+x | head -1)"
ver=$(( 0 << 10 | 9 << 4 | 6 ))
"$MAKEROM" -f cia -o /out/ctr64.cia -elf build/3ds/ctr64/ctr64.elf -rsf ctr64/cia/ctr64.rsf \
  -icon build/3ds/ctr64/ctr64.smdh -banner ctr64/cia/banner.bnr -target t -exefslogo -ver "$ver"
INSIDE

echo "==> build (devkitARM in Docker)"
docker run --rm --platform linux/arm64 -e MAKEROM_TAG="$MAKEROM_TAG" -v "$WORK:/w" -v "$OUT:/out" devkitpro/devkitarm:latest bash /w/inside.sh
echo "built $OUT/ctr64.elf and $OUT/ctr64.cia"
