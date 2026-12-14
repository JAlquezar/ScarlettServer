#include "scarlett_vm_internal.h"
#include "scarlett_msgpack.h"

extern "C" {
#include "lua.h"
#include "lauxlib.h"
#include "lualib.h"
}

#include <cstdlib>
#include <cstring>
#include <unordered_map>
#include <vector>

using scarlett::msgpack::MpKind;
using scarlett::msgpack::MpValue;

namespace
{
struct LuaThreadSlot
{
    lua_State* co = nullptr;
    int ref = LUA_NOREF;
    uint64_t wake_ms = 0;
};

struct CfxLuaVm final : ScarlettVmBase
{
    lua_State* L = nullptr;
    uint64_t current_now_ms = 0;
    uint64_t tick_start_us = 0;
    uint32_t instr_in_call = 0;
    bool watchdog_tripped = false;
    int events_table_ref = LUA_NOREF;
    int exports_table_ref = LUA_NOREF;
    std::vector<LuaThreadSlot> threads;

    ~CfxLuaVm() override
    {
        if (L)
        {
            lua_close(L);
            L = nullptr;
        }
    }

    static void* BoundedAlloc(void* ud, void* ptr, size_t osize, size_t nsize)
    {
        auto* vm = static_cast<CfxLuaVm*>(ud);
        if (nsize == 0)
        {
            if (ptr && vm->stats.memory_used_bytes >= osize)
                vm->stats.memory_used_bytes -= osize;
            std::free(ptr);
            return nullptr;
        }

        size_t old_bytes = ptr ? osize : 0;
        if (nsize > old_bytes)
        {
            uint64_t delta = nsize - old_bytes;
            if (vm->limits.max_memory_bytes > 0 && vm->stats.memory_used_bytes + delta > vm->limits.max_memory_bytes)
                return nullptr;
        }

        void* next = std::realloc(ptr, nsize);
        if (!next) return nullptr;
        if (nsize >= old_bytes)
            vm->stats.memory_used_bytes += (nsize - old_bytes);
        else
            vm->stats.memory_used_bytes -= (old_bytes - nsize);
        if (vm->stats.memory_used_bytes > vm->stats.peak_memory_bytes)
            vm->stats.peak_memory_bytes = vm->stats.memory_used_bytes;
        return next;
    }

    static void WatchdogHook(lua_State* state, lua_Debug*)
    {
        CfxLuaVm* vm = FromLua(state);
        if (!vm) return;
        vm->instr_in_call += 2000;
        bool over_instr = vm->limits.max_instructions_per_tick > 0 && vm->instr_in_call > vm->limits.max_instructions_per_tick;
        bool over_time = false;
        if (vm->limits.max_tick_ms > 0)
        {
            uint64_t elapsed_us = ScarlettSteadyUs() - vm->tick_start_us;
            over_time = elapsed_us > uint64_t(vm->limits.max_tick_ms) * 1000ULL;
        }
        if (over_instr || over_time)
        {
            vm->watchdog_tripped = true;
            vm->stats.watchdog_trips++;
            luaL_error(state, "CPU watchdog exceeded tick budget");
        }
    }

    void ArmWatchdog(lua_State* state)
    {
        tick_start_us = ScarlettSteadyUs();
        instr_in_call = 0;
        watchdog_tripped = false;
        if (limits.max_tick_ms > 0 || limits.max_instructions_per_tick > 0)
            lua_sethook(state, WatchdogHook, LUA_MASKCOUNT, 2000);
    }

    void DisarmWatchdog(lua_State* state)
    {
        lua_sethook(state, nullptr, 0, 0);
        stats.total_cpu_us += (ScarlettSteadyUs() - tick_start_us);
    }

    static CfxLuaVm* FromLua(lua_State* state)
    {
        void* ud = nullptr;
        lua_getallocf(state, &ud);
        return static_cast<CfxLuaVm*>(ud);
    }

