#include "scarlett_script_abi.h"
#include "scarlett_msgpack.h"
#include <cassert>
#include <cstdio>
#include <cstring>
#include <string>
#include <vector>

static std::vector<std::string> g_logs;
static void OnLog(void*, int32_t, const char* msg) { g_logs.emplace_back(msg ? msg : ""); }

int main()
{
    std::printf("Version: %s\n", scarlett_script_version());

    ScarlettHostCallbacks cbs{};
    cbs.on_log = OnLog;
    ScarlettVmLimits lim{ 16ULL * 1024ULL * 1024ULL, 30, 500000, 1 };

    // 1. CfxLua 5.4 grit-power test: vector3, backtick JOAAT, CreateThread/Wait, exports + MessagePack
    void* luaVm = scarlett_vm_create(SCARLETT_ENGINE_CFXLUA, "test-lua", &lim, &cbs, nullptr);
    assert(luaVm != nullptr);
    char err[512]{};
    const char* luaCode = R"lua(
        assert(os == nil and io == nil, "sandbox failed")
        local h = `adder`
        assert(h == GetHashKey("adder"), "joaat mismatch")
        local done = false
        CreateThread(function()
            Wait(20)
            done = true
        end)
        exports("EchoVec", function(v) return v + vector3(1, 2, 3), done end)
    )lua";
    int rc = scarlett_vm_eval(luaVm, "init.lua", luaCode, uint32_t(std::strlen(luaCode)), err, sizeof(err));
    if (rc != 0) { std::printf("Lua eval err: %s\n", err); return 1; }
    assert(scarlett_vm_tick(luaVm, 1000, err, sizeof(err)) == 0);
    assert(scarlett_vm_tick(luaVm, 1025, err, sizeof(err)) == 0);

    scarlett::msgpack::MpValue argArr;
    argArr.kind = scarlett::msgpack::MpKind::Array;
    argArr.arr.push_back(scarlett::msgpack::MpValue::MakeVec(scarlett::msgpack::MpKind::Vec3, 10, 20, 30));
    std::vector<uint8_t> argsMp;
    scarlett::msgpack::EncodeValue(argArr, argsMp);
    uint8_t outMp[1024]{}; uint32_t outLen = sizeof(outMp);
    rc = scarlett_vm_call_export(luaVm, "EchoVec", argsMp.data(), uint32_t(argsMp.size()), outMp, &outLen, err, sizeof(err));
    assert(rc == 0 && outLen > 0);
    size_t pos = 0; scarlett::msgpack::MpValue ret;
    assert(scarlett::msgpack::DecodeValue(outMp, outLen, pos, ret));
    assert(ret.kind == scarlett::msgpack::MpKind::Array && ret.arr.size() == 2);
    assert(ret.arr[0].kind == scarlett::msgpack::MpKind::Vec3 && int(ret.arr[0].f[0]) == 11 && int(ret.arr[1].b) == 1);

    // Watchdog trip test on infinite loop
    const char* infLua = "while true do end";
    rc = scarlett_vm_eval(luaVm, "inf.lua", infLua, uint32_t(std::strlen(infLua)), err, sizeof(err));
    assert(rc != 0);
    ScarlettVmStats lStats{};
    scarlett_vm_get_stats(luaVm, &lStats);
    assert(lStats.watchdog_trips >= 1);
    scarlett_vm_destroy(luaVm);

    // 2. QuickJS-ng test: sandbox, Wait/setTimeout, vector3 export, infinite loop watchdog
    void* jsVm = scarlett_vm_create(SCARLETT_ENGINE_QUICKJS, "test-js", &lim, &cbs, nullptr);
    assert(jsVm != nullptr);
    const char* jsCode = R"js(
        let step = 0;
        setTimeout(() => { step = 42; }, 15);
        exports("AddVec", (v) => vector3(v.x + 2, v.y + 4, v.z + 6));
    )js";
    rc = scarlett_vm_eval(jsVm, "init.js", jsCode, uint32_t(std::strlen(jsCode)), err, sizeof(err));
    if (rc != 0) { std::printf("JS eval err: %s\n", err); return 2; }
    assert(scarlett_vm_tick(jsVm, 1000, err, sizeof(err)) == 0);
    assert(scarlett_vm_tick(jsVm, 1020, err, sizeof(err)) == 0);
    outLen = sizeof(outMp);
    rc = scarlett_vm_call_export(jsVm, "AddVec", argsMp.data(), uint32_t(argsMp.size()), outMp, &outLen, err, sizeof(err));
    assert(rc == 0 && outLen > 0);
    pos = 0;
    assert(scarlett::msgpack::DecodeValue(outMp, outLen, pos, ret));
    assert(ret.kind == scarlett::msgpack::MpKind::Vec3 && int(ret.f[0]) == 12 && int(ret.f[2]) == 36);

    const char* infJs = "for(;;) {}";
    rc = scarlett_vm_eval(jsVm, "inf.js", infJs, uint32_t(std::strlen(infJs)), err, sizeof(err));
    assert(rc != 0);
    ScarlettVmStats jStats{};
    scarlett_vm_get_stats(jsVm, &jStats);
    assert(jStats.watchdog_trips >= 1);
    scarlett_vm_destroy(jsVm);

    std::printf("SCARLETT_SCRIPT SELF-CHECK OK (Lua watchdog=%u mem=%lluB, JS watchdog=%u mem=%lluB)\n",
        lStats.watchdog_trips, (unsigned long long)lStats.peak_memory_bytes,
        jStats.watchdog_trips, (unsigned long long)jStats.peak_memory_bytes);
    return 0;
}
