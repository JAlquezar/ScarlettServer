#include "scarlett_vm_internal.h"
#include "scarlett_msgpack.h"

extern "C" {
#include "quickjs.h"
}

#include <cstring>
#include <unordered_map>
#include <vector>

using scarlett::msgpack::MpKind;
using scarlett::msgpack::MpValue;

namespace
{
struct JsTimer
{
    uint32_t id = 0;
    uint64_t due_ms = 0;
    uint64_t interval_ms = 0;
    bool is_interval = false;
    bool is_tick = false;
    JSValue fn = JS_UNDEFINED;
    JSValue resolve_arg = JS_UNDEFINED;
};

struct QuickJsVm final : ScarlettVmBase
{
    JSRuntime* rt = nullptr;
    JSContext* ctx = nullptr;
    uint64_t current_now_ms = 0;
    uint64_t tick_start_us = 0;
    uint32_t next_timer_id = 1;
    bool watchdog_armed = false;
    bool watchdog_tripped = false;
    std::vector<JsTimer> timers;
    std::unordered_map<std::string, std::vector<JSValue>> events;
    std::unordered_map<std::string, JSValue> exports_map;

    ~QuickJsVm() override
    {
        if (ctx)
        {
            for (auto& t : timers) { JS_FreeValue(ctx, t.fn); JS_FreeValue(ctx, t.resolve_arg); }
            for (auto& kv : events) for (JSValue fn : kv.second) JS_FreeValue(ctx, fn);
            for (auto& kv : exports_map) JS_FreeValue(ctx, kv.second);
            timers.clear(); events.clear(); exports_map.clear();
            JS_FreeContext(ctx);
            ctx = nullptr;
        }
        if (rt) { JS_FreeRuntime(rt); rt = nullptr; }
    }

    static QuickJsVm* FromCtx(JSContext* c) { return static_cast<QuickJsVm*>(JS_GetContextOpaque(c)); }

    static int WatchdogInterrupt(JSContext*, void* opaque)
    {
        auto* vm = static_cast<QuickJsVm*>(opaque);
        if (!vm->watchdog_armed || vm->limits.max_tick_ms == 0) return 0;
        uint64_t elapsed_us = ScarlettSteadyUs() - vm->tick_start_us;
        if (elapsed_us > uint64_t(vm->limits.max_tick_ms) * 1000ULL)
        {
            if (!vm->watchdog_tripped) { vm->watchdog_tripped = true; vm->stats.watchdog_trips++; }
            return 1;
        }
        return 0;
    }

    void ArmWatchdog() { tick_start_us = ScarlettSteadyUs(); watchdog_armed = true; watchdog_tripped = false; }
    void DisarmWatchdog()
    {
        watchdog_armed = false;
        stats.total_cpu_us += (ScarlettSteadyUs() - tick_start_us);
        UpdateMemStats();
    }

    void UpdateMemStats()
    {
        if (!rt) return;
        JSMemoryUsage mu{};
        JS_ComputeMemoryUsage(rt, &mu);
        stats.memory_used_bytes = uint64_t(mu.malloc_size);
        if (stats.memory_used_bytes > stats.peak_memory_bytes)
            stats.peak_memory_bytes = stats.memory_used_bytes;
    }

    static std::string GetExceptionString(JSContext* c)
    {
        JSValue ex = JS_GetException(c);
        const char* s = JS_ToCString(c, ex);
        std::string msg = s ? s : "QuickJS exception";
        if (s) JS_FreeCString(c, s);
        JS_FreeValue(c, ex);
        return msg;
    }