    void EmitLog(int32_t level, const char* msg)
    {
        if (cbs.on_log) cbs.on_log(user_data, level, msg ? msg : "");
    }

    static MpValue LuaToMp(lua_State* state, int idx, int depth = 0)
    {
        idx = lua_absindex(state, idx);
        if (depth > 16) return MpValue::MakeNil();
        int t = lua_type(state, idx);
        switch (t)
        {
            case LUA_TNIL: case LUA_TNONE: return MpValue::MakeNil();
            case LUA_TBOOLEAN: return MpValue::MakeBool(lua_toboolean(state, idx) != 0);
            case LUA_TNUMBER:
                if (lua_isinteger(state, idx)) return MpValue::MakeInt(lua_tointeger(state, idx));
                return MpValue::MakeDouble(lua_tonumber(state, idx));
            case LUA_TSTRING:
            {
                size_t len = 0; const char* s = lua_tolstring(state, idx, &len);
                return MpValue::MakeStr(s ? std::string(s, len) : "");
            }
            case LUA_TVECTOR:
            {
                lua_Float4 f4{};
                int v = lua_tovector(state, idx, V_NOTABLE, &f4);
                if (v == LUA_VVECTOR2) return MpValue::MakeVec(MpKind::Vec2, float(f4.x), float(f4.y));
                if (v == LUA_VVECTOR4) return MpValue::MakeVec(MpKind::Vec4, float(f4.x), float(f4.y), float(f4.z), float(f4.w));
                if (v == LUA_VQUAT) return MpValue::MakeVec(MpKind::Quat, float(f4.x), float(f4.y), float(f4.z), float(f4.w));
                return MpValue::MakeVec(MpKind::Vec3, float(f4.x), float(f4.y), float(f4.z));
            }
            case LUA_TTABLE:
            {
                lua_Integer len = static_cast<lua_Integer>(lua_rawlen(state, idx));
                bool is_array = len > 0;
                if (is_array)
                {
                    MpValue arr; arr.kind = MpKind::Array;
                    arr.arr.reserve(size_t(len));
                    for (lua_Integer i = 1; i <= len; ++i)
                    {
                        lua_rawgeti(state, idx, i);
                        arr.arr.push_back(LuaToMp(state, -1, depth + 1));
                        lua_pop(state, 1);
                    }
                    return arr;
                }
                MpValue map; map.kind = MpKind::Map;
                lua_pushnil(state);
                while (lua_next(state, idx) != 0)
                {
                    MpValue k = LuaToMp(state, -2, depth + 1);
                    MpValue v = LuaToMp(state, -1, depth + 1);
                    map.map.emplace_back(std::move(k), std::move(v));
                    lua_pop(state, 1);
                }
                return map;
            }
            default: return MpValue::MakeNil();
        }
    }

    static void MpToLua(lua_State* state, const MpValue& v)
    {
        switch (v.kind)
        {
            case MpKind::Nil: lua_pushnil(state); break;
            case MpKind::Bool: lua_pushboolean(state, v.b ? 1 : 0); break;
            case MpKind::Int: lua_pushinteger(state, lua_Integer(v.i)); break;
            case MpKind::UInt: lua_pushinteger(state, lua_Integer(v.u)); break;
            case MpKind::Float: lua_pushnumber(state, v.d); break;
            case MpKind::Str: lua_pushlstring(state, v.s.data(), v.s.size()); break;
            case MpKind::Bin: lua_pushlstring(state, (const char*)v.bin.data(), v.bin.size()); break;
            case MpKind::Vec2: { lua_Float4 f4{ v.f[0], v.f[1], 0, 0 }; lua_pushvector(state, f4, LUA_VVECTOR2); break; }
            case MpKind::Vec3: { lua_Float4 f4{ v.f[0], v.f[1], v.f[2], 0 }; lua_pushvector(state, f4, LUA_VVECTOR3); break; }
            case MpKind::Vec4: { lua_Float4 f4{ v.f[0], v.f[1], v.f[2], v.f[3] }; lua_pushvector(state, f4, LUA_VVECTOR4); break; }
            case MpKind::Quat: { lua_Float4 f4{ v.f[0], v.f[1], v.f[2], v.f[3] }; lua_pushvector(state, f4, LUA_VQUAT); break; }
            case MpKind::Array:
            {
                lua_createtable(state, int(v.arr.size()), 0);
                for (size_t i = 0; i < v.arr.size(); ++i)
                {
                    MpToLua(state, v.arr[i]);
                    lua_rawseti(state, -2, lua_Integer(i + 1));
                }
                break;
            }
            case MpKind::Map:
            {
                lua_createtable(state, 0, int(v.map.size()));
                for (const auto& kv : v.map)
                {
                    MpToLua(state, kv.first);
                    MpToLua(state, kv.second);
                    lua_rawset(state, -3);
                }
                break;
            }
        }
    }

