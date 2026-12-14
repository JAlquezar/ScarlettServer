#pragma once
#include <cstdint>
#include <cstring>
#include <string>
#include <utility>
#include <vector>

namespace scarlett::msgpack
{
enum class MpKind : uint8_t
{
    Nil, Bool, Int, UInt, Float, Str, Bin, Array, Map, Vec2, Vec3, Vec4, Quat
};

struct MpValue
{
    MpKind kind = MpKind::Nil;
    bool b = false;
    int64_t i = 0;
    uint64_t u = 0;
    double d = 0.0;
    float f[4] = { 0, 0, 0, 0 };
    std::string s;
    std::vector<uint8_t> bin;
    std::vector<MpValue> arr;
    std::vector<std::pair<MpValue, MpValue>> map;

    static MpValue MakeNil() { return MpValue{}; }
    static MpValue MakeBool(bool v) { MpValue m; m.kind = MpKind::Bool; m.b = v; return m; }
    static MpValue MakeInt(int64_t v) { MpValue m; m.kind = MpKind::Int; m.i = v; return m; }
    static MpValue MakeDouble(double v) { MpValue m; m.kind = MpKind::Float; m.d = v; return m; }
    static MpValue MakeStr(std::string v) { MpValue m; m.kind = MpKind::Str; m.s = std::move(v); return m; }
    static MpValue MakeVec(MpKind k, float x, float y, float z = 0, float w = 0)
    {
        MpValue m; m.kind = k; m.f[0] = x; m.f[1] = y; m.f[2] = z; m.f[3] = w; return m;
    }
};

inline void PushBE16(std::vector<uint8_t>& o, uint16_t v) { o.push_back(uint8_t(v >> 8)); o.push_back(uint8_t(v)); }
inline void PushBE32(std::vector<uint8_t>& o, uint32_t v) { PushBE16(o, uint16_t(v >> 16)); PushBE16(o, uint16_t(v)); }
inline void PushBE64(std::vector<uint8_t>& o, uint64_t v) { PushBE32(o, uint32_t(v >> 32)); PushBE32(o, uint32_t(v)); }
inline void PushLE32F(std::vector<uint8_t>& o, float fv)
{
    uint32_t u = 0;
    std::memcpy(&u, &fv, 4);
    o.push_back(uint8_t(u & 0xFF)); o.push_back(uint8_t((u >> 8) & 0xFF));
    o.push_back(uint8_t((u >> 16) & 0xFF)); o.push_back(uint8_t((u >> 24) & 0xFF));
}
inline float ReadLE32F(const uint8_t* p)
{
    uint32_t u = uint32_t(p[0]) | (uint32_t(p[1]) << 8) | (uint32_t(p[2]) << 16) | (uint32_t(p[3]) << 24);
    float fv = 0; std::memcpy(&fv, &u, 4); return fv;
}

inline void EncodeValue(const MpValue& v, std::vector<uint8_t>& o, int depth = 0)
{
    if (depth > 16) { o.push_back(0xC0); return; }
    switch (v.kind)
    {
        case MpKind::Nil: o.push_back(0xC0); break;
        case MpKind::Bool: o.push_back(v.b ? 0xC3 : 0xC2); break;
        case MpKind::Int:
            if (v.i >= 0 && v.i <= 127) o.push_back(uint8_t(v.i));
            else if (v.i < 0 && v.i >= -32) o.push_back(uint8_t(int8_t(v.i)));
            else if (v.i >= -128 && v.i <= 127) { o.push_back(0xD0); o.push_back(uint8_t(int8_t(v.i))); }
            else if (v.i >= -32768 && v.i <= 32767) { o.push_back(0xD1); PushBE16(o, uint16_t(int16_t(v.i))); }
            else if (v.i >= INT32_MIN && v.i <= INT32_MAX) { o.push_back(0xD2); PushBE32(o, uint32_t(int32_t(v.i))); }
            else { o.push_back(0xD3); PushBE64(o, uint64_t(v.i)); }
            break;
        case MpKind::UInt: o.push_back(0xCF); PushBE64(o, v.u); break;
        case MpKind::Float:
        {
            uint64_t u = 0; std::memcpy(&u, &v.d, 8);
            o.push_back(0xCB); PushBE64(o, u); break;
        }
        case MpKind::Str:
        {
            size_t n = v.s.size();
            if (n <= 31) o.push_back(uint8_t(0xA0 | n));
            else if (n <= 0xFF) { o.push_back(0xD9); o.push_back(uint8_t(n)); }
            else if (n <= 0xFFFF) { o.push_back(0xDA); PushBE16(o, uint16_t(n)); }
            else { o.push_back(0xDB); PushBE32(o, uint32_t(n)); }
            o.insert(o.end(), v.s.begin(), v.s.end());
            break;
        }
        case MpKind::Bin:
            if (v.bin.size() <= 0xFF) { o.push_back(0xC4); o.push_back(uint8_t(v.bin.size())); }
            else { o.push_back(0xC5); PushBE16(o, uint16_t(v.bin.size())); }
            o.insert(o.end(), v.bin.begin(), v.bin.end());
            break;
        case MpKind::Array:
            if (v.arr.size() <= 15) o.push_back(uint8_t(0x90 | v.arr.size()));
            else if (v.arr.size() <= 0xFFFF) { o.push_back(0xDC); PushBE16(o, uint16_t(v.arr.size())); }
            else { o.push_back(0xDD); PushBE32(o, uint32_t(v.arr.size())); }
            for (const auto& item : v.arr) EncodeValue(item, o, depth + 1);
            break;
        case MpKind::Map:
            if (v.map.size() <= 15) o.push_back(uint8_t(0x80 | v.map.size()));
            else if (v.map.size() <= 0xFFFF) { o.push_back(0xDE); PushBE16(o, uint16_t(v.map.size())); }
            else { o.push_back(0xDF); PushBE32(o, uint32_t(v.map.size())); }
            for (const auto& kv : v.map) { EncodeValue(kv.first, o, depth + 1); EncodeValue(kv.second, o, depth + 1); }
            break;
        case MpKind::Vec2:
            o.push_back(0xD7); o.push_back(10); PushLE32F(o, v.f[0]); PushLE32F(o, v.f[1]); break;
        case MpKind::Vec3:
            o.push_back(0xC7); o.push_back(12); o.push_back(11);
            PushLE32F(o, v.f[0]); PushLE32F(o, v.f[1]); PushLE32F(o, v.f[2]); break;
        case MpKind::Vec4:
            o.push_back(0xD8); o.push_back(12);
            PushLE32F(o, v.f[0]); PushLE32F(o, v.f[1]); PushLE32F(o, v.f[2]); PushLE32F(o, v.f[3]); break;
        case MpKind::Quat:
            o.push_back(0xD8); o.push_back(13);
            PushLE32F(o, v.f[0]); PushLE32F(o, v.f[1]); PushLE32F(o, v.f[2]); PushLE32F(o, v.f[3]); break;
    }
}

inline bool DecodeValue(const uint8_t* p, size_t len, size_t& pos, MpValue& out, int depth = 0)
{
    if (pos >= len || depth > 16) return false;
    uint8_t b = p[pos++];
    auto need = [&](size_t n) { return pos + n <= len; };
    auto be16 = [&]() { uint16_t r = (uint16_t(p[pos]) << 8) | p[pos + 1]; pos += 2; return r; };
    auto be32 = [&]() { uint32_t r = (uint32_t(p[pos]) << 24) | (uint32_t(p[pos + 1]) << 16) | (uint32_t(p[pos + 2]) << 8) | p[pos + 3]; pos += 4; return r; };
    auto be64 = [&]() { uint64_t hi = be32(); uint64_t lo = be32(); return (hi << 32) | lo; };

    if (b <= 0x7F) { out = MpValue::MakeInt(b); return true; }
    if (b >= 0xE0) { out = MpValue::MakeInt(int8_t(b)); return true; }
    if ((b & 0xE0) == 0xA0) { size_t n = b & 0x1F; if (!need(n)) return false; out = MpValue::MakeStr(std::string((const char*)(p + pos), n)); pos += n; return true; }
    if ((b & 0xF0) == 0x90) { size_t n = b & 0x0F; out.kind = MpKind::Array; out.arr.resize(n); for (size_t i = 0; i < n; ++i) if (!DecodeValue(p, len, pos, out.arr[i], depth + 1)) return false; return true; }
    if ((b & 0xF0) == 0x80) { size_t n = b & 0x0F; out.kind = MpKind::Map; out.map.resize(n); for (size_t i = 0; i < n; ++i) if (!DecodeValue(p, len, pos, out.map[i].first, depth + 1) || !DecodeValue(p, len, pos, out.map[i].second, depth + 1)) return false; return true; }

    switch (b)
    {
        case 0xC0: out = MpValue::MakeNil(); return true;
        case 0xC2: out = MpValue::MakeBool(false); return true;
        case 0xC3: out = MpValue::MakeBool(true); return true;
        case 0xCA: { if (!need(4)) return false; uint32_t u = be32(); float fv = 0; std::memcpy(&fv, &u, 4); out = MpValue::MakeDouble(fv); return true; }
        case 0xCB: { if (!need(8)) return false; uint64_t u = be64(); double dv = 0; std::memcpy(&dv, &u, 8); out = MpValue::MakeDouble(dv); return true; }
        case 0xCC: if (!need(1)) return false; out = MpValue::MakeInt(p[pos++]); return true;
        case 0xCD: if (!need(2)) return false; out = MpValue::MakeInt(be16()); return true;
        case 0xCE: if (!need(4)) return false; out = MpValue::MakeInt(int64_t(be32())); return true;
        case 0xCF: if (!need(8)) return false; out.kind = MpKind::UInt; out.u = be64(); return true;
        case 0xD0: if (!need(1)) return false; out = MpValue::MakeInt(int8_t(p[pos++])); return true;
        case 0xD1: if (!need(2)) return false; out = MpValue::MakeInt(int16_t(be16())); return true;
        case 0xD2: if (!need(4)) return false; out = MpValue::MakeInt(int32_t(be32())); return true;
        case 0xD3: if (!need(8)) return false; out = MpValue::MakeInt(int64_t(be64())); return true;
        case 0xD9: case 0xDA: case 0xDB:
        {
            size_t n = 0;
            if (b == 0xD9) { if (!need(1)) return false; n = p[pos++]; }
            else if (b == 0xDA) { if (!need(2)) return false; n = be16(); }
            else { if (!need(4)) return false; n = be32(); }
            if (!need(n)) return false;
            out = MpValue::MakeStr(std::string((const char*)(p + pos), n)); pos += n; return true;
        }
        case 0xDC: case 0xDD:
        {
            size_t n = (b == 0xDC) ? (need(2) ? be16() : size_t(-1)) : (need(4) ? be32() : size_t(-1));
            if (n == size_t(-1) || n > 65536) return false;
            out.kind = MpKind::Array; out.arr.resize(n);
            for (size_t i = 0; i < n; ++i) if (!DecodeValue(p, len, pos, out.arr[i], depth + 1)) return false;
            return true;
        }
        case 0xDE: case 0xDF:
        {
            size_t n = (b == 0xDE) ? (need(2) ? be16() : size_t(-1)) : (need(4) ? be32() : size_t(-1));
            if (n == size_t(-1) || n > 65536) return false;
            out.kind = MpKind::Map; out.map.resize(n);
            for (size_t i = 0; i < n; ++i) if (!DecodeValue(p, len, pos, out.map[i].first, depth + 1) || !DecodeValue(p, len, pos, out.map[i].second, depth + 1)) return false;
            return true;
        }
        case 0xD7:
        {
            if (!need(9)) return false;
            int8_t ext = int8_t(p[pos++]);
            float x = ReadLE32F(p + pos), y = ReadLE32F(p + pos + 4); pos += 8;
            out = (ext == 10) ? MpValue::MakeVec(MpKind::Vec2, x, y) : MpValue::MakeNil(); return true;
        }
        case 0xD8:
        {
            if (!need(17)) return false;
            int8_t ext = int8_t(p[pos++]);
            float x = ReadLE32F(p + pos), y = ReadLE32F(p + pos + 4), z = ReadLE32F(p + pos + 8), w = ReadLE32F(p + pos + 12); pos += 16;
            if (ext == 12) out = MpValue::MakeVec(MpKind::Vec4, x, y, z, w);
            else if (ext == 13) out = MpValue::MakeVec(MpKind::Quat, x, y, z, w);
            else out = MpValue::MakeNil();
            return true;
        }
        case 0xC7:
        {
            if (!need(2)) return false;
            uint8_t n = p[pos++]; int8_t ext = int8_t(p[pos++]);
            if (!need(n)) return false;
            if (ext == 11 && n == 12)
                out = MpValue::MakeVec(MpKind::Vec3, ReadLE32F(p + pos), ReadLE32F(p + pos + 4), ReadLE32F(p + pos + 8));
            else out = MpValue::MakeNil();
            pos += n; return true;
        }
        default: return false;
    }
}
} // namespace scarlett::msgpack