    static MpValue JsToMp(JSContext* c, JSValueConst val, int depth = 0)
    {
        if (depth > 16 || JS_IsNull(val) || JS_IsUndefined(val)) return MpValue::MakeNil();
        if (JS_IsBool(val)) return MpValue::MakeBool(JS_ToBool(c, val) != 0);
        if (JS_IsNumber(val))
        {
            double dv = 0; JS_ToFloat64(c, &dv, val);
            int64_t iv = int64_t(dv);
            if (double(iv) == dv) return MpValue::MakeInt(iv);
            return MpValue::MakeDouble(dv);
        }
        if (JS_IsString(val))
        {
            size_t len = 0; const char* s = JS_ToCStringLen(c, &len, val);
            std::string out = s ? std::string(s, len) : "";
            if (s) JS_FreeCString(c, s);
            return MpValue::MakeStr(std::move(out));
        }
        if (JS_IsArray(val))
        {
            JSValue len_v = JS_GetPropertyStr(c, val, "length");
            uint32_t len = 0; JS_ToUint32(c, &len, len_v); JS_FreeValue(c, len_v);
            MpValue arr; arr.kind = MpKind::Array; arr.arr.reserve(len);
            for (uint32_t i = 0; i < len; ++i)
            {
                JSValue el = JS_GetPropertyUint32(c, val, i);
                arr.arr.push_back(JsToMp(c, el, depth + 1));
                JS_FreeValue(c, el);
            }
            return arr;
        }
        if (JS_IsObject(val))
        {
            JSValue tag = JS_GetPropertyStr(c, val, "__scarlett_vec");
            if (JS_IsString(tag))
            {
                const char* ts = JS_ToCString(c, tag);
                auto readF = [&](const char* k) {
                    JSValue fv = JS_GetPropertyStr(c, val, k); double d = 0; JS_ToFloat64(c, &d, fv); JS_FreeValue(c, fv); return float(d);
                };
                MpValue mv = MpValue::MakeNil();
                if (ts && std::strcmp(ts, "v2") == 0) mv = MpValue::MakeVec(MpKind::Vec2, readF("x"), readF("y"));
                else if (ts && std::strcmp(ts, "v3") == 0) mv = MpValue::MakeVec(MpKind::Vec3, readF("x"), readF("y"), readF("z"));
                else if (ts && std::strcmp(ts, "v4") == 0) mv = MpValue::MakeVec(MpKind::Vec4, readF("x"), readF("y"), readF("z"), readF("w"));
                else if (ts && std::strcmp(ts, "quat") == 0) mv = MpValue::MakeVec(MpKind::Quat, readF("x"), readF("y"), readF("z"), readF("w"));
                if (ts) JS_FreeCString(c, ts);
                JS_FreeValue(c, tag);
                return mv;
            }
            JS_FreeValue(c, tag);

            JSPropertyEnum* ptab = nullptr; uint32_t plen = 0;
            MpValue map; map.kind = MpKind::Map;
            if (JS_GetOwnPropertyNames(c, &ptab, &plen, val, JS_GPN_STRING_MASK | JS_GPN_ENUM_ONLY) == 0)
            {
                for (uint32_t i = 0; i < plen; ++i)
                {
                    const char* k = JS_AtomToCString(c, ptab[i].atom);
                    JSValue pv = JS_GetProperty(c, val, ptab[i].atom);
                    map.map.emplace_back(MpValue::MakeStr(k ? k : ""), JsToMp(c, pv, depth + 1));
                    JS_FreeValue(c, pv);
                    if (k) JS_FreeCString(c, k);
                    JS_FreeAtom(c, ptab[i].atom);
                }
                js_free(c, ptab);
            }
            return map;
        }
        return MpValue::MakeNil();
    }

