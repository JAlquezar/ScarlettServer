// SPDX-License-Identifier: Apache-2.0
// Values of a resource: Lua <-> MessagePack and Lua <-> JSON, straight from the Lua stack.
// Same extensions as scarlett_msgpack.h (10..13), plus 14 for a function that lives in another resource.
#pragma once

extern "C" {
#include "lua.h"
#include "lauxlib.h"
}

#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <vector>

namespace scarlett::values
{
using Bytes = std::vector<uint8_t>;

constexpr int kMaxDepth = 24;
constexpr size_t kMaxBytes = 4u << 20;
constexpr uint8_t kExtVec2 = 10, kExtVec3 = 11, kExtVec4 = 12, kExtQuat = 13, kExtFunction = 14;

/// What the machine has to say about functions. Without it a function becomes nil.
struct FunctionBridge
{
    virtual ~FunctionBridge() = default;
    /// The function is at idx. Gives its owner and its number there.
    virtual void Name(lua_State* s, int idx, uint32_t& instance, uint32_t& ref) = 0;
    /// Pushes something that calls that function.
    virtual void Push(lua_State* s, uint32_t instance, uint32_t ref) = 0;
};

inline void PutBE(Bytes& o, uint64_t v, int bytes)
{
    for (int i = bytes - 1; i >= 0; --i) o.push_back(uint8_t(v >> (8 * i)));
}
inline void PutLE32(Bytes& o, uint32_t v)
{
    for (int i = 0; i < 4; ++i) o.push_back(uint8_t(v >> (8 * i)));
}
inline void PutFloat(Bytes& o, double d)
{
    float f = float(d); uint32_t u; std::memcpy(&u, &f, 4); PutLE32(o, u);
}
inline void PutInt(Bytes& o, int64_t v)
{
    if (v >= -32 && v <= 127) o.push_back(uint8_t(int8_t(v)));
    else if (v >= INT8_MIN && v <= INT8_MAX) { o.push_back(0xD0); PutBE(o, uint64_t(v), 1); }
    else if (v >= INT16_MIN && v <= INT16_MAX) { o.push_back(0xD1); PutBE(o, uint64_t(v), 2); }
    else if (v >= INT32_MIN && v <= INT32_MAX) { o.push_back(0xD2); PutBE(o, uint64_t(v), 4); }
    else { o.push_back(0xD3); PutBE(o, uint64_t(v), 8); }
}
inline void PutString(Bytes& o, const char* s, size_t n)
{
    if (n <= 31) o.push_back(uint8_t(0xA0 | n));
    else if (n <= 0xFF) { o.push_back(0xD9); PutBE(o, n, 1); }
    else if (n <= 0xFFFF) { o.push_back(0xDA); PutBE(o, n, 2); }
    else { o.push_back(0xDB); PutBE(o, n, 4); }
    o.insert(o.end(), s, s + n);
}
inline void PutArrayHeader(Bytes& o, size_t n)
{
    if (n <= 15) o.push_back(uint8_t(0x90 | n));
    else if (n <= 0xFFFF) { o.push_back(0xDC); PutBE(o, n, 2); }
    else { o.push_back(0xDD); PutBE(o, n, 4); }
}

/// Entries of the table, and whether its keys are exactly 1..n.
inline size_t CountEntries(lua_State* s, int idx, bool& list)
{
    size_t n = 0;
    lua_Integer top = 0;
    list = true;
    lua_pushnil(s);
    while (lua_next(s, idx) != 0)
    {
        ++n;
        if (list && lua_isinteger(s, -2) && lua_tointeger(s, -2) > 0) { if (lua_tointeger(s, -2) > top) top = lua_tointeger(s, -2); }
        else list = false;
        lua_pop(s, 1);
    }
    list = list && size_t(top) == n;
    return n;
}

/// The tables that are open now, from the inside out.
struct Open
{
    const void* table;
    const Open* outside;
};

inline void Encode(lua_State* s, int idx, Bytes& o, FunctionBridge* functions, int depth = 0, const Open* outside = nullptr)
{
    idx = lua_absindex(s, idx);
    if (depth > kMaxDepth) luaL_error(s, "a table is nested too deep");
    if (o.size() > kMaxBytes) luaL_error(s, "too much data in one message");
    luaL_checkstack(s, 6, "nested tables");
    switch (lua_type(s, idx))
    {
        case LUA_TBOOLEAN: o.push_back(lua_toboolean(s, idx) ? 0xC3 : 0xC2); return;
        case LUA_TNUMBER:
            if (lua_isinteger(s, idx)) PutInt(o, lua_tointeger(s, idx));
            else { double d = lua_tonumber(s, idx); uint64_t u; std::memcpy(&u, &d, 8); o.push_back(0xCB); PutBE(o, u, 8); }
            return;
        case LUA_TSTRING: { size_t n = 0; const char* p = lua_tolstring(s, idx, &n); PutString(o, p, n); return; }
        case LUA_TVECTOR:
        {
            lua_Float4 f{};
            const int kind = lua_tovector(s, idx, V_NOTABLE, &f);
            const bool two = kind == LUA_VVECTOR2, three = kind == LUA_VVECTOR3;
            if (two) { o.push_back(0xD7); o.push_back(kExtVec2); }
            else if (three) { o.push_back(0xC7); o.push_back(12); o.push_back(kExtVec3); }
            else { o.push_back(0xD8); o.push_back(kind == LUA_VQUAT ? kExtQuat : kExtVec4); }
            PutFloat(o, f.x); PutFloat(o, f.y);
            if (!two) PutFloat(o, f.z);
            if (!two && !three) PutFloat(o, f.w);
            return;
        }
        case LUA_TTABLE:
        {
            // The classes written in Lua are their own __index. What is already open is not sent again: there it arrives as nil.
            const Open here{ lua_topointer(s, idx), outside };
            for (const Open* above = outside; above; above = above->outside)
                if (above->table == here.table) { o.push_back(0xC0); return; }
            bool list = false;
            const size_t n = CountEntries(s, idx, list);
            if (list)
            {
                PutArrayHeader(o, n);
                for (size_t i = 1; i <= n; ++i) { lua_rawgeti(s, idx, lua_Integer(i)); Encode(s, -1, o, functions, depth + 1, &here); lua_pop(s, 1); }
                return;
            }
            if (n <= 15) o.push_back(uint8_t(0x80 | n));
            else if (n <= 0xFFFF) { o.push_back(0xDE); PutBE(o, n, 2); }
            else { o.push_back(0xDF); PutBE(o, n, 4); }
            lua_pushnil(s);
            while (lua_next(s, idx) != 0) { Encode(s, -2, o, functions, depth + 1, &here); Encode(s, -1, o, functions, depth + 1, &here); lua_pop(s, 1); }
            return;
        }
        case LUA_TFUNCTION:
            if (functions)
            {
                uint32_t instance = 0, ref = 0;
                functions->Name(s, idx, instance, ref);
                o.push_back(0xD7); o.push_back(kExtFunction); PutLE32(o, instance); PutLE32(o, ref);
                return;
            }
            break;
        default: break;
    }
    o.push_back(0xC0);
}

class Decoder
{
public:
    Decoder(const uint8_t* data, size_t size, FunctionBridge* functions) : p_(data), n_(size), functions_(functions) {}