    static std::vector<uint8_t> PackArgs(lua_State* state, int first_idx)
    {
        int top = lua_gettop(state);
        MpValue arr; arr.kind = MpKind::Array;
        for (int i = first_idx; i <= top; ++i)
            arr.arr.push_back(LuaToMp(state, i));
        std::vector<uint8_t> out;
        scarlett::msgpack::EncodeValue(arr, out);
        return out;
    }

    static int UnpackArgs(lua_State* state, const uint8_t* mp, uint32_t mp_len)
    {
        if (!mp || mp_len == 0) return 0;
        size_t pos = 0;
        MpValue root;
        if (!scarlett::msgpack::DecodeValue(mp, mp_len, pos, root)) return 0;
        if (root.kind == MpKind::Array)
        {
            for (const auto& el : root.arr) MpToLua(state, el);
            return int(root.arr.size());
        }
        MpToLua(state, root);
        return 1;
    }

    static int LuaPrint(lua_State* state)
    {
        auto* vm = FromLua(state);
        int n = lua_gettop(state);
        std::string line;
        for (int i = 1; i <= n; ++i)
        {
            size_t len = 0;
            const char* s = luaL_tolstring(state, i, &len);
            if (i > 1) line += "\t";
            if (s) line.append(s, len);
            lua_pop(state, 1);
        }
        vm->EmitLog(SCARLETT_LOG_INFO, line.c_str());
        return 0;
    }

    static int LuaGetResourceName(lua_State* state)
    {
        auto* vm = FromLua(state);
        lua_pushstring(state, vm->resource_name.c_str());
        return 1;
    }

    static int LuaGetHashKey(lua_State* state)
    {
        const char* s = luaL_checkstring(state, 1);
        lua_pushinteger(state, lua_Integer(int32_t(ScarlettJoaat(s))));
        return 1;
    }

    static int LuaCreateThread(lua_State* state)
    {
        auto* vm = FromLua(state);
        luaL_checktype(state, 1, LUA_TFUNCTION);
        lua_State* co = lua_newthread(state);
        lua_pushvalue(state, 1);
        lua_xmove(state, co, 1);
        int ref = luaL_ref(state, LUA_REGISTRYINDEX);
        vm->threads.push_back({ co, ref, vm->current_now_ms });
        vm->stats.active_threads = uint32_t(vm->threads.size());
        return 0;
    }

    static int LuaWait(lua_State* state)
    {
        if (!lua_isyieldable(state)) return luaL_error(state, "Wait() called outside coroutine thread");
        lua_Integer ms = luaL_optinteger(state, 1, 0);
        lua_pushinteger(state, ms < 0 ? 0 : ms);
        return lua_yield(state, 1);
    }

    static int LuaSetTimeout(lua_State* state)
    {
        auto* vm = FromLua(state);
        lua_Integer ms = luaL_checkinteger(state, 1);
        luaL_checktype(state, 2, LUA_TFUNCTION);
        lua_State* co = lua_newthread(state);
        lua_pushvalue(state, 2);
        lua_xmove(state, co, 1);
        int ref = luaL_ref(state, LUA_REGISTRYINDEX);
        uint64_t delay = ms > 0 ? uint64_t(ms) : 0;
        vm->threads.push_back({ co, ref, vm->current_now_ms + delay });
        vm->stats.active_threads = uint32_t(vm->threads.size());
        return 0;
    }