    static JSValue MpToJs(JSContext* c, const MpValue& v)
    {
        switch (v.kind)
        {
            case MpKind::Nil: return JS_NULL;
            case MpKind::Bool: return JS_NewBool(c, v.b ? 1 : 0);
            case MpKind::Int: return JS_NewInt64(c, v.i);
            case MpKind::UInt: return JS_NewInt64(c, int64_t(v.u));
            case MpKind::Float: return JS_NewFloat64(c, v.d);
            case MpKind::Str: return JS_NewStringLen(c, v.s.data(), v.s.size());
            case MpKind::Vec2: case MpKind::Vec3: case MpKind::Vec4: case MpKind::Quat:
            {
                JSValue obj = JS_NewObject(c);
                const char* tag = v.kind == MpKind::Vec2 ? "v2" : (v.kind == MpKind::Vec3 ? "v3" : (v.kind == MpKind::Vec4 ? "v4" : "quat"));
                JS_SetPropertyStr(c, obj, "__scarlett_vec", JS_NewString(c, tag));
                JS_SetPropertyStr(c, obj, "x", JS_NewFloat64(c, v.f[0]));
                JS_SetPropertyStr(c, obj, "y", JS_NewFloat64(c, v.f[1]));
                if (v.kind != MpKind::Vec2) JS_SetPropertyStr(c, obj, "z", JS_NewFloat64(c, v.f[2]));
                if (v.kind == MpKind::Vec4 || v.kind == MpKind::Quat) JS_SetPropertyStr(c, obj, "w", JS_NewFloat64(c, v.f[3]));
                return obj;
            }
            case MpKind::Array:
            {
                JSValue a = JS_NewArray(c);
                for (uint32_t i = 0; i < v.arr.size(); ++i)
                    JS_SetPropertyUint32(c, a, i, MpToJs(c, v.arr[i]));
                return a;
            }
            case MpKind::Map:
            {
                JSValue o = JS_NewObject(c);
                for (const auto& kv : v.map)
                    if (kv.first.kind == MpKind::Str)
                        JS_SetPropertyStr(c, o, kv.first.s.c_str(), MpToJs(c, kv.second));
                return o;
            }
            default: return JS_NULL;
        }
    }

    static std::vector<uint8_t> PackJsArgs(JSContext* c, int argc, JSValueConst* argv, int start_idx)
    {
        MpValue arr; arr.kind = MpKind::Array;
        for (int i = start_idx; i < argc; ++i) arr.arr.push_back(JsToMp(c, argv[i]));
        std::vector<uint8_t> out; scarlett::msgpack::EncodeValue(arr, out); return out;
    }

    static JSValue JsLog(JSContext* c, JSValueConst, int argc, JSValueConst* argv)
    {
        auto* vm = FromCtx(c);
        std::string line;
        for (int i = 0; i < argc; ++i)
        {
            const char* s = JS_ToCString(c, argv[i]);
            if (i > 0) line += " ";
            if (s) { line += s; JS_FreeCString(c, s); }
        }
        if (vm->cbs.on_log) vm->cbs.on_log(vm->user_data, SCARLETT_LOG_INFO, line.c_str());
        return JS_UNDEFINED;
    }

    static JSValue JsSetTimeout(JSContext* c, JSValueConst, int argc, JSValueConst* argv, int magic)
    {
        auto* vm = FromCtx(c);
        if (argc < 1 || !JS_IsFunction(c, argv[0])) return JS_ThrowTypeError(c, "Expected callback");
        int64_t ms = 0;
        if (argc >= 2) JS_ToInt64(c, &ms, argv[1]);
        uint64_t delay = ms > 0 ? uint64_t(ms) : 0;
        uint32_t tid = vm->next_timer_id++;
        vm->timers.push_back({ tid, vm->current_now_ms + delay, delay, magic == 1, magic == 2, JS_DupValue(c, argv[0]), JS_UNDEFINED });
        vm->stats.active_threads = uint32_t(vm->timers.size());
        return JS_NewInt32(c, int32_t(tid));
    }

    static JSValue JsClearTimer(JSContext* c, JSValueConst, int argc, JSValueConst* argv)
    {
        auto* vm = FromCtx(c);
        uint32_t tid = 0; if (argc >= 1) JS_ToUint32(c, &tid, argv[0]);
        for (size_t i = 0; i < vm->timers.size(); ++i)
        {
            if (vm->timers[i].id == tid)
            {
                JS_FreeValue(c, vm->timers[i].fn);
                JS_FreeValue(c, vm->timers[i].resolve_arg);
                vm->timers.erase(vm->timers.begin() + i);
                break;
            }
        }
        vm->stats.active_threads = uint32_t(vm->timers.size());
        return JS_UNDEFINED;
    }