    /// Pushes one value. False when the bytes are not valid; the stack is then left as it is.
    bool Push(lua_State* s, int depth = 0)
    {
        if (at_ >= n_ || depth > kMaxDepth) return false;
        luaL_checkstack(s, 6, "nested tables");
        const uint8_t b = p_[at_++];
        if (b <= 0x7F || b >= 0xE0) { lua_pushinteger(s, int8_t(b)); return true; }
        if ((b & 0xE0) == 0xA0) return Text(s, b & 0x1F);
        if ((b & 0xF0) == 0x90) return List(s, b & 0x0F, depth);
        if ((b & 0xF0) == 0x80) return Map(s, b & 0x0F, depth);
        uint64_t v = 0;
        switch (b)
        {
            case 0xC0: lua_pushnil(s); return true;
            case 0xC2: case 0xC3: lua_pushboolean(s, b == 0xC3); return true;
            case 0xC4: case 0xD9: return BE(1, v) && Text(s, v);
            case 0xC5: case 0xDA: return BE(2, v) && Text(s, v);
            case 0xC6: case 0xDB: return BE(4, v) && Text(s, v);
            case 0xCA: { if (!BE(4, v)) return false; const uint32_t u = uint32_t(v); float f; std::memcpy(&f, &u, 4); lua_pushnumber(s, f); return true; }
            case 0xCB: { if (!BE(8, v)) return false; double d; std::memcpy(&d, &v, 8); lua_pushnumber(s, d); return true; }
            case 0xCC: return Integer(s, 1, false);
            case 0xCD: return Integer(s, 2, false);
            case 0xCE: return Integer(s, 4, false);
            case 0xCF: return Integer(s, 8, false);
            case 0xD0: return Integer(s, 1, true);
            case 0xD1: return Integer(s, 2, true);
            case 0xD2: return Integer(s, 4, true);
            case 0xD3: return Integer(s, 8, true);
            case 0xDC: return BE(2, v) && List(s, v, depth);
            case 0xDD: return BE(4, v) && List(s, v, depth);
            case 0xDE: return BE(2, v) && Map(s, v, depth);
            case 0xDF: return BE(4, v) && Map(s, v, depth);
            case 0xD4: return Extension(s, 1);
            case 0xD5: return Extension(s, 2);
            case 0xD6: return Extension(s, 4);
            case 0xD7: return Extension(s, 8);
            case 0xD8: return Extension(s, 16);
            case 0xC7: return BE(1, v) && Extension(s, v);
            case 0xC8: return BE(2, v) && Extension(s, v);
            case 0xC9: return BE(4, v) && Extension(s, v);
            default: return false;
        }
    }

