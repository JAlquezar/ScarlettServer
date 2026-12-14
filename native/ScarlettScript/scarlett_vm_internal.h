#pragma once
#include "scarlett_script_abi.h"
#include <chrono>
#include <cctype>
#include <string>

struct ScarlettVmBase
{
    int32_t engine_kind = 0;
    std::string resource_name;
    ScarlettVmLimits limits{};
    ScarlettHostCallbacks cbs{};
    void* user_data = nullptr;
    ScarlettVmStats stats{};

    virtual ~ScarlettVmBase() = default;
    virtual int32_t Eval(const char* chunk, const char* code, uint32_t len, char* err, uint32_t err_cap) = 0;
    virtual int32_t Tick(uint64_t now_ms, char* err, uint32_t err_cap) = 0;
    virtual int32_t DispatchEvent(const char* name, const char* src, const uint8_t* mp, uint32_t len, char* err, uint32_t err_cap) = 0;
    virtual int32_t CallExport(const char* fn, const uint8_t* args, uint32_t args_len, uint8_t* out, uint32_t* out_len, char* err, uint32_t err_cap) = 0;
};

inline uint32_t ScarlettJoaat(const char* s)
{
    if (!s) return 0;
    uint32_t hash = 0;
    for (; *s; ++s)
    {
        uint8_t c = static_cast<uint8_t>(std::tolower(static_cast<unsigned char>(*s)));
        hash += c;
        hash += (hash << 10);
        hash ^= (hash >> 6);
    }
    hash += (hash << 3);
    hash ^= (hash >> 11);
    hash += (hash << 15);
    return hash;
}

inline uint64_t ScarlettSteadyUs()
{
    using namespace std::chrono;
    return static_cast<uint64_t>(duration_cast<microseconds>(steady_clock::now().time_since_epoch()).count());
}

inline void WriteErr(char* buf, uint32_t cap, const char* msg)
{
    if (!buf || cap == 0) return;
    if (!msg) { buf[0] = '\0'; return; }
    size_t i = 0;
    for (; i + 1 < cap && msg[i]; ++i) buf[i] = msg[i];
    buf[i] = '\0';
}

ScarlettVmBase* CreateCfxLuaVm(const char* resource_name, const ScarlettVmLimits& limits, const ScarlettHostCallbacks& cbs, void* user_data);
ScarlettVmBase* CreateQuickJsVm(const char* resource_name, const ScarlettVmLimits& limits, const ScarlettHostCallbacks& cbs, void* user_data);
