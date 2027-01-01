// SPDX-License-Identifier: Apache-2.0
// What the Lua of FiveM has and the one that is built here lacks: table.clone, table.wipe and a debug.getinfo that only reads.
#pragma once

#include "resource_values.h"

extern "C" void scarlett_spend(lua_State* s, size_t steps);  // in resource_vm.cpp

namespace scarlett::tables
{
constexpr size_t kEach = 16;  // entries that weigh as much as one instruction

/// table.clone(table): another one with the same content. The tables that it holds are the same ones.
inline int Clone(lua_State* s)
{
    luaL_checktype(s, 1, LUA_TTABLE);
    lua_settop(s, 1);
    lua_createtable(s, int(lua_rawlen(s, 1) & 0x3FFFFF), 0);
    size_t n = 0;
    lua_pushnil(s);
    while (lua_next(s, 1) != 0)
    {
        if (++n % kEach == 0) scarlett_spend(s, 1);
        lua_pushvalue(s, -2);
        lua_insert(s, -2);
        lua_rawset(s, 2);
    }
    return 1;
}

/// table.wipe(table): empties it, and gives it back.
inline int Wipe(lua_State* s)
{
    luaL_checktype(s, 1, LUA_TTABLE);
    lua_settop(s, 1);
    size_t n = 0;
    lua_pushnil(s);
    while (lua_next(s, 1) != 0)
    {
        if (++n % kEach == 0) scarlett_spend(s, 1);
        lua_pop(s, 1);
        lua_pushvalue(s, -1);
        lua_pushnil(s);
        lua_rawset(s, 1);  // to empty an entry that is there does not disturb lua_next
    }
    return 1;
}

/// debug.getinfo([thread,] level or function [, what]): where a function is written and what it takes. It changes nothing. The function itself
/// only comes when it was written in a file: with one of the engine a script could reach what is not its own.
inline int Info(lua_State* s)
{
    const int first = lua_isthread(s, 1) ? 1 : 0;
    lua_State* of = first ? lua_tothread(s, 1) : s;
    lua_Debug at{};
    const char* asked = luaL_optstring(s, first + 2, "Slnu");
    char what[10] = {};
    size_t n = 0;
    if (lua_isfunction(s, first + 1)) what[n++] = '>';
    for (const char* c = asked; *c; ++c)
    {
        if (!std::strchr("SlnutfLr", *c)) return luaL_argerror(s, first + 2, "invalid option");
        if (std::strchr("Slnutf", *c) && !std::strchr(what, *c)) what[n++] = *c;
    }
    if (what[0] == '>') { lua_pushvalue(s, first + 1); if (of != s) lua_xmove(s, of, 1); }
    else
    {
        const lua_Integer level = luaL_checkinteger(s, first + 1);
        if (level < 0 || level > 0xFFFF || !lua_getstack(of, int(level), &at)) { lua_pushnil(s); return 1; }
    }
    if (!lua_getinfo(of, what, &at)) return luaL_argerror(s, first + 2, "invalid option");
    const auto has = [&](char c) { return std::strchr(what, c) != nullptr; };
    if (has('f') && of != s) lua_xmove(of, s, 1);
    lua_newtable(s);
    if (has('f'))
    {
        if (!has('S')) { lua_Debug made{}; lua_pushvalue(s, -2); lua_getinfo(s, ">S", &made); at.source = made.source; at.srclen = made.srclen; }
        // Somebody who walks through the levels goes on past one of those: there is a function in its place, that does nothing.
        if (at.srclen > 0 && at.source[0] == '@') lua_pushvalue(s, -2); else lua_pushcfunction(s, [](lua_State*) { return 0; });
        lua_setfield(s, -2, "func");
        lua_remove(s, -2);
    }
    if (has('S'))
    {
        lua_pushlstring(s, at.source, at.srclen); lua_setfield(s, -2, "source");
        lua_pushstring(s, at.short_src); lua_setfield(s, -2, "short_src");
        lua_pushstring(s, at.what); lua_setfield(s, -2, "what");
        lua_pushinteger(s, at.linedefined); lua_setfield(s, -2, "linedefined");
        lua_pushinteger(s, at.lastlinedefined); lua_setfield(s, -2, "lastlinedefined");
    }
    if (has('l')) { lua_pushinteger(s, at.currentline); lua_setfield(s, -2, "currentline"); }
    if (has('n')) { lua_pushstring(s, at.name); lua_setfield(s, -2, "name"); lua_pushstring(s, at.namewhat); lua_setfield(s, -2, "namewhat"); }
    if (has('u'))
    {
        lua_pushinteger(s, at.nups); lua_setfield(s, -2, "nups");
        lua_pushinteger(s, at.nparams); lua_setfield(s, -2, "nparams");
        lua_pushboolean(s, at.isvararg); lua_setfield(s, -2, "isvararg");
    }
    if (has('t')) { lua_pushboolean(s, at.istailcall); lua_setfield(s, -2, "istailcall"); }
    return 1;
}
} // namespace scarlett::tables
