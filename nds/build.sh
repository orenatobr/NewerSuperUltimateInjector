#!/bin/bash
# Builds what goes inside a DS CIA, from source, with devkitARM in Docker:
#   nds-template.cia   the 3DS-side stub (nds/stub/main.c, from YANBF, MIT), turned into a CIA with makerom. It starts a ROM of the
#                      SD card or one installed with the title, through the DS mode bootstrap title (YANBF's bootstrap.cia).
#   nds-sdcard.nds     NTR_Forwarder (GPL-2.0) with nds/ntr-forwarder.patch: keeps the save of an installed ROM outside the title.
# Both are committed in src/Injector.Core/Assets.
#   nds/build.sh [out-dir]        needs Docker and git
set -euo pipefail

HERE="$(cd "$(dirname "$0")" && pwd)"
OUT="${1:-$HERE/out}"
WORK="${WORK:-$(mktemp -d)}"
# Pinned: the sources by commit and the image by digest. The image already has libctru, so nothing is updated inside it: a newer
# libctru changed NS_RebootToTitle and the unchanged source no longer compiles with it.
# The commit of the v1.6.3 release, not the newer master: master changed how the stub jumps to the bootstrap and was never released.
YANBF_COMMIT=54972a18a4479b54f11f490794eb8b3d4df4c8ae   # YANBForwarder/YANBF v1.6.3
NTRF_COMMIT=722da5cf839ed19b784135d0ed88a805ceff316a   # RocketRobz/NTR_Forwarder
MAKEROM_TAG=makerom-v0.18.4   # makerom from 3DSGuy/Project_CTR (MIT)
MAKEROM_COMMIT=c0488dcb6c3048e6a519716f2b21e2c65859ca75
IMAGE=devkitpro/devkitarm@sha256:695d1eb865ca4b908b1f5c4de777b9eef0f927680f0c0654b07721f1df908606   # tag 20221115, the libctru the 1.6.3 source was written against (amd64)
mkdir -p "$OUT"
OUT="$(cd "$OUT" && pwd)"

echo "==> upstream YANBF $YANBF_COMMIT"
git clone --quiet https://github.com/YANBForwarder/YANBF.git "$WORK/yanbf"
git -C "$WORK/yanbf" -c advice.detachedHead=false checkout --quiet "$YANBF_COMMIT"
cp "$HERE/stub/main.c" "$WORK/yanbf/forwarder/source/main.c"
git clone --quiet https://github.com/RocketRobz/NTR_Forwarder.git "$WORK/ntrf"
git -C "$WORK/ntrf" -c advice.detachedHead=false checkout --quiet "$NTRF_COMMIT"
git -C "$WORK/ntrf" apply --ignore-whitespace "$HERE/ntr-forwarder.patch"
git clone --quiet --depth 1 --branch "$MAKEROM_TAG" https://github.com/3DSGuy/Project_CTR.git "$WORK/pctr"
[ "$(git -C "$WORK/pctr" rev-parse HEAD)" = "$MAKEROM_COMMIT" ] || { echo "makerom $MAKEROM_TAG is not at the expected commit" >&2; exit 1; }

cat > "$WORK/inside.sh" <<'INSIDE'
set -euo pipefail
# Debian buster, the base of that image, is only on archive.debian.org by now; the host compiler is only for makerom.
sed -i 's|deb.debian.org|archive.debian.org|g; s|security.debian.org|archive.debian.org|g; /buster-updates/d' /etc/apt/sources.list
rm -f /etc/apt/sources.list.d/buster-backports.list /etc/apt/sources.list.d/devkitpro.list
apt-get update -qq && apt-get install -y -qq make gcc g++ libc6-dev >/dev/null
make -C /w/yanbf/forwarder >/dev/null
make -C /w/ntrf/SD_Card/sd >/dev/null
cp /w/ntrf/SD_Card/sd/*.nds /out/nds-sdcard.nds
# The tag the stub compares (nds/stub/main.c), after the program's data: it tells our sdcard.nds, and which build, from the user's.
printf 'NSUI-SDCARD:%s' "$(sha256sum /out/nds-sdcard.nds | cut -c1-16)" >> /out/nds-sdcard.nds
make -C /w/pctr/makerom deps >/dev/null 2>&1 || true
make -C /w/pctr/makerom -j"$(nproc)" >/dev/null
MAKEROM="$(find /w/pctr/makerom -name makerom -type f -perm -u+x | head -1)"

# Placeholders: the app writes its own path, icon, banner, name, product code and title ID into every CIA.
mkdir -p /w/romfs
printf 'sd:/roms/nds/game.nds' > /w/romfs/path.txt
printf 'SMDH' > /w/icon.smdh
truncate -s $((0x36C0)) /w/icon.smdh
# YANBF's permissions are kept as they are; only the launch splash is the homebrew one, not Nintendo's.
sed 's/^\( *Logo *: *\)Nintendo/\1Homebrew/' /w/yanbf/generator/data/build-cia.rsf > /w/forwarder.rsf
# Title version 1.7.0 is above YANBF 1.6.3, so a CIA made from this installs over a YANBF forwarder with the same title ID.
"$MAKEROM" -f cia -target t -exefslogo -rsf /w/forwarder.rsf -elf /w/yanbf/forwarder/forwarder.elf -icon /w/icon.smdh \
  -o /out/nds-template.cia -major 1 -minor 7 -micro 0 -DAPP_VERSION_MAJOR=1 -DAPP_ROMFS=/w/romfs \
  -DAPP_TITLE=ndsfwd -DAPP_PRODUCT_CODE=CTR-H-NDSF -DAPP_UNIQUE_ID=0xFF400
INSIDE

echo "==> build (devkitARM in Docker)"
docker run --rm --platform linux/amd64 -v "$WORK:/w" -v "$OUT:/out" "$IMAGE" bash /w/inside.sh
echo "built $OUT/nds-template.cia and $OUT/nds-sdcard.nds"