    static int LuaRegisterNetEvent(lua_State*) { return 0; }

    static int LuaAddEventHandler(lua_State* state)
    {
        auto* vm = FromLua(state);
        const char* ev = luaL_checkstring(state, 1);
        luaL_checktype(state, 2, LUA_TFUNCTION);
        lua_rawgeti(state, LUA_REGISTRYINDEX, vm->events_table_ref);
        lua_getfield(state, -1, ev);
        if (lua_isnil(state, -1))
        {
            lua_pop(state, 1);
            lua_newtable(state);
            lua_pushvalue(state, -1);
            lua_setfield(state, -3, ev);
        }
        lua_Integer next = lua_rawlen(state, -1) + 1;
        lua_pushvalue(state, 2);
        lua_rawseti(state, -2, next);
        lua_pop(state, 2);
        return 0;
    }

    static int LuaTriggerEvent(lua_State* state)
    {
        auto* vm = FromLua(state);
        const char* ev = luaL_checkstring(state, 1);
        std::vector<uint8_t> mp = PackArgs(state, 2);
        if (vm->cbs.on_emit_event)
            vm->cbs.on_emit_event(vm->user_data, ev, SCARLETT_EVENT_LOCAL, "", mp.data(), uint32_t(mp.size()));
        return 0;
    }

    static int LuaTriggerClientEvent(lua_State* state)
    {
        auto* vm = FromLua(state);
        const char* ev = luaL_checkstring(state, 1);
        const char* tgt = luaL_optstring(state, 2, "-1");
        std::vector<uint8_t> mp = PackArgs(state, 3);
        if (vm->cbs.on_emit_event)
            vm->cbs.on_emit_event(vm->user_data, ev, SCARLETT_EVENT_NET_CLIENT, tgt, mp.data(), uint32_t(mp.size()));
        return 0;
    }

    static int LuaTriggerServerEvent(lua_State* state)
    {
        auto* vm = FromLua(state);
        const char* ev = luaL_checkstring(state, 1);
        std::vector<uint8_t> mp = PackArgs(state, 2);
        if (vm->cbs.on_emit_event)
            vm->cbs.on_emit_event(vm->user_data, ev, SCARLETT_EVENT_NET_SERVER, "", mp.data(), uint32_t(mp.size()));
        return 0;
    }

    static int LuaRegisterExportCall(lua_State* state)
    {
        auto* vm = FromLua(state);
        const char* name = luaL_checkstring(state, 1);
        luaL_checktype(state, 2, LUA_TFUNCTION);
        lua_rawgeti(state, LUA_REGISTRYINDEX, vm->exports_table_ref);
        lua_pushvalue(state, 2);
        lua_setfield(state, -2, name);
        lua_pop(state, 1);
        return 0;
    }

    static int LuaExportInvokeThunk(lua_State* state)
    {
        auto* vm = FromLua(state);
        const char* res = lua_tostring(state, lua_upvalueindex(1));
        const char* fn = lua_tostring(state, lua_upvalueindex(2));
        // Support Lua colon syntax exports['res']:Fn(...) by skipping hidden self table when matching
        int first = 1;
        if (lua_gettop(state) >= 1 && lua_istable(state, 1))
        {
            lua_getfield(state, 1, "__scarlett_export_res");
            if (lua_isstring(state, -1)) first = 2;
            lua_pop(state, 1);
        }
        std::vector<uint8_t> args = PackArgs(state, first);
        std::vector<uint8_t> out(65536);
        uint32_t out_len = uint32_t(out.size());
        if (vm->cbs.on_call_export && vm->cbs.on_call_export(vm->user_data, res, fn, args.data(), uint32_t(args.size()), out.data(), &out_len) == 0)
            return UnpackArgs(state, out.data(), out_len);
        return 0;
    }

