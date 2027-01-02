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
# This Lua forgets a key that was taken out when the memory is cleaned, and a loop with pairs() that was standing on it stops with
# "invalid key to 'next'". In these copies the empty place still says which key it had, and next() looks for it there. The same as in build_script.ps1.
sed -e 's|^    setdeadkey(n);.*$|    keytt(n) = LUA_TTABLE;|' "$LUA_DIR/lgc.c" > "$OBJ/lgc.c"
sed -e 's#^static unsigned int findindex (lua_State \*L, Table \*t, TValue \*key,$#static const TValue *scarlett_emptied(Table *t, const TValue *key) { for (Node *n = mainpositionTV(t, key);; n += gnext(n)) { if (keytt(n) == LUA_TTABLE \&\& gckey(n) == gcvalue(key)) return gval(n); if (gnext(n) == 0) return \&absentkey; } }\n&#' \
    -e 's#^    const TValue \*n = getgeneric(t, key);$#&\n    if (isabstkey(n) \&\& iscollectable(key)) n = scarlett_emptied(t, key);#' \
    "$LUA_DIR/ltable.c" > "$OBJ/ltable.c"
[ "$(grep -c '^    keytt(n) = LUA_TTABLE;$' "$OBJ/lgc.c")" = 1 ] && [ "$(grep -c scarlett_emptied "$OBJ/ltable.c")" = 2 ] || { echo "lgc.c or ltable.c is not the expected one" >&2; exit 1; }
for f in lgc ltable; do cc $LUA_FLAGS -I"$LUA_DIR" -c "$OBJ/$f.c" -o "$OBJ/$f.o"; done

for f in "$LUA_DIR"/*.c; do
  base="$(basename "$f")"
  case "$base" in
    lua.c|luac.c|onelua.c|ltests.c|liolib.c|loslib.c|loadlib.c|ldblib.c|linit.c|lstrlib.c|lgc.c|ltable.c) continue ;;
  esac
  cc $LUA_FLAGS -c "$f" -o "$OBJ/${base%.c}.o"
done

QJS_FLAGS="-O2 -fPIC -std=c11 -D_GNU_SOURCE -DQUICKJS_NG_BUILD"
for f in dtoa.c libregexp.c libunicode.c; do
  cc $QJS_FLAGS -c "$QJS_DIR/$f" -o "$OBJ/${f%.c}.o"
done
# QuickJS asks whether to go on every so many steps, but not inside the functions that walk through a list that only says that it is long,
# nor while it looks for a text inside another (scarlett_js_spend, in resource_js.cpp). And where it was left without memory it went on with
# work that was half done, and while it reads a script it writes past the end of what it did not get: it says when it does, and gets it
# (scarlett_js_reading), and between one word and the next it asks whether to go on. The same changes as in build_script.ps1.
sed -e 's|^#define JS_INTERRUPT_COUNTER_INIT 10000$|#define JS_INTERRUPT_COUNTER_INIT 200\nint scarlett_js_spend(size_t steps);\nvoid scarlett_js_reading(int more);|' \
    -e '/^static int JS_TryGetPropertyInt64(.*pval)$/,/^$/ s|^    int present;$|&\n    if (js_poll_interrupts(ctx)) { *pval = JS_EXCEPTION; return -1; }|' \
    -e '/^JSValue JS_GetPropertyInt64(/,/^$/ s|^    JSValue val;$|&\n    if (js_poll_interrupts(ctx)) return JS_EXCEPTION;|' \
    -e '/^int JS_SetPropertyInt64(/,/^$/ s|^    int res;$|&\n    if (js_poll_interrupts(ctx)) { JS_FreeValue(ctx, val); return -1; }|' \
    -e 's|^    if (psc->exception)$|    if (!psc->exception \&\& js_poll_interrupts(ctx))\n        goto exception;\n&|' \
    -e '/^static int string_cmp(/,/^}/ s|^    int i, c1, c2;$|&\n    if (scarlett_js_spend((size_t)len)) return 1;|' \
    -e 's|^        sh_alloc = js_realloc(ctx, get_alloc_from_shape(sh),$|        sh_alloc = js_realloc_rt(ctx->rt, get_alloc_from_shape(sh),|' \
    -e '/^            \/\* insert again in the GC list \*\/$/,/^$/ s|^            list_add_tail(&sh->header.link, &ctx->rt->gc_obj_list);$|&\n            JS_ThrowOutOfMemory(ctx);|' \
    -e '/^static __exception int next_token(JSParseState \*s)$/,/^$/ s|^    JSAtom atom;$|&\n    if (js_poll_interrupts(s->ctx)) return -1;|' \
    -e 's#^    err = js_parse_program(s);$#    scarlett_js_reading(1);\n&\n    scarlett_js_reading(-1);#' \
    -e 's#^    fun_obj = js_create_function(ctx, fd);$#    scarlett_js_reading(1);\n&\n    scarlett_js_reading(-1);#' \
    -e 's|^    /\* recompute scope linkage \*/$|    if (dbuf_error(\&fd->byte_code)) { JS_ThrowOutOfMemory(ctx); goto fail; }\n&|' \
    -e 's|^    free_bytecode_atoms(ctx->rt, fd->byte_code.buf, fd->byte_code.size,$|    if (!dbuf_error(\&fd->byte_code))\n&|' \
    "$QJS_DIR/quickjs.c" > "$OBJ/quickjs_bounded.c"
[ "$(($(wc -l < "$OBJ/quickjs_bounded.c") - $(wc -l < "$QJS_DIR/quickjs.c")))" = 16 ] && [ "$(grep -c 'js_realloc_rt(ctx->rt, get_alloc_from_shape' "$OBJ/quickjs_bounded.c")" = 1 ] || { echo "quickjs.c is not the expected one" >&2; exit 1; }
cc $QJS_FLAGS -I"$QJS_DIR" -c "$OBJ/quickjs_bounded.c" -o "$OBJ/quickjs.o"

for f in cfxlua_vm.cpp quickjs_vm.cpp resource_js.cpp resource_vm.cpp scarlett_script.cpp; do
  c++ -O2 -fPIC -std=c++17 -I"$ROOT" -I"$LUA_DIR" -I"$QJS_DIR" -c "$ROOT/$f" -o "$OBJ/${f%.cpp}.o"
done

EXT="so"
if [ "$(uname -s)" = "Darwin" ]; then EXT="dylib"; fi
c++ -shared ${LDFLAGS:-} -o "$OUT/libscarlett_script.$EXT" "$OBJ"/*.o -lm -lpthread
echo "Built $OUT/libscarlett_script.$EXT"