    static JSValue JsWait(JSContext* c, JSValueConst, int argc, JSValueConst* argv)
    {
        auto* vm = FromCtx(c);
        int64_t ms = 0; if (argc >= 1) JS_ToInt64(c, &ms, argv[0]);
        JSValue resolvers[2]{};
        JSValue promise = JS_NewPromiseCapability(c, resolvers);
        if (JS_IsException(promise)) return promise;
        uint64_t delay = ms > 0 ? uint64_t(ms) : 0;
        uint32_t tid = vm->next_timer_id++;
        vm->timers.push_back({ tid, vm->current_now_ms + delay, 0, false, false, resolvers[0], JS_UNDEFINED });
        JS_FreeValue(c, resolvers[1]);
        vm->stats.active_threads = uint32_t(vm->timers.size());
        return promise;
    }

    static JSValue JsOn(JSContext* c, JSValueConst, int argc, JSValueConst* argv)
    {
        auto* vm = FromCtx(c);
        if (argc < 2 || !JS_IsFunction(c, argv[1])) return JS_UNDEFINED;
        const char* ev = JS_ToCString(c, argv[0]);
        if (ev) { vm->events[ev].push_back(JS_DupValue(c, argv[1])); JS_FreeCString(c, ev); }
        return JS_UNDEFINED;
    }

    static JSValue JsEmit(JSContext* c, JSValueConst, int argc, JSValueConst* argv, int magic)
    {
        auto* vm = FromCtx(c);
        if (argc < 1) return JS_UNDEFINED;
        const char* ev = JS_ToCString(c, argv[0]);
        if (!ev) return JS_UNDEFINED;
        std::vector<uint8_t> mp = PackJsArgs(c, argc, argv, 1);
        if (vm->cbs.on_emit_event)
            vm->cbs.on_emit_event(vm->user_data, ev, magic, "", mp.data(), uint32_t(mp.size()));
        JS_FreeCString(c, ev);
        return JS_UNDEFINED;
    }

    static JSValue JsExportReg(JSContext* c, JSValueConst, int argc, JSValueConst* argv)
    {
        auto* vm = FromCtx(c);
        if (argc < 2 || !JS_IsFunction(c, argv[1])) return JS_UNDEFINED;
        const char* name = JS_ToCString(c, argv[0]);
        if (name)
        {
            auto it = vm->exports_map.find(name);
            if (it != vm->exports_map.end()) JS_FreeValue(c, it->second);
            vm->exports_map[name] = JS_DupValue(c, argv[1]);
            JS_FreeCString(c, name);
        }
        return JS_UNDEFINED;
    }

    static JSValue JsCallExport(JSContext* c, JSValueConst, int argc, JSValueConst* argv)
    {
        auto* vm = FromCtx(c);
        if (argc < 2) return JS_NULL;
        const char* res = JS_ToCString(c, argv[0]);
        const char* fn = JS_ToCString(c, argv[1]);
        JSValue ret = JS_NULL;
        if (res && fn && vm->cbs.on_call_export)
        {
            std::vector<uint8_t> args = PackJsArgs(c, argc, argv, 2);
            std::vector<uint8_t> out(65536); uint32_t out_len = uint32_t(out.size());
            if (vm->cbs.on_call_export(vm->user_data, res, fn, args.data(), uint32_t(args.size()), out.data(), &out_len) == 0 && out_len > 0)
            {
                size_t pos = 0; MpValue mv;
                if (scarlett::msgpack::DecodeValue(out.data(), out_len, pos, mv)) ret = MpToJs(c, mv);
            }
        }
        if (res) JS_FreeCString(c, res);
        if (fn) JS_FreeCString(c, fn);
        return ret;
    }

    static JSValue JsGetResName(JSContext* c, JSValueConst, int, JSValueConst*)
    {
        return JS_NewString(c, FromCtx(c)->resource_name.c_str());
    }

    static JSValue JsJoaat(JSContext* c, JSValueConst, int argc, JSValueConst* argv)
    {
        if (argc < 1) return JS_NewInt32(c, 0);
        const char* s = JS_ToCString(c, argv[0]);
        uint32_t h = ScarlettJoaat(s);
        if (s) JS_FreeCString(c, s);
        return JS_NewInt64(c, int32_t(h));
    }

