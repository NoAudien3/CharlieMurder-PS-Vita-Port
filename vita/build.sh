#!/bin/bash
# CM-VITA: build the Charlie Murder VPK (Linux host).
# Inputs: the owner's CharlieMurder.exe (GAME_EXE), FNA (net8) + offline FNA.Steamworks (managed/),
#         the Shepherd Mono fork runtime + cross compiler, native libs in $PREFIX.
# Output: out/charlie-murder-vita.vpk (+ build summary in out/).
set -euo pipefail
HERE=$(cd "$(dirname "$0")" && pwd)
export VITASDK=${VITASDK:-$HOME/vitasdk} PATH="$HOME/vitasdk/bin:$PATH"
SW=$HOME/sw
R=$SW/runtime
RT=$SW/obj/vita-runtime
X=$SW/obj/cross-vita/out/bin/mono-aot-cross
# LLVM-enabled cross compiler (same runtime sources) and the dotnet LLVM 16 tools; CM_LLVM_SET lists the
# assemblies compiled through LLVM (space separated); empty = all mini
XL=$SW/obj/cross-vita-llvm/out/bin/mono-aot-cross
LLVM_SDK=$HOME/sw/llvm/sdk/tools/linux-x64
LLVM_BIN=$HOME/sw/llvm/tools/tools/linux-x64/bin
CM_LLVM_SET=${CM_LLVM_SET-CharlieMurder}
CM_LLVM_LLC=${CM_LLVM_LLC:-}
PACK=$SW/packs/mono.linux-arm.8.0.31/runtimes/linux-arm
PREFIX=$HOME/cmport/prefix
SHIM=$HOME/ext/shepherd/vita/runtime/system-native
GAME_EXE=${GAME_EXE:-"/mnt/user-data/uploads/Charlie Murder/CharlieMurder.exe"}
MANAGED_EXTRA=("$HOME/cmport/managed/fna/FNA.dll" "$HOME/cmport/managed/steam/FNA.Steamworks.dll" "$HOME/cmport/managed/addons/CMAddons.dll")
W=$HOME/cmport/work
OUT=$HERE/out
TITLE_ID=CMRD00001
TITLE="Charlie Murder"
mkdir -p "$W/bcl" "$W/aot" "$W/obj" "$OUT"
BUILD_ID=$(date -u +%Y%m%d-%H%M%S)