    /// Number of elements of the array that starts here, or -1.
    int64_t ArrayHeader()
    {
        if (at_ >= n_) return -1;
        const uint8_t b = p_[at_++];
        uint64_t v = 0;
        if ((b & 0xF0) == 0x90) v = b & 0x0F;
        else if (b == 0xDC) { if (!BE(2, v)) return -1; }
        else if (b == 0xDD) { if (!BE(4, v)) return -1; }
        else return -1;
        return v <= n_ - at_ ? int64_t(v) : -1;
    }

private:
    bool BE(int bytes, uint64_t& v)
    {
        if (n_ - at_ < size_t(bytes)) return false;
        v = 0;
        for (int i = 0; i < bytes; ++i) v = (v << 8) | p_[at_++];
        return true;
    }
    bool Integer(lua_State* s, int bytes, bool negative)
    {
        uint64_t v = 0;
        if (!BE(bytes, v)) return false;
        const int unused = 64 - 8 * bytes;
        lua_pushinteger(s, negative ? int64_t(v << unused) >> unused : int64_t(v));
        return true;
    }
    bool Text(lua_State* s, uint64_t len)
    {
        if (n_ - at_ < len) return false;
        lua_pushlstring(s, reinterpret_cast<const char*>(p_ + at_), size_t(len));
        at_ += size_t(len);
        return true;
    }
    bool List(lua_State* s, uint64_t count, int depth)
    {
        if (n_ - at_ < count) return false;  // each element takes at least one byte
        lua_createtable(s, int(count), 0);
        for (uint64_t i = 1; i <= count; ++i)
        {
            if (!Push(s, depth + 1)) return false;
            lua_rawseti(s, -2, lua_Integer(i));
        }
        return true;
    }
    bool Map(lua_State* s, uint64_t count, int depth)
    {
        if ((n_ - at_) / 2 < count) return false;
        lua_createtable(s, 0, int(count));
        for (uint64_t i = 0; i < count; ++i)
        {
            if (!Push(s, depth + 1) || !Push(s, depth + 1)) return false;
            const bool badKey = lua_isnil(s, -2) || (lua_type(s, -2) == LUA_TNUMBER && lua_tonumber(s, -2) != lua_tonumber(s, -2));
            if (badKey) lua_pop(s, 2);
            else lua_rawset(s, -3);
        }
        return true;
    }
    float Float(size_t at) const
    {
        uint32_t u = 0;
        for (int i = 3; i >= 0; --i) u = (u << 8) | p_[at + size_t(i)];
        float f; std::memcpy(&f, &u, 4); return f;
    }
    uint32_t U32(size_t at) const
    {
        uint32_t u = 0;
        for (int i = 3; i >= 0; --i) u = (u << 8) | p_[at + size_t(i)];
        return u;
    }
    bool Extension(lua_State* s, uint64_t len)
    {
        if (n_ - at_ < len + 1) return false;
        const uint8_t type = p_[at_];
        const size_t body = at_ + 1;
        at_ = body + size_t(len);
        lua_Float4 f{};
        if (type == kExtVec2 && len == 8) { f.x = Float(body); f.y = Float(body + 4); lua_pushvector(s, f, LUA_VVECTOR2); }
        else if (type == kExtVec3 && len == 12) { f.x = Float(body); f.y = Float(body + 4); f.z = Float(body + 8); lua_pushvector(s, f, LUA_VVECTOR3); }
        else if ((type == kExtVec4 || type == kExtQuat) && len == 16)
        {
            f.x = Float(body); f.y = Float(body + 4); f.z = Float(body + 8); f.w = Float(body + 12);
            lua_pushvector(s, f, type == kExtQuat ? LUA_VQUAT : LUA_VVECTOR4);
        }
        else if (type == kExtFunction && len == 8 && functions_) functions_->Push(s, U32(body), U32(body + 4));
        else lua_pushnil(s);
        return true;
    }