    static JSValue JsVecCtor(JSContext* c, JSValueConst, int argc, JSValueConst* argv, int dims)
    {
        auto rd = [&](int idx) { double d = 0; if (idx < argc) JS_ToFloat64(c, &d, argv[idx]); return float(d); };
        MpKind k = dims == 2 ? MpKind::Vec2 : (dims == 3 ? MpKind::Vec3 : (dims == 4 ? MpKind::Vec4 : MpKind::Quat));
        return MpToJs(c, MpValue::MakeVec(k, rd(0), rd(1), rd(2), rd(3)));
    }

    static JSValue JsAceAllowed(JSContext* c, JSValueConst, int argc, JSValueConst* argv)
    {
        auto* vm = FromCtx(c);
        if (argc < 2) return JS_FALSE;
        const char* p = JS_ToCString(c, argv[0]); const char* o = JS_ToCString(c, argv[1]);
        int ok = (p && o && vm->cbs.on_ace_check) ? vm->cbs.on_ace_check(vm->user_data, p, o) : 0;
        if (p) JS_FreeCString(c, p); if (o) JS_FreeCString(c, o);
        return JS_NewBool(c, ok ? 1 : 0);
    }

    void Init()
    {
        rt = JS_NewRuntime();
        if (limits.max_memory_bytes > 0) JS_SetMemoryLimit(rt, size_t(limits.max_memory_bytes));
        JS_SetMaxStackSize(rt, 256 * 1024);
        JS_SetInterruptHandler(rt, WatchdogInterrupt, this);
        ctx = JS_NewContext(rt);
        JS_SetContextOpaque(ctx, this);

        JSValue global = JS_GetGlobalObject(ctx);
        JSValue console = JS_NewObject(ctx);
        JS_SetPropertyStr(ctx, console, "log", JS_NewCFunction(ctx, JsLog, "log", 1));
        JS_SetPropertyStr(ctx, global, "console", console);

        JS_SetPropertyStr(ctx, global, "setTimeout", JS_NewCFunctionMagic(ctx, JsSetTimeout, "setTimeout", 2, JS_CFUNC_generic_magic, 0));
        JS_SetPropertyStr(ctx, global, "setInterval", JS_NewCFunctionMagic(ctx, JsSetTimeout, "setInterval", 2, JS_CFUNC_generic_magic, 1));
        JS_SetPropertyStr(ctx, global, "setTick", JS_NewCFunctionMagic(ctx, JsSetTimeout, "setTick", 1, JS_CFUNC_generic_magic, 2));
        JS_SetPropertyStr(ctx, global, "clearTimeout", JS_NewCFunction(ctx, JsClearTimer, "clearTimeout", 1));
        JS_SetPropertyStr(ctx, global, "clearInterval", JS_NewCFunction(ctx, JsClearTimer, "clearInterval", 1));
        JS_SetPropertyStr(ctx, global, "Wait", JS_NewCFunction(ctx, JsWait, "Wait", 1));
        JS_SetPropertyStr(ctx, global, "on", JS_NewCFunction(ctx, JsOn, "on", 2));
        JS_SetPropertyStr(ctx, global, "onNet", JS_NewCFunction(ctx, JsOn, "onNet", 2));
        JS_SetPropertyStr(ctx, global, "emit", JS_NewCFunctionMagic(ctx, JsEmit, "emit", 1, JS_CFUNC_generic_magic, SCARLETT_EVENT_LOCAL));
        JS_SetPropertyStr(ctx, global, "emitNet", JS_NewCFunctionMagic(ctx, JsEmit, "emitNet", 1, JS_CFUNC_generic_magic, SCARLETT_EVENT_NET_CLIENT));
        JS_SetPropertyStr(ctx, global, "exports", JS_NewCFunction(ctx, JsExportReg, "exports", 2));
        JS_SetPropertyStr(ctx, global, "callExport", JS_NewCFunction(ctx, JsCallExport, "callExport", 2));
        JS_SetPropertyStr(ctx, global, "GetCurrentResourceName", JS_NewCFunction(ctx, JsGetResName, "GetCurrentResourceName", 0));
        JS_SetPropertyStr(ctx, global, "GetHashKey", JS_NewCFunction(ctx, JsJoaat, "GetHashKey", 1));
        JS_SetPropertyStr(ctx, global, "IsPrincipalAceAllowed", JS_NewCFunction(ctx, JsAceAllowed, "IsPrincipalAceAllowed", 2));
        JS_SetPropertyStr(ctx, global, "vector2", JS_NewCFunctionMagic(ctx, JsVecCtor, "vector2", 2, JS_CFUNC_generic_magic, 2));
        JS_SetPropertyStr(ctx, global, "vector3", JS_NewCFunctionMagic(ctx, JsVecCtor, "vector3", 3, JS_CFUNC_generic_magic, 3));
        JS_SetPropertyStr(ctx, global, "vector4", JS_NewCFunctionMagic(ctx, JsVecCtor, "vector4", 4, JS_CFUNC_generic_magic, 4));
        JS_SetPropertyStr(ctx, global, "quat", JS_NewCFunctionMagic(ctx, JsVecCtor, "quat", 4, JS_CFUNC_generic_magic, 5));
        JS_FreeValue(ctx, global);
        UpdateMemStats();
    }

