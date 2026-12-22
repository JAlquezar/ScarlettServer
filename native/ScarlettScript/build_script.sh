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
for f in "$LUA_DIR"/*.c; do
  base="$(basename "$f")"
  case "$base" in
    lua.c|luac.c|onelua.c|ltests.c|liolib.c|loslib.c|loadlib.c|ldblib.c|linit.c) continue ;;
  esac
  cc $LUA_FLAGS -c "$f" -o "$OBJ/${base%.c}.o"
done

QJS_FLAGS="-O2 -fPIC -std=c11 -D_GNU_SOURCE -DQUICKJS_NG_BUILD"
for f in dtoa.c libregexp.c libunicode.c quickjs.c; do
  cc $QJS_FLAGS -c "$QJS_DIR/$f" -o "$OBJ/${f%.c}.o"
done

for f in cfxlua_vm.cpp quickjs_vm.cpp scarlett_script.cpp; do
  c++ -O2 -fPIC -std=c++17 -I"$ROOT" -I"$LUA_DIR" -I"$QJS_DIR" -c "$ROOT/$f" -o "$OBJ/${f%.cpp}.o"
done

EXT="so"
if [ "$(uname -s)" = "Darwin" ]; then EXT="dylib"; fi
c++ -shared -o "$OUT/libscarlett_script.$EXT" "$OBJ"/*.o -lm -lpthread
echo "Built $OUT/libscarlett_script.$EXT"