    const uint8_t* p_;
    size_t n_;
    size_t at_ = 0;
    FunctionBridge* functions_;
};

// ---------------------------------------------------------------- JSON

inline void JsonText(Bytes& o, const char* p, size_t n)
{
    static const char hex[] = "0123456789abcdef";
    o.push_back('"');
    for (size_t i = 0; i < n; ++i)
    {
        const uint8_t c = uint8_t(p[i]);
        if (c == '"' || c == '\\') { o.push_back('\\'); o.push_back(c); }
        else if (c == '\n') { o.push_back('\\'); o.push_back('n'); }
        else if (c == '\r') { o.push_back('\\'); o.push_back('r'); }
        else if (c == '\t') { o.push_back('\\'); o.push_back('t'); }
        else if (c < 0x20) { const char* u = "\\u00"; o.insert(o.end(), u, u + 4); o.push_back(hex[c >> 4]); o.push_back(hex[c & 15]); }
        else o.push_back(c);
    }
    o.push_back('"');
}
inline void JsonNumber(Bytes& o, double d)
{
    char t[40];
    if (!std::isfinite(d)) { std::memcpy(t, "null", 5); }
    else { std::snprintf(t, sizeof(t), "%.15g", d); if (std::strtod(t, nullptr) != d) std::snprintf(t, sizeof(t), "%.17g", d); }
    o.insert(o.end(), t, t + std::strlen(t));
}

inline void JsonEncode(lua_State* s, int idx, Bytes& o, bool indent, int depth = 0)
{
    idx = lua_absindex(s, idx);
    if (depth > kMaxDepth) luaL_error(s, "a table is nested too deep, or contains itself");
    if (o.size() > kMaxBytes) luaL_error(s, "too much data for one JSON text");
    luaL_checkstack(s, 6, "nested tables");
    auto text = [&](const char* t) { o.insert(o.end(), t, t + std::strlen(t)); };
    auto line = [&](int level) { if (indent) { o.push_back('\n'); o.insert(o.end(), size_t(level) * 2, uint8_t(' ')); } };
    switch (lua_type(s, idx))
    {
        case LUA_TBOOLEAN: text(lua_toboolean(s, idx) ? "true" : "false"); return;
        case LUA_TNUMBER:
            if (lua_isinteger(s, idx)) { char t[24]; std::snprintf(t, sizeof(t), "%lld", (long long)lua_tointeger(s, idx)); text(t); }
            else JsonNumber(o, lua_tonumber(s, idx));
            return;
        case LUA_TSTRING: { size_t n = 0; const char* p = lua_tolstring(s, idx, &n); JsonText(o, p, n); return; }
        case LUA_TVECTOR:
        {
            lua_Float4 f{};
            const int kind = lua_tovector(s, idx, V_NOTABLE, &f);
            const double v[4] = { double(f.x), double(f.y), double(f.z), double(f.w) };
            const int count = kind == LUA_VVECTOR2 ? 2 : kind == LUA_VVECTOR3 ? 3 : 4;
            for (int i = 0; i < count; ++i) { text(i ? "," : "{"); o.push_back('"'); o.push_back("xyzw"[i]); text("\":"); JsonNumber(o, v[i]); }
            o.push_back('}');
            return;
        }
        case LUA_TTABLE:
        {
            bool list = false;
            const size_t n = CountEntries(s, idx, list);
            o.push_back(list ? '[' : '{');
            if (list)
                for (size_t i = 1; i <= n; ++i)
                {
                    if (i > 1) o.push_back(',');
                    line(depth + 1);
                    lua_rawgeti(s, idx, lua_Integer(i)); JsonEncode(s, -1, o, indent, depth + 1); lua_pop(s, 1);
                }
            else
            {
                bool first = true;
                lua_pushnil(s);
                while (lua_next(s, idx) != 0)
                {
                    if (!first) o.push_back(',');
                    first = false;
                    line(depth + 1);
                    lua_pushvalue(s, -2);  // the key itself must not turn into text: lua_next would lose its place
                    size_t len = 0; const char* k = luaL_tolstring(s, -1, &len);
                    JsonText(o, k, len);
                    lua_pop(s, 2);
                    text(indent ? ": " : ":");
                    JsonEncode(s, -1, o, indent, depth + 1);
                    lua_pop(s, 1);
                }
            }
            if (n) line(depth);
            o.push_back(list ? ']' : '}');
            return;
        }
        default: text("null"); return;
    }
}

class JsonReader
{
public:
    JsonReader(const char* p, size_t n, Bytes& scratch) : p_(p), end_(p + n), scratch_(scratch) {}