    int32_t Eval(const char* chunk, const char* code, uint32_t len, char* err, uint32_t err_cap) override
    {
        if (!ctx) return -1;
        ArmWatchdog();
        // The parser reads one byte past the end and needs a zero there. The host sends only the text.
        const std::string text(code ? code : "", code ? len : 0);
        JSValue val = JS_Eval(ctx, text.c_str(), text.size(), chunk ? chunk : "chunk.js", JS_EVAL_TYPE_GLOBAL);
        int32_t res = 0;
        if (JS_IsException(val))
        {
            WriteErr(err, err_cap, GetExceptionString(ctx).c_str());
            res = -2;
        }
        JS_FreeValue(ctx, val);
        PumpJobs();
        DisarmWatchdog();
        return res;
    }

    void PumpJobs()
    {
        JSContext* pctx = nullptr;
        int guard = 0;
        while (JS_IsJobPending(rt) && guard++ < 64)
        {
            if (JS_ExecutePendingJob(rt, &pctx) < 0)
            {
                std::string m = GetExceptionString(pctx ? pctx : ctx);
                if (cbs.on_log) cbs.on_log(user_data, SCARLETT_LOG_ERROR, m.c_str());
                break;
            }
        }
    }

    int32_t Tick(uint64_t now_ms, char* err, uint32_t err_cap) override
    {
        if (!ctx) return -1;
        current_now_ms = now_ms;
        stats.ticks_executed++;
        ArmWatchdog();
        std::vector<JsTimer> due;
        for (size_t i = 0; i < timers.size();)
        {
            if (!timers[i].is_tick && timers[i].due_ms > now_ms) { ++i; continue; }
            due.push_back(timers[i]);
            if (timers[i].is_interval)
            {
                timers[i].fn = JS_DupValue(ctx, timers[i].fn);
                timers[i].due_ms = now_ms + timers[i].interval_ms;
                ++i;
            }
            else if (timers[i].is_tick)
            {
                timers[i].fn = JS_DupValue(ctx, timers[i].fn);
                ++i;
            }
            else timers.erase(timers.begin() + i);
        }

        for (auto& t : due)
        {
            JSValue r = JS_Call(ctx, t.fn, JS_UNDEFINED, 0, nullptr);
            if (JS_IsException(r)) WriteErr(err, err_cap, GetExceptionString(ctx).c_str());
            JS_FreeValue(ctx, r);
            JS_FreeValue(ctx, t.fn);
            JS_FreeValue(ctx, t.resolve_arg);
        }
        PumpJobs();
        stats.active_threads = uint32_t(timers.size());
        DisarmWatchdog();
        return 0;
    }

    /// The player that sent the event, as `source`. It is a number when the host says a number.
    JSValue SourceOf(const char* src)
    {
        const std::string text = src ? src : "";
        const bool number = !text.empty() && text.size() < 10 && text.find_first_not_of("0123456789") == std::string::npos;
        return number ? JS_NewInt64(ctx, std::stoll(text)) : JS_NewStringLen(ctx, text.data(), text.size());
    }