    static int LuaExportResIndex(lua_State* state)
    {
        const char* res = lua_tostring(state, lua_upvalueindex(1));
        const char* fn = luaL_checkstring(state, 2);
        lua_pushstring(state, res);
        lua_pushstring(state, fn);
        lua_pushcclosure(state, LuaExportInvokeThunk, 2);
        return 1;
    }

    static int LuaExportsRootIndex(lua_State* state)
    {
        const char* res = luaL_checkstring(state, 2);
        lua_newtable(state);
        lua_pushstring(state, res);
        lua_setfield(state, -2, "__scarlett_export_res");
        lua_newtable(state);
        lua_pushstring(state, res);
        lua_pushcclosure(state, LuaExportResIndex, 1);
        lua_setfield(state, -2, "__index");
        lua_setmetatable(state, -2);
        return 1;
    }

    static int LuaGetKvpString(lua_State* state)
    {
        auto* vm = FromLua(state);
        const char* k = luaL_checkstring(state, 1);
        char buf[8192]{};
        if (vm->cbs.on_kvp_get && vm->cbs.on_kvp_get(vm->user_data, k, buf, sizeof(buf)) == 0)
            lua_pushstring(state, buf);
        else
            lua_pushnil(state);
        return 1;
    }

    static int LuaSetKvp(lua_State* state)
    {
        auto* vm = FromLua(state);
        const char* k = luaL_checkstring(state, 1);
        const char* v = luaL_checkstring(state, 2);
        if (vm->cbs.on_kvp_set) vm->cbs.on_kvp_set(vm->user_data, k, v);
        return 0;
    }

    static int LuaGetStateBag(lua_State* state)
    {
        auto* vm = FromLua(state);
        const char* bag = luaL_checkstring(state, 1);
        const char* k = luaL_checkstring(state, 2);
        char buf[8192]{};
        if (vm->cbs.on_statebag_get && vm->cbs.on_statebag_get(vm->user_data, bag, k, buf, sizeof(buf)) == 0)
            lua_pushstring(state, buf);
        else
            lua_pushnil(state);
        return 1;
    }

    static int LuaSetStateBag(lua_State* state)
    {
        auto* vm = FromLua(state);
        const char* bag = luaL_checkstring(state, 1);
        const char* k = luaL_checkstring(state, 2);
        const char* val = luaL_optstring(state, 3, "null");
        int rep = lua_toboolean(state, 4);
        if (vm->cbs.on_statebag_set) vm->cbs.on_statebag_set(vm->user_data, bag, k, val, rep ? 1 : 0);
        return 0;
    }

    static int LuaIsAceAllowed(lua_State* state)
    {
        auto* vm = FromLua(state);
        const char* p = luaL_checkstring(state, 1);
        const char* o = luaL_checkstring(state, 2);
        int ok = vm->cbs.on_ace_check ? vm->cbs.on_ace_check(vm->user_data, p, o) : 0;
        lua_pushboolean(state, ok ? 1 : 0);
        return 1;
    }

    static int LuaInvokeNative(lua_State* state)
    {
        auto* vm = FromLua(state);
        uint64_t hash = uint64_t(luaL_checkinteger(state, 1));
        std::vector<uint8_t> args = PackArgs(state, 2);
        std::vector<uint8_t> out(4096);
        uint32_t out_len = uint32_t(out.size());
        if (vm->cbs.on_invoke_native && vm->cbs.on_invoke_native(vm->user_data, hash, args.data(), uint32_t(args.size()), out.data(), &out_len) == 0)
            return UnpackArgs(state, out.data(), out_len);
        return 0;
    }