echo "== 1. managed set"
rm -f "$W/bcl"/*.dll "$W/bcl"/*.exe
cp "$PACK"/lib/net8.0/*.dll "$W/bcl/"
cp "$PACK/native/System.Private.CoreLib.dll" "$W/bcl/"
cp "$GAME_EXE" "$W/bcl/CharlieMurder.exe"
cp "${MANAGED_EXTRA[@]}" "$W/bcl/"
"$HOME/dotnet/dotnet" "$HOME/cmport/tools/cmpatch/out/cmpatch.dll" "$W/bcl/CharlieMurder.exe" ${CM_PROFILE:+--profile "$W/bcl/FNA.dll"} ${CM_PROBE:+--probe} || exit 1
# shipped: every assembly (loaded from app0:managed/ on demand); AOT: the hot set in aot-set.txt (the rest is interpreted)
( cd "$W/bcl" && ls *.dll *.exe | sort -f ) > "$W/obj/shipped.txt"
mapfile -t SHIPPED < "$W/obj/shipped.txt"
: > "$W/obj/closure.txt"
while read -r a; do for e in dll exe; do [ -f "$W/bcl/$a.$e" ] && echo "$a.$e" >> "$W/obj/closure.txt"; done; done < "$HERE/aot-set.txt"
mapfile -t ASMS < "$W/obj/closure.txt"
echo "   ${#SHIPPED[@]} assemblies shipped, ${#ASMS[@]} AOT-compiled"

echo "== 2. static AOT"
export MONO_AGGRESSIVE_INLINELIMIT=${MONO_AGGRESSIVE_INLINELIMIT:-256}
AOT_OPTS="full,interp,static,asmonly,direct-icalls,direct-pinvoke,nodebug,mtriple=armv7-vita-eabihf"
CORELIB_TRAMPS=",ntrampolines=8192,nrgctx-trampolines=8192,nimt-trampolines=2048,ngsharedvt-trampolines=4096,nftnptr-arg-trampolines=4096,nunbox-arbitrary-trampolines=1024"
XHASH=$(sha256sum "$X" | cut -c1-16)
for f in "${ASMS[@]}"; do
  a=${f%.*}; dll="$W/bcl/$f"; s="$W/aot/$a.s"; o="$W/aot/$a.o"
  if [ "$a" = System.Private.CoreLib ]; then EXTRA=$CORELIB_TRAMPS; DEPS=$(cat "$dll" | sha256sum | cut -c1-16)
  else EXTRA=; DEPS=$(cat "$W/obj/closure.txt" | while read -r d; do cat "$W/bcl/$d"; done | sha256sum | cut -c1-16); fi
  want="$XHASH $DEPS $AOT_OPTS$EXTRA inl=$MONO_AGGRESSIVE_INLINELIMIT opt=${CM_MONO_OPT:-}"
  [[ " $CM_LLVM_SET " == *" $a "* ]] && want="$want llvm=$(sha256sum "$XL" | cut -c1-16) llc=${CM_LLVM_LLC:-} range=${CM_LLVM_MIN:-}-${CM_LLVM_MAX:-} ex=${CM_LLVM_EXCLUDE:-} noeh=${CM_LLVM_NO_EH:-} nogs=${CM_LLVM_NO_GSHARED:-} nosp=${CM_LLVM_NO_SAFEPOINTS:-} rng=${CM_LLVM_RANGES:-} nod=${CM_LLVM_NO_DIRECT:-}"
  if [ -f "$o" ] && [ "$(cat "$W/aot/$a.stamp" 2>/dev/null)" = "$want" ]; then echo "   $a: cached"; continue; fi
  rm -f "$W/aot/$a.stamp"
  if [[ " $CM_LLVM_SET " == *" $a "* ]]; then
    # LLVM backend: mini emits the data/trampoline assembly, LLVM (opt+llc) the method code; merged with ld -r
    rm -f "$W/aot/$a-llvm.o"
    LD_LIBRARY_PATH="$LLVM_SDK/lib" MONO_PATH="$W/bcl" "$XL" "--aot=$AOT_OPTS$EXTRA,llvm,llvm-path=$LLVM_BIN/,llvm-outfile=$W/aot/$a-llvm.o,temp-path=$W/aot,${CM_LLVM_LLC:+llvmllc=$CM_LLVM_LLC,}outfile=$s" "$dll" > "$W/aot/$a.log" 2>&1 || { tail -20 "$W/aot/$a.log"; exit 1; }
    arm-vita-eabi-as -mfpu=neon -mfloat-abi=hard -o "$W/aot/$a-mini.o" "$s"
    arm-vita-eabi-ld -r -o "$o" "$W/aot/$a-mini.o" "$W/aot/$a-llvm.o"
    rm -f "$W/aot/$a.s.bc" "$W/aot/$a.s.opt.bc"
  else
  MONO_PATH="$W/bcl" "$X" ${CM_MONO_OPT:+-O=${CM_MONO_OPT:-}} --aot=$AOT_OPTS$EXTRA,outfile="$s" "$dll" > "$W/aot/$a.log" 2>&1 || { tail -20 "$W/aot/$a.log"; exit 1; }
  arm-vita-eabi-as -mfpu=neon -mfloat-abi=hard -o "$o" "$s"
  fi
  echo "$want" > "$W/aot/$a.stamp"
  echo "   $a: $(grep -o 'Compiled: [0-9/]*' "$W/aot/$a.log" | tail -1)"
done
: > "$OUT/aot-sizes.txt"
for f in "${ASMS[@]}"; do a=${f%.*}; t=$(arm-vita-eabi-size "$W/aot/$a.o" | tail -1 | awk '{print $1}'); echo "$a $t" >> "$OUT/aot-sizes.txt"; done
awk '{s+=$2} END {printf "   AOT text total: %.1f MiB\n", s/1048576}' "$OUT/aot-sizes.txt"

echo "== 3. System.Native shim"
CFLAGS=(-O2 -g0 -Wall -Wno-unused-function -ffunction-sections -fdata-sections -D_GNU_SOURCE -DTARGET_UNIX -D__vita__ -mcpu=cortex-a9 -mfpu=neon)
sed -e 's/^#cmakedefine01 \([A-Z0-9_]*\)/#define \1 0/' "$R/src/native/libs/Common/pal_config.h.in" > "$W/obj/pal_config.h"
printf '#undef HAVE_GNU_STRERROR_R\n#define HAVE_GNU_STRERROR_R 1\n#undef HAVE_STRLCPY\n#define HAVE_STRLCPY 1\n' >> "$W/obj/pal_config.h"
NATIVE_INC=(-I"$W/obj" -I"$R/src/native/libs/System.Native" -I"$R/src/native/libs/Common" -I"$R/src/native")
arm-vita-eabi-gcc "${CFLAGS[@]}" "${NATIVE_INC[@]}" -c "$SHIM/pal_vita.c" -o "$W/obj/pal_vita.o"
arm-vita-eabi-gcc "${CFLAGS[@]}" -c "$SHIM/pal_vita_misc.c" -o "$W/obj/pal_vita_misc.o"
arm-vita-eabi-gcc "${CFLAGS[@]}" -c "$SHIM/vita_pthread_fix.c" -o "$W/obj/vita_pthread_fix.o"
rm -f "$W/obj/libSystem.Native.vita.a"
arm-vita-eabi-ar rcs "$W/obj/libSystem.Native.vita.a" "$W/obj/pal_vita.o" "$W/obj/pal_vita_misc.o" "$W/obj/vita_pthread_fix.o"

echo "== 4. native symbol resolution (P/Invoke targets, stubs for the missing)"
# local-network multiplayer transport (P/Invoke "cmlan" from the offline FNA.Steamworks)
arm-vita-eabi-gcc "${CFLAGS[@]}" -c "$HERE/cmlan.c" -o "$W/obj/cmlan.o"
rm -f "$W/obj/libcmlan.a"; arm-vita-eabi-ar rcs "$W/obj/libcmlan.a" "$W/obj/cmlan.o"
NATIVE_LIBS=("$PREFIX/lib/libFNA3D.a" "$PREFIX/lib/libmojoshader.a" "$PREFIX/lib/libFAudio.a" "$PREFIX/lib/libSDL3.a" "$PREFIX/lib/libvitaGL.a" "$W/obj/libcmlan.a")
SYSLIB=$VITASDK/arm-vita-eabi/lib
{ for l in "${NATIVE_LIBS[@]}" "$W/obj/libSystem.Native.vita.a" "$RT/mono/mini/libmonosgen-2.0.a" "$SYSLIB/libc.a" "$SYSLIB/libm.a" "$SYSLIB/libpthread.a"; do
    arm-vita-eabi-nm -g --defined-only "$l" 2>/dev/null | awk 'NF==3 && ($2=="T"||$2=="W") {print $3}'; done
  printf "%s\n" SetDllDirectory SetProcessDPIAware CM_SDL2_GetPlatform CM_PreloadTake CM_ThreadUseCore3; } | sort -u > "$W/obj/defined.txt"
# every P/Invoke entry the managed set can reach (FNA, the game, the BCL's System.Native)
for f in "${ASMS[@]}"; do arm-vita-eabi-nm -u "$W/aot/${f%.*}.o"; done | awk '{print $2}' | sort -u > "$W/obj/aot-undefined.txt"
"$HOME/dotnet/dotnet" "$HOME/cmport/tools/pinvokes/out/pinvokes.dll" $(for f in "${SHIPPED[@]}"; do echo "$W/bcl/$f"; done) < /dev/null | cut -f3 | sort -u > "$W/obj/pinvoke-entries.txt"
mkdir -p "$W/obj/include/mono/utils"
cp "$R/src/mono/mono/utils/mono-vita.h" "$W/obj/include/mono/utils/"
printf '%s\n' "${SHIPPED[@]}" > "$W/obj/shipped-list.txt"
python3 -I "$HERE/gen_tables.py" "$W/obj" "${ASMS[@]}"
arm-vita-eabi-gcc "${CFLAGS[@]}" -I"$R/src/native/public" -I"$W/obj/include" -c "$W/obj/cm_tables.c" -o "$W/obj/cm_tables.o"
arm-vita-eabi-gcc "${CFLAGS[@]}" -c "$W/obj/cm_stubs.c" -o "$W/obj/cm_stubs.o"
echo "   $(grep -c . "$W/obj/stubbed.txt") entries stubbed (not on the Vita): $(head -c 300 "$W/obj/stubbed.txt" | tr '\n' ' ')..."

do_host_and_link () {
echo "== 5. host"
mkdir -p "$W/obj/include/mono/utils"
cp "$R/src/mono/mono/utils/mono-vita.h" "$W/obj/include/mono/utils/"
arm-vita-eabi-gcc "${CFLAGS[@]}" -I"$W/obj/include" -I"$R/src/native/public" -I"$R/src/mono" -DCM_BUILD_ID="\"$BUILD_ID\"" -DCM_PAD=${CM_PAD_BYTES:-8192} -c "$HERE/host.c" -o "$W/obj/host.o"

echo "== 6. link"
AOT_OBJS=(); for f in "${ASMS[@]}"; do AOT_OBJS+=("$W/aot/${f%.*}.o"); done
MONO_LIBS=("$RT/mono/mini/libmonosgen-2.0.a" "$RT/mono/mini/libmono-component-marshal-ilgen-static.a"
           "$RT/mono/mini/libmono-component-debugger-stub-static.a" "$RT/mono/mini/libmono-component-hot_reload-stub-static.a"
           "$RT/mono/mini/libmono-component-diagnostics_tracing-stub-static.a")
arm-vita-eabi-gcc -Wl,-q -Wl,--gc-sections -Wl,--no-enum-size-warning -Wl,--undefined=sceUserMainThreadStackSize -Wl,--undefined=cm_layout_pad -Wl,--wrap=malloc -Wl,--wrap=calloc -Wl,--wrap=realloc -Wl,--wrap=memalign -Wl,--wrap=sceKernelCreateThread -Wl,-Map="$W/obj/cm.map" -o "$W/obj/cm.elf" \
  "$W/obj/host.o" "$W/obj/cm_tables.o" "$W/obj/cm_stubs.o" "${AOT_OBJS[@]}" \
  -Wl,--start-group "${MONO_LIBS[@]}" "$W/obj/libSystem.Native.vita.a" "${NATIVE_LIBS[@]}" -Wl,--end-group \
  -L"$PREFIX/lib" -lvitashark -lSceShaccCgExt -lmathneon -ltaihen_stub -lSceShaccCg_stub -lSceKernelDmacMgr_stub \
  -lSceNet_stub -lSceNetCtl_stub -lSceNotificationUtil_stub_weak -lSceGxm_stub -lSceDisplay_stub -lSceCtrl_stub -lSceAppMgr_stub -lSceAppUtil_stub -lSceAudio_stub -lSceAudioIn_stub \
  -lSceSysmodule_stub -lSceIofilemgr_stub -lSceCommonDialog_stub -lSceTouch_stub -lSceHid_stub -lSceMotion_stub \
  -lScePower_stub -lSceProcessmgr_stub -lSceCamera_stub -lSceIme_stub -lSceRtc_stub \
  -lSceLibKernel_stub -lSceKernelThreadMgr_stub -lSceKernelModulemgr_stub -lSceSysmem_stub \
  -lpthread -lm -lc -lstdc++ 2> "$W/obj/link.log" \
  || { grep -E "undefined reference|error" "$W/obj/link.log" | sed 's/.*undefined reference to/undefined:/' | sort | uniq -c | sort -rn | head -40; exit 1; }
}
CM_PAD_BYTES=8192
do_host_and_link
# vita-elf-create needs ~5 KiB free between the text segment and the data segment (aligned to 64 KiB).
# If the text ends too close to that boundary, grow the pad so the data segment moves to the next one.
read -r s0end s1start < <(arm-vita-eabi-readelf -lW "$W/obj/cm.elf" | python3 -c "
import sys
L=[l.split() for l in sys.stdin if l.split()[:1]==['LOAD']]
print(int(L[0][2],16)+int(L[0][5],16), int(L[1][2],16))")
gap=$(( s1start - s0end ))
if [ "$gap" -lt 8192 ]; then
  CM_PAD_BYTES=$(( 8192 + gap + 4096 )); echo "   text ends ${gap} bytes before the data segment: relinking with a ${CM_PAD_BYTES}-byte layout pad"
  do_host_and_link
fi
arm-vita-eabi-size "$W/obj/cm.elf" | tee "$OUT/elf-size.txt"

echo "== 7. SELF + VPK"
vita-elf-create "$W/obj/cm.elf" "$W/obj/cm.velf" > "$W/obj/velf.log" 2>&1 || { tail -20 "$W/obj/velf.log"; exit 1; }
vita-make-fself -c "$W/obj/cm.velf" "$W/obj/eboot.bin"
vita-mksfoex -s TITLE_ID=$TITLE_ID -s APP_VER=00.01 -d ATTRIBUTE2=12 "$TITLE" "$W/obj/param.sfo"
LA=$HOME/ext/shepherd/vita/probe/sce_sys/livearea/contents
PACKED=(); for f in "${SHIPPED[@]}"; do PACKED+=(-a "$W/bcl/$f=managed/$f"); done
VPK="$OUT/charlie-murder-vita.vpk"; rm -f "$VPK"
vita-pack-vpk -s "$W/obj/param.sfo" -b "$W/obj/eboot.bin" "${PACKED[@]}" \
  -a "$HERE/sce_sys/icon0.png=sce_sys/icon0.png" -a "$LA/template.xml=sce_sys/livearea/contents/template.xml" \
  -a "$LA/bg.png=sce_sys/livearea/contents/bg.png" -a "$LA/startup.png=sce_sys/livearea/contents/startup.png" "$VPK" > /dev/null
echo "build $BUILD_ID" > "$OUT/build.txt"
ls -la "$VPK" | awk '{print "   " $5 " bytes " $9}'
