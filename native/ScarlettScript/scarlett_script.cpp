#define SCARLETT_SCRIPT_EXPORTS
#include "scarlett_vm_internal.h"
#include <exception>

extern "C" {

SCARLETT_SCRIPT_API const char* scarlett_script_version(void)
{
    return "scarlett_script/1.0 (CfxLua-5.4 + QuickJS-ng)";
}

SCARLETT_SCRIPT_API void* scarlett_vm_create(
    int32_t engine_kind,
    const char* resource_name,
    const ScarlettVmLimits* limits,
    const ScarlettHostCallbacks* cbs,
    void* user_data)
{
    try
    {
        ScarlettVmLimits lim{};
        if (limits) lim = *limits;
        else { lim.max_memory_bytes = 32ULL * 1024ULL * 1024ULL; lim.max_tick_ms = 25; lim.max_instructions_per_tick = 500000; lim.sandbox_strict = 1; }
        ScarlettHostCallbacks cb{};
        if (cbs) cb = *cbs;

        if (engine_kind == SCARLETT_ENGINE_CFXLUA)
            return CreateCfxLuaVm(resource_name, lim, cb, user_data);
        if (engine_kind == SCARLETT_ENGINE_QUICKJS)
            return CreateQuickJsVm(resource_name, lim, cb, user_data);
        return nullptr;
    }
    catch (...) { return nullptr; }
}

SCARLETT_SCRIPT_API void scarlett_vm_destroy(void* vm)
{
    try { delete static_cast<ScarlettVmBase*>(vm); } catch (...) {}
}

SCARLETT_SCRIPT_API int32_t scarlett_vm_eval(
    void* vm, const char* chunk_name, const char* code, uint32_t code_len, char* err_buf, uint32_t err_cap)
{
    if (!vm) { WriteErr(err_buf, err_cap, "Null VM"); return -1; }
    try { return static_cast<ScarlettVmBase*>(vm)->Eval(chunk_name, code, code_len, err_buf, err_cap); }
    catch (const std::exception& ex) { WriteErr(err_buf, err_cap, ex.what()); return -99; }
    catch (...) { WriteErr(err_buf, err_cap, "Unhandled C++ exception"); return -99; }
}

SCARLETT_SCRIPT_API int32_t scarlett_vm_tick(void* vm, uint64_t now_ms, char* err_buf, uint32_t err_cap)
{
    if (!vm) { WriteErr(err_buf, err_cap, "Null VM"); return -1; }
    try { return static_cast<ScarlettVmBase*>(vm)->Tick(now_ms, err_buf, err_cap); }
    catch (const std::exception& ex) { WriteErr(err_buf, err_cap, ex.what()); return -99; }
    catch (...) { WriteErr(err_buf, err_cap, "Unhandled C++ exception"); return -99; }
}

SCARLETT_SCRIPT_API int32_t scarlett_vm_dispatch_event(
    void* vm, const char* event_name, const char* source_id, const uint8_t* mp, uint32_t mp_len, char* err_buf, uint32_t err_cap)
{
    if (!vm) { WriteErr(err_buf, err_cap, "Null VM"); return -1; }
    try { return static_cast<ScarlettVmBase*>(vm)->DispatchEvent(event_name, source_id, mp, mp_len, err_buf, err_cap); }
    catch (const std::exception& ex) { WriteErr(err_buf, err_cap, ex.what()); return -99; }
    catch (...) { WriteErr(err_buf, err_cap, "Unhandled C++ exception"); return -99; }
}

SCARLETT_SCRIPT_API int32_t scarlett_vm_call_export(
    void* vm, const char* fn_name, const uint8_t* args_mp, uint32_t args_len, uint8_t* out_mp, uint32_t* out_len, char* err_buf, uint32_t err_cap)
{
    if (!vm) { WriteErr(err_buf, err_cap, "Null VM"); return -1; }
    try { return static_cast<ScarlettVmBase*>(vm)->CallExport(fn_name, args_mp, args_len, out_mp, out_len, err_buf, err_cap); }
    catch (const std::exception& ex) { WriteErr(err_buf, err_cap, ex.what()); return -99; }
    catch (...) { WriteErr(err_buf, err_cap, "Unhandled C++ exception"); return -99; }
}

SCARLETT_SCRIPT_API int32_t scarlett_vm_get_stats(void* vm, ScarlettVmStats* out_stats)
{
    if (!vm || !out_stats) return -1;
    *out_stats = static_cast<ScarlettVmBase*>(vm)->stats;
    return 0;
}

} // extern "C"