    void Init()
    {
        L = lua_newstate(BoundedAlloc, this);
        static const luaL_Reg safe_libs[] = {
            { LUA_GNAME, luaopen_base },
            { LUA_COLIBNAME, luaopen_coroutine },
            { LUA_TABLIBNAME, luaopen_table },
            { LUA_STRLIBNAME, luaopen_string },
            { LUA_MATHLIBNAME, luaopen_math },
            { LUA_UTF8LIBNAME, luaopen_utf8 },
            { nullptr, nullptr }
        };
        for (const luaL_Reg* lib = safe_libs; lib->func; ++lib)
        {
            luaL_requiref(L, lib->name, lib->func, 1);
            lua_pop(L, 1);
        }
        if (limits.sandbox_strict)
        {
            for (const char* blocked : { "dofile", "loadfile", "load", "collectgarbage" })
            {
                lua_pushnil(L);
                lua_setglobal(L, blocked);
            }
        }

        lua_newtable(L); events_table_ref = luaL_ref(L, LUA_REGISTRYINDEX);
        lua_newtable(L); exports_table_ref = luaL_ref(L, LUA_REGISTRYINDEX);

        auto reg = [&](const char* n, lua_CFunction f) { lua_pushcfunction(L, f); lua_setglobal(L, n); };
        reg("print", LuaPrint);
        reg("GetCurrentResourceName", LuaGetResourceName);
        reg("GetHashKey", LuaGetHashKey);
        reg("CreateThread", LuaCreateThread);
        reg("Wait", LuaWait);
        reg("SetTimeout", LuaSetTimeout);
        reg("RegisterNetEvent", LuaRegisterNetEvent);
        reg("AddEventHandler", LuaAddEventHandler);
        reg("TriggerEvent", LuaTriggerEvent);
        reg("TriggerClientEvent", LuaTriggerClientEvent);
        reg("TriggerServerEvent", LuaTriggerServerEvent);
        reg("GetResourceKvpString", LuaGetKvpString);
        reg("SetResourceKvp", LuaSetKvp);
        reg("GetStateBagValue", LuaGetStateBag);
        reg("SetStateBagValue", LuaSetStateBag);
        reg("IsPrincipalAceAllowed", LuaIsAceAllowed);
        reg("InvokeNative", LuaInvokeNative);

        // `exports` acts both as callable `exports('fn', fn)` and table `exports['other'].Fn(...)`
        lua_newtable(L);
        lua_newtable(L);
        lua_pushcfunction(L, [](lua_State* st) { lua_remove(st, 1); return LuaRegisterExportCall(st); });
        lua_setfield(L, -2, "__call");
        lua_pushcfunction(L, LuaExportsRootIndex);
        lua_setfield(L, -2, "__index");
        lua_setmetatable(L, -2);
        lua_setglobal(L, "exports");
    }

    int32_t Eval(const char* chunk, const char* code, uint32_t len, char* err, uint32_t err_cap) override
    {
        if (!L) return -1;
        ArmWatchdog(L);
        int rc = luaL_loadbufferx(L, code ? code : "", len, chunk ? chunk : "chunk", "t");
        if (rc == LUA_OK) rc = lua_pcall(L, 0, 0, 0);
        DisarmWatchdog(L);
        if (rc != LUA_OK)
        {
            WriteErr(err, err_cap, lua_tostring(L, -1));
            lua_pop(L, 1);
            return -2;
        }
        return 0;
    }

    int32_t Tick(uint64_t now_ms, char* err, uint32_t err_cap) override
    {
        if (!L) return -1;
        current_now_ms = now_ms;
        stats.ticks_executed++;
        for (size_t i = 0; i < threads.size();)
        {
            if (threads[i].wake_ms > now_ms) { ++i; continue; }
            lua_State* co = threads[i].co;
            ArmWatchdog(co);
            int nres = 0;
            int rc = lua_resume(co, L, 0, &nres);
            DisarmWatchdog(co);
            if (rc == LUA_YIELD)
            {
                lua_Integer wait_ms = (nres >= 1 && lua_isinteger(co, -1)) ? lua_tointeger(co, -1) : 0;
                lua_pop(co, nres);
                threads[i].wake_ms = now_ms + (wait_ms > 0 ? uint64_t(wait_ms) : 0);
                ++i;
            }
            else
            {
                if (rc != LUA_OK)
                {
                    const char* em = lua_tostring(co, -1);
                    EmitLog(SCARLETT_LOG_ERROR, em ? em : "Lua coroutine error");
                    WriteErr(err, err_cap, em);
                }
                luaL_unref(L, LUA_REGISTRYINDEX, threads[i].ref);
                threads.erase(threads.begin() + i);
            }
        }
        stats.active_threads = uint32_t(threads.size());
        return 0;
    }