    int32_t DispatchEvent(const char* name, const char* src, const uint8_t* mp, uint32_t len, char* err, uint32_t err_cap) override
    {
        if (!ctx || !name) return -1;
        auto it = events.find(name);
        if (it == events.end()) return 0;

        std::vector<JSValue> jsArgs;
        if (mp && len > 0)
        {
            size_t pos = 0; MpValue root;
            if (scarlett::msgpack::DecodeValue(mp, len, pos, root))
            {
                if (root.kind == MpKind::Array) for (const auto& e : root.arr) jsArgs.push_back(MpToJs(ctx, e));
                else jsArgs.push_back(MpToJs(ctx, root));
            }
        }

        ArmWatchdog();
        std::vector<JSValue> now;  // a handler may add others
        for (JSValue fn : it->second) now.push_back(JS_DupValue(ctx, fn));
        JSValue global = JS_GetGlobalObject(ctx);
        JSValue before = JS_GetPropertyStr(ctx, global, "source");
        for (JSValue fn : now)
        {
            JS_SetPropertyStr(ctx, global, "source", SourceOf(src));
            JSValue r = JS_Call(ctx, fn, JS_UNDEFINED, int(jsArgs.size()), jsArgs.empty() ? nullptr : jsArgs.data());
            if (JS_IsException(r)) WriteErr(err, err_cap, GetExceptionString(ctx).c_str());
            JS_FreeValue(ctx, r);
            JS_FreeValue(ctx, fn);
        }
        JS_SetPropertyStr(ctx, global, "source", before);
        JS_FreeValue(ctx, global);
        for (JSValue v : jsArgs) JS_FreeValue(ctx, v);
        PumpJobs();
        DisarmWatchdog();
        return 0;
    }

    int32_t CallExport(const char* fn, const uint8_t* args, uint32_t args_len, uint8_t* out, uint32_t* out_len, char* err, uint32_t err_cap) override
    {
        if (!ctx || !fn) return -1;
        auto it = exports_map.find(fn);
        if (it == exports_map.end()) { WriteErr(err, err_cap, "Export not found"); return -3; }

        std::vector<JSValue> jsArgs;
        if (args && args_len > 0)
        {
            size_t pos = 0; MpValue root;
            if (scarlett::msgpack::DecodeValue(args, args_len, pos, root))
            {
                if (root.kind == MpKind::Array) for (const auto& e : root.arr) jsArgs.push_back(MpToJs(ctx, e));
                else jsArgs.push_back(MpToJs(ctx, root));
            }
        }

        ArmWatchdog();
        JSValue ret = JS_Call(ctx, it->second, JS_UNDEFINED, int(jsArgs.size()), jsArgs.empty() ? nullptr : jsArgs.data());
        for (JSValue v : jsArgs) JS_FreeValue(ctx, v);
        if (JS_IsException(ret))
        {
            WriteErr(err, err_cap, GetExceptionString(ctx).c_str());
            JS_FreeValue(ctx, ret);
            DisarmWatchdog();
            return -2;
        }
        if (out && out_len && *out_len > 0)
        {
            std::vector<uint8_t> enc;
            scarlett::msgpack::EncodeValue(JsToMp(ctx, ret), enc);
            if (enc.size() <= *out_len) { std::memcpy(out, enc.data(), enc.size()); *out_len = uint32_t(enc.size()); }
            else *out_len = 0;
        }
        JS_FreeValue(ctx, ret);
        DisarmWatchdog();
        return 0;
    }
};
} // namespace

ScarlettVmBase* CreateQuickJsVm(const char* resource_name, const ScarlettVmLimits& limits, const ScarlettHostCallbacks& cbs, void* user_data)
{
    auto* vm = new QuickJsVm();
    vm->engine_kind = SCARLETT_ENGINE_QUICKJS;
    vm->resource_name = resource_name ? resource_name : "";
    vm->limits = limits;
    vm->cbs = cbs;
    vm->user_data = user_data;
    vm->Init();
    return vm;
}