    bool Read(lua_State* s) { if (!Value(s, 0)) return false; Space(); return p_ == end_; }

private:
    void Space() { while (p_ < end_ && (*p_ == ' ' || *p_ == '\t' || *p_ == '\n' || *p_ == '\r')) ++p_; }
    bool Word(const char* w) { const size_t n = std::strlen(w); if (size_t(end_ - p_) < n || std::memcmp(p_, w, n) != 0) return false; p_ += n; return true; }

    bool Value(lua_State* s, int depth)
    {
        if (depth > kMaxDepth * 2) return false;
        luaL_checkstack(s, 6, "nested JSON");
        Space();
        if (p_ >= end_) return false;
        switch (*p_)
        {
            case '{': return Object(s, depth);
            case '[': return Array(s, depth);
            case '"': return Text(s);
            case 't': if (!Word("true")) return false; lua_pushboolean(s, 1); return true;
            case 'f': if (!Word("false")) return false; lua_pushboolean(s, 0); return true;
            case 'n': if (!Word("null")) return false; lua_pushnil(s); return true;
            default: return Number(s);
        }
    }
    bool Number(lua_State* s)
    {
        char t[64]; size_t n = 0; bool whole = true;
        while (p_ < end_ && n + 1 < sizeof(t) && (std::strchr("+-.eE", *p_) ? *p_ != 0 : (*p_ >= '0' && *p_ <= '9')))
        {
            if (*p_ == '.' || *p_ == 'e' || *p_ == 'E') whole = false;
            t[n++] = *p_++;
        }
        t[n] = 0;
        if (n == 0 || (n == 1 && t[0] == '-')) return false;
        char* rest = nullptr;
        if (whole && n < 19) lua_pushinteger(s, std::strtoll(t, &rest, 10));
        else lua_pushnumber(s, std::strtod(t, &rest));
        return rest && *rest == 0;
    }
    int Hex4()
    {
        if (end_ - p_ < 4) return -1;
        int v = 0;
        for (int i = 0; i < 4; ++i)
        {
            const char c = *p_++;
            const int d = c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'f' ? c - 'a' + 10 : c >= 'A' && c <= 'F' ? c - 'A' + 10 : -1;
            if (d < 0) return -1;
            v = v * 16 + d;
        }
        return v;
    }
    void Utf8(uint32_t c)
    {
        if (c < 0x80) scratch_.push_back(uint8_t(c));
        else if (c < 0x800) { scratch_.push_back(uint8_t(0xC0 | c >> 6)); scratch_.push_back(uint8_t(0x80 | (c & 63))); }
        else if (c < 0x10000) { scratch_.push_back(uint8_t(0xE0 | c >> 12)); scratch_.push_back(uint8_t(0x80 | (c >> 6 & 63))); scratch_.push_back(uint8_t(0x80 | (c & 63))); }
        else { scratch_.push_back(uint8_t(0xF0 | c >> 18)); scratch_.push_back(uint8_t(0x80 | (c >> 12 & 63))); scratch_.push_back(uint8_t(0x80 | (c >> 6 & 63))); scratch_.push_back(uint8_t(0x80 | (c & 63))); }
    }
    bool Text(lua_State* s)
    {
        scratch_.clear();
        for (++p_; p_ < end_ && *p_ != '"';)
        {
            char c = *p_++;
            if (c != '\\') { scratch_.push_back(uint8_t(c)); continue; }
            if (p_ >= end_) return false;
            c = *p_++;
            switch (c)
            {
                case 'n': scratch_.push_back('\n'); break;
                case 't': scratch_.push_back('\t'); break;
                case 'r': scratch_.push_back('\r'); break;
                case 'b': scratch_.push_back('\b'); break;
                case 'f': scratch_.push_back('\f'); break;
                case '"': case '\\': case '/': scratch_.push_back(uint8_t(c)); break;
                case 'u':
                {
                    int v = Hex4();
                    if (v < 0) return false;
                    if (v >= 0xD800 && v < 0xDC00 && end_ - p_ >= 6 && p_[0] == '\\' && p_[1] == 'u')
                    {
                        p_ += 2;
                        const int low = Hex4();
                        if (low < 0xDC00 || low > 0xDFFF) return false;
                        Utf8(0x10000u + (uint32_t(v - 0xD800) << 10) + uint32_t(low - 0xDC00));
                    }
                    else Utf8(uint32_t(v));
                    break;
                }
                default: return false;
            }
        }
        if (p_ >= end_) return false;
        ++p_;
        lua_pushlstring(s, reinterpret_cast<const char*>(scratch_.data()), scratch_.size());
        return true;
    }
    bool Array(lua_State* s, int depth)
    {
        lua_newtable(s);
        ++p_; Space();
        if (p_ < end_ && *p_ == ']') { ++p_; return true; }
        for (lua_Integer i = 1;; ++i)
        {
            if (!Value(s, depth + 1)) return false;
            lua_rawseti(s, -2, i);
            Space();
            if (p_ >= end_) return false;
            const char c = *p_++;
            if (c == ']') return true;
            if (c != ',') return false;
        }
    }
    bool Object(lua_State* s, int depth)
    {
        lua_newtable(s);
        ++p_; Space();
        if (p_ < end_ && *p_ == '}') { ++p_; return true; }
        for (;;)
        {
            Space();
            if (p_ >= end_ || *p_ != '"' || !Text(s)) return false;
            Space();
            if (p_ >= end_ || *p_++ != ':' || !Value(s, depth + 1)) return false;
            lua_rawset(s, -3);
            Space();
            if (p_ >= end_) return false;
            const char c = *p_++;
            if (c == '}') return true;
            if (c != ',') return false;
        }
    }

    const char* p_;
    const char* end_;
    Bytes& scratch_;
};
} // namespace scarlett::values
