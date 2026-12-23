#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
TP="$ROOT/third_party"
LUA_DIR="$TP/cfxlua"
QJS_DIR="$TP/quickjs"
OUT="$ROOT/out"
mkdir -p "$TP" "$OUT"

if [ ! -f "$LUA_DIR/lgrit.h" ]; then
  curl -fsSL https://github.com/citizenfx/lua/archive/60c8150e6fcab40142a42df94e75b2b0d49484c8.tar.gz -o "$TP/cfxlua.tar.gz"
  mkdir -p "$LUA_DIR" && tar -xzf "$TP/cfxlua.tar.gz" --strip-components=1 -C "$LUA_DIR"
  rm -f "$TP/cfxlua.tar.gz"
fi
if [ ! -f "$QJS_DIR/quickjs.h" ]; then
  curl -fsSL https://github.com/quickjs-ng/quickjs/archive/refs/tags/v0.18.0.tar.gz -o "$TP/quickjs.tar.gz"
  mkdir -p "$QJS_DIR" && tar -xzf "$TP/quickjs.tar.gz" --strip-components=1 -C "$QJS_DIR"
  rm -f "$TP/quickjs.tar.gz"
fi

OBJ="$(mktemp -d)"
trap 'rm -rf "$OBJ"' EXIT

LUA_FLAGS="-O2 -fPIC -DLUA_USE_POSIX -DLUA_C99_MATHLIB -DGRIT_POWER_COMPOUND -DGRIT_POWER_INTABLE -DGRIT_POWER_TABINIT -DGRIT_POWER_SAFENAV -DGRIT_POWER_CCOMMENT -DGRIT_POWER_ANONDO -DGRIT_DEFER -DGRIT_POWER_OITER -DGRIT_COMPAT_IPAIRS -DGRIT_POWER_TCREATE -DGRIT_POWER_TTYPE"
# The search for patterns in the string library can last for minutes without running one Lua instruction, so no hook can
# stop it. A copy of that file tells the runtime how much it works (scarlett_spend, in resource_vm.cpp).
sed -e 's|^typedef struct MatchState {|void scarlett_spend(lua_State *L, size_t steps);\n&|' \
    -e 's|^    int c = uchar(\*s);|&\n    scarlett_spend(ms->L, (size_t)(ep - p) >> 2);|' \
    -e 's|^    int cont = 1;|&\n    scarlett_spend(ms->L, (size_t)(ms->src_end - s) >> 4);|' \
    -e 's|^  len = ms->capture\[l\]\.len;|&\n  scarlett_spend(ms->L, len >> 4);|' \
    -e "s|^  init: /\\* using goto's to optimize tail recursion \\*/|&\\n  scarlett_spend(ms->L, 1);|" \
    "$LUA_DIR/lstrlib.c" > "$OBJ/lstrlib.c"
[ "$(grep -c scarlett_spend "$OBJ/lstrlib.c")" = 5 ] || { echo "lstrlib.c is not the expected one" >&2; exit 1; }
cc $LUA_FLAGS -I"$LUA_DIR" -c "$OBJ/lstrlib.c" -o "$OBJ/lstrlib.o"

for f in "$LUA_DIR"/*.c; do
  base="$(basename "$f")"
  case "$base" in
    lua.c|luac.c|onelua.c|ltests.c|liolib.c|loslib.c|loadlib.c|ldblib.c|linit.c|lstrlib.c) continue ;;
  esac
  cc $LUA_FLAGS -c "$f" -o "$OBJ/${base%.c}.o"
done

QJS_FLAGS="-O2 -fPIC -std=c11 -D_GNU_SOURCE -DQUICKJS_NG_BUILD"
for f in dtoa.c libregexp.c libunicode.c quickjs.c; do
  cc $QJS_FLAGS -c "$QJS_DIR/$f" -o "$OBJ/${f%.c}.o"
done

for f in cfxlua_vm.cpp quickjs_vm.cpp resource_vm.cpp scarlett_script.cpp; do
  c++ -O2 -fPIC -std=c++17 -I"$ROOT" -I"$LUA_DIR" -I"$QJS_DIR" -c "$ROOT/$f" -o "$OBJ/${f%.cpp}.o"
done

EXT="so"
if [ "$(uname -s)" = "Darwin" ]; then EXT="dylib"; fi
c++ -shared -o "$OUT/libscarlett_script.$EXT" "$OBJ"/*.o -lm -lpthread
echo "Built $OUT/libscarlett_script.$EXT"
