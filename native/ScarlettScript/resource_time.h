// SPDX-License-Identifier: Apache-2.0
// The harmless part of `os`: time, date, clock and difftime. Nothing that touches the computer.
#pragma once

extern "C" {
#include "lua.h"
#include "lauxlib.h"
}

#include <cstring>
#include <ctime>

namespace scarlett
{
namespace clock_detail
{
inline bool Split(time_t t, bool utc, std::tm& out)
{
#if defined(_WIN32)
    return (utc ? gmtime_s(&out, &t) : localtime_s(&out, &t)) == 0;
#else
    return (utc ? gmtime_r(&t, &out) : localtime_r(&t, &out)) != nullptr;
#endif
}

inline int Field(lua_State* s, const char* name, int missing)
{
    lua_getfield(s, 1, name);
    int ok = 0;
    const lua_Integer v = lua_tointegerx(s, -1, &ok);
    if (!ok && (!lua_isnil(s, -1) || missing < 0)) return luaL_error(s, "field '%s' is missing in the date, or is not a whole number", name);
    if (ok && (v < -100000 || v > 100000)) return luaL_error(s, "field '%s' is out of range", name);
    lua_pop(s, 1);
    return ok ? int(v) : missing;
}

inline int Time(lua_State* s)
{
    if (lua_isnoneornil(s, 1)) { lua_pushinteger(s, lua_Integer(std::time(nullptr))); return 1; }
    luaL_checktype(s, 1, LUA_TTABLE);
    std::tm d{};
    d.tm_year = Field(s, "year", -1) - 1900;
    d.tm_mon = Field(s, "month", -1) - 1;
    d.tm_mday = Field(s, "day", -1);
    d.tm_hour = Field(s, "hour", 12);
    d.tm_min = Field(s, "min", 0);
    d.tm_sec = Field(s, "sec", 0);
    d.tm_isdst = -1;
    const time_t t = std::mktime(&d);
    if (t == time_t(-1)) return luaL_error(s, "this date cannot be represented");
    lua_pushinteger(s, lua_Integer(t));
    return 1;
}

inline int Date(lua_State* s)
{
    const char* f = luaL_optstring(s, 1, "%c");
    const time_t t = lua_isnoneornil(s, 2) ? std::time(nullptr) : time_t(luaL_checkinteger(s, 2));
    const bool utc = *f == '!';
    if (utc) ++f;
    std::tm d{};
    if (!Split(t, utc, d)) return luaL_error(s, "this date cannot be represented");
    if (std::strncmp(f, "*t", 2) == 0)
    {
        lua_createtable(s, 0, 9);
        auto set = [&](const char* k, int v) { lua_pushinteger(s, v); lua_setfield(s, -2, k); };
        set("year", d.tm_year + 1900); set("month", d.tm_mon + 1); set("day", d.tm_mday);
        set("hour", d.tm_hour); set("min", d.tm_min); set("sec", d.tm_sec); set("yday", d.tm_yday + 1); set("wday", d.tm_wday + 1);
        lua_pushboolean(s, d.tm_isdst > 0); lua_setfield(s, -2, "isdst");
        return 1;
    }
    luaL_Buffer out;
    luaL_buffinit(s, &out);
    for (; *f; ++f)
    {
        if (*f != '%') { luaL_addchar(&out, *f); continue; }
        // An unknown letter would end the program inside strftime.
        if (!f[1] || !std::strchr("aAbBcdHIjmMpSUwWxXyYzZ%", f[1])) return luaL_error(s, "'%%%c' is not known in a date", f[1] ? f[1] : ' ');
        const char one[3] = { '%', *++f, 0 };
        char text[128];
        luaL_addlstring(&out, text, std::strftime(text, sizeof(text), one, &d));
    }
    luaL_pushresult(&out);
    return 1;
}

inline int Clock(lua_State* s) { lua_pushnumber(s, double(std::clock()) / CLOCKS_PER_SEC); return 1; }
inline int Difference(lua_State* s) { lua_pushnumber(s, double(luaL_checkinteger(s, 1) - luaL_checkinteger(s, 2))); return 1; }
} // namespace clock_detail

inline void OpenTime(lua_State* s)
{
    static const luaL_Reg os[] = { { "time", clock_detail::Time }, { "date", clock_detail::Date }, { "clock", clock_detail::Clock },
        { "difftime", clock_detail::Difference }, { nullptr, nullptr } };
    luaL_newlib(s, os);
    lua_setglobal(s, "os");
}
} // namespace scarlett