    int32_t DispatchEvent(const char* name, const char* src, const uint8_t* mp, uint32_t len, char* err, uint32_t err_cap) override
    {
        if (!L || !name) return -1;
        lua_rawgeti(L, LUA_REGISTRYINDEX, events_table_ref);
        lua_getfield(L, -1, name);
        if (!lua_istable(L, -1)) { lua_pop(L, 2); return 0; }
        lua_Integer count = lua_rawlen(L, -1);
        for (lua_Integer i = 1; i <= count; ++i)
        {
            lua_rawgeti(L, -1, i);
            if (lua_isfunction(L, -1))
            {
                lua_pushstring(L, src ? src : "");
                lua_setglobal(L, "source");
                int argc = UnpackArgs(L, mp, len);
                ArmWatchdog(L);
                int rc = lua_pcall(L, argc, 0, 0);
                DisarmWatchdog(L);
                if (rc != LUA_OK)
                {
                    WriteErr(err, err_cap, lua_tostring(L, -1));
                    lua_pop(L, 1);
                }
            }
            else lua_pop(L, 1);
        }
        lua_pop(L, 2);
        return 0;
    }

    int32_t CallExport(const char* fn, const uint8_t* args, uint32_t args_len, uint8_t* out, uint32_t* out_len, char* err, uint32_t err_cap) override
    {
        if (!L || !fn) return -1;
        lua_rawgeti(L, LUA_REGISTRYINDEX, exports_table_ref);
        lua_getfield(L, -1, fn);
        if (!lua_isfunction(L, -1))
        {
            lua_pop(L, 2);
            WriteErr(err, err_cap, "Export not found");
            return -3;
        }
        int base_top = lua_gettop(L) - 1;
        int argc = UnpackArgs(L, args, args_len);
        ArmWatchdog(L);
        int rc = lua_pcall(L, argc, LUA_MULTRET, 0);
        DisarmWatchdog(L);
        if (rc != LUA_OK)
        {
            WriteErr(err, err_cap, lua_tostring(L, -1));
            lua_pop(L, 2);
            return -2;
        }
        int nres = lua_gettop(L) - base_top;
        if (out && out_len && *out_len > 0)
        {
            MpValue rv = nres <= 1 ? (nres == 1 ? LuaToMp(L, -1) : MpValue::MakeNil()) : [&]()
            {
                MpValue a; a.kind = MpKind::Array;
                for (int i = base_top + 1; i <= lua_gettop(L); ++i) a.arr.push_back(LuaToMp(L, i));
                return a;
            }();
            std::vector<uint8_t> enc;
            scarlett::msgpack::EncodeValue(rv, enc);
            if (enc.size() <= *out_len) { std::memcpy(out, enc.data(), enc.size()); *out_len = uint32_t(enc.size()); }
            else *out_len = 0;
        }
        lua_settop(L, base_top - 1);
        return 0;
    }
};
} // namespace

ScarlettVmBase* CreateCfxLuaVm(const char* resource_name, const ScarlettVmLimits& limits, const ScarlettHostCallbacks& cbs, void* user_data)
{
    auto* vm = new CfxLuaVm();
    vm->engine_kind = SCARLETT_ENGINE_CFXLUA;
    vm->resource_name = resource_name ? resource_name : "";
    vm->limits = limits;
    vm->cbs = cbs;
    vm->user_data = user_data;
    vm->Init();
    return vm;
}
