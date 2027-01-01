// SPDX-License-Identifier: Apache-2.0
// The JavaScript machine of a resource, over QuickJS-ng: closed as the one of Lua (no disk, processes, network or modules), with the
// same limits of memory and time, and speaking with the host in the same way.
#include "resource_js.h"
#include "resource_clock.h"
#include "resource_js_prelude.h"
#include "resource_values.h"

extern "C" {
#include "quickjs.h"
}

#ifdef __APPLE__
#include <malloc/malloc.h>
#else
#include <malloc.h>
#endif
#ifndef _WIN32
#include <pthread.h>
#endif

#include <map>
#include <string>
#include <unordered_map>
#include <vector>

using namespace scarlett;
using values::Bytes;

namespace
{
constexpr size_t kStack = 256 << 10, kLeastStack = 96 << 10;
constexpr size_t kMaxTimers = 4096;
constexpr size_t kLittle = 64 << 10;         // a piece of memory of up to this size is not refused halfway
thread_local int g_reading = 0;              // the engine reads a script, or makes the code of it
constexpr uint64_t kSweepMs = 10000;
constexpr const char* kFullText = "the script used all the memory that it may have and was cut";
constexpr double kWhole = 9007199254740992.0;  // from here on a number of JavaScript skips some

size_t SizeOf(const void* p)
{
#ifdef _WIN32
    return p ? _msize(const_cast<void*>(p)) : 0;
#else
#ifdef __APPLE__
    return malloc_size(p);
#else
    return p ? malloc_usable_size(const_cast<void*>(p)) : 0;
#endif
#endif
}

/// What is left of the stack of this thread, which is the one of the game: nobody knows its size beforehand.
size_t StackLeft()
{
    static thread_local uintptr_t low = 0;
    if (low == 0)
    {
#ifdef _WIN32
        ULONG_PTR from = 0, to = 0;
        GetCurrentThreadStackLimits(&from, &to);
        low = uintptr_t(from);
#elif defined(__APPLE__)
        low = uintptr_t(pthread_get_stackaddr_np(pthread_self())) - pthread_get_stacksize_np(pthread_self());
#else
        pthread_attr_t mine;
        void* from = nullptr;
        size_t size = 0;
        if (pthread_getattr_np(pthread_self(), &mine) == 0) { pthread_attr_getstack(&mine, &from, &size); pthread_attr_destroy(&mine); }
        low = from ? uintptr_t(from) : uintptr_t(&size) - 2 * kStack;
#endif
    }
    const uintptr_t here = uintptr_t(&here);
    return here > low ? size_t(here - low) : 0;
}

class JsMachine final : public JsSide
{
public:
    JsMachine(const char* name, const ScarlettResourceSetup& setup) : name_(name ? name : ""), setup_(setup), clock_(setup.is_server != 0) {}
    ~JsMachine() override
    {
        closing_ = true;
        if (ctx_)
        {
            for (auto& t : timers_) Drop(t.second);
            for (auto& g : given_) JS_FreeValue(ctx_, g.second.fn);
            for (auto& r : refused_) { JS_FreeValue(ctx_, r.first); JS_FreeValue(ctx_, r.second); }
            for (JSValue v : vectors_) JS_FreeValue(ctx_, v);
            JS_FreeValue(ctx_, core_);
            JS_FreeContext(ctx_);
        }
        if (rt_) JS_FreeRuntime(rt_);
    }

    bool Open(uint64_t now, char* err, uint32_t cap)
    {
        now_ = now;
        Stretch stretch(clock_, setup_.load_ms);
        static const JSMallocFunctions memory = { Calloc, Malloc, Free, Realloc, SizeOf };
        rt_ = StackLeft() < kLeastStack ? nullptr : JS_NewRuntime2(&memory, this);
        if (!rt_) { WriteErr(err, cap, "not enough memory"); return false; }
        Room(true);
        JS_SetCanBlock(rt_, false);
        JS_SetInterruptHandler(rt_, [](JSContext*, void* self) { return static_cast<JsMachine*>(self)->Interrupted(); }, this);
        JS_SetHostPromiseRejectionTracker(rt_, Refused, this);
        ctx_ = JS_NewContext(rt_);
        if (!ctx_) { WriteErr(err, cap, "not enough memory"); return false; }
        JS_SetContextOpaque(ctx_, this);
        JSClassDef keep{};
        keep.class_name = "Keep";
        keep.finalizer = KeepGone;
        JS_NewClassID(rt_, &keepClass_);
        JS_NewClass(rt_, keepClass_, &keep);
        MakeCore();
        for (const char* part : { kJsPreludeBase, kJsPreludeWorld })
        {
            JSValue fn = JS_Eval(ctx_, part, std::strlen(part), "scarlett", JS_EVAL_TYPE_GLOBAL);
            JSValue r = JS_IsException(fn) ? JS_EXCEPTION : JS_Call(ctx_, fn, JS_UNDEFINED, 1, &core_);
            const bool failed = JS_IsException(r);
            if (failed) WriteErr(err, cap, Caught().c_str());
            JS_FreeValue(ctx_, fn);
            JS_FreeValue(ctx_, r);
            if (failed) return false;
        }
        return true;
    }

    int32_t Load(const char* file, const char* code, uint32_t len, uint64_t now, char* err, uint32_t cap) override
    {
        now_ = now;
        Stretch stretch(clock_, setup_.load_ms);
        if (!Room(stretch.Outer())) return NoRoom(err, cap);
        const std::string text(code ? code : "", code ? len : 0);  // the parser needs a zero after the end
        const char* name = file ? file : "script.js";
        JSValue r = JS_Eval(ctx_, text.c_str(), text.size(), *name == '@' ? name + 1 : name, JS_EVAL_TYPE_GLOBAL);
        const bool failed = JS_IsException(r);
        if (failed) { ++stats_.errors; WriteErr(err, cap, Caught().c_str()); }
        JS_FreeValue(ctx_, r);
        if (stretch.Outer()) Pump();
        return failed ? -2 : 0;
    }

    int32_t Enter(uint32_t entry, const uint8_t* args, uint32_t len, uint64_t now, ScarlettReplyFn reply, void* ctx, char* err, uint32_t cap) override
    {
        if (g_nested >= kMaxNested) { WriteErr(err, cap, "too many calls between resources, one inside another"); return -3; }
        now_ = now;
        Stretch stretch(clock_, setup_.slice_ms);
        if (!Room(stretch.Outer())) return NoRoom(err, cap);
        std::vector<JSValue> given;
        JSValue r = JS_EXCEPTION;
        const bool call = entry == SCARLETT_ENTRY_EXPORT || entry == SCARLETT_ENTRY_REF;
        if (Unpack(args, len, entry, given))
        {
            JSValue enter = JS_GetPropertyStr(ctx_, core_, "enter"), fn = JS_GetPropertyUint32(ctx_, enter, entry);
            r = JS_IsFunction(ctx_, fn) ? JS_Call(ctx_, fn, JS_UNDEFINED, int(given.size()), given.data()) : JS_NewArray(ctx_);
            JS_FreeValue(ctx_, fn);
            JS_FreeValue(ctx_, enter);
        }
        bool ok = !JS_IsException(r);
        std::string why = ok ? std::string() : Caught();
        if (stretch.Outer()) Pump();
        if (ok && call && given.size() == 3 && First(r) == SCARLETT_CALL_WAITING)
        {
            JS_FreeValue(ctx_, r);
            r = Core("settled", given[2]);
            if (JS_IsException(r)) { ok = false; why = Caught(); }
        }
        Bytes out;
        if (ok && !Encode(r, out, true)) { ok = false; why = Caught(); }
        JS_FreeValue(ctx_, r);
        for (JSValue v : given) JS_FreeValue(ctx_, v);
        if (!ok) { ++stats_.errors; WriteErr(err, cap, why.c_str()); return -2; }
        if (reply) reply(ctx, out.data(), uint32_t(out.size()));
        return 0;
    }

    void Tick(uint64_t now, uint32_t budgetUs, uint64_t* next) override
    {
        now_ = now;
        ++stats_.ticks;
        const uint64_t start = ScarlettSteadyUs();
        if (JS_IsJobPending(rt_)) { Stretch stretch(clock_, setup_.slice_ms); if (Room(true)) Pump(); }
        const uint32_t newest = lastTimer_;
        auto it = timers_.lower_bound(resumeFrom_);
        bool late = false;
        for (size_t left = timers_.size(); left > 0 && !timers_.empty(); --left)
        {
            if (it == timers_.end()) it = timers_.begin();
            const uint32_t id = it->first;
            if (id <= newest && it->second.due <= now)
            {
                if (budgetUs != 0 && ScarlettSteadyUs() - start >= budgetUs) { late = true; resumeFrom_ = id; break; }
                Stretch stretch(clock_, setup_.slice_ms);
                if (Room(true)) { Fire(it); Pump(); }
            }
            it = timers_.upper_bound(id);
        }
        if (!late) resumeFrom_ = 0;
        for (const auto& u : unused_) SayHold(u.first, u.second, -1);
        unused_.clear();
        if (now >= nextSweep_) { nextSweep_ = now + 5000; Sweep(); }
        *next = late || JS_IsJobPending(rt_) ? now : UINT64_MAX;
        for (const auto& t : timers_) if (t.second.due < *next) *next = t.second.due;
    }

    void Hold(uint32_t function, int32_t delta) override
    {
        const auto it = given_.find(function);
        if (it == given_.end()) return;
        it->second.held += delta;
        it->second.touched = now_;
    }

    void Stats(ScarlettResourceStats& out) const override
    {
        out = stats_;
        out.threads = uint32_t(timers_.size());
        out.functions = uint32_t(given_.size());
        out.cpu_us = clock_.usedUs;
        out.cuts = clock_.cuts;
    }

private:
    enum Kind { kOnce = 0, kAgain = 1, kTick = 2 };
    struct Timer { Kind kind = kOnce; uint64_t due = 0, every = 0; JSValue fn = JS_UNDEFINED, args = JS_UNDEFINED; };
    struct Given { JSValue fn = JS_UNDEFINED; int32_t held = 0; uint64_t touched = 0; };
    struct Keep { JsMachine* owner; uint32_t instance, ref; void* function; };

    static JsMachine& Of(JSContext* c) { return *static_cast<JsMachine*>(JS_GetContextOpaque(c)); }

    // ---------------------------------------------------------------- memory, stack and time

    bool May(size_t more)
    {
        const uint64_t all = stats_.memory_bytes + more, most = setup_.max_memory_bytes;
        // While it reads a script it gets all that it asks for, which is as much as the script is long. Between one word and the next it asks
        // whether to go on, and there it does know how to stop.
        if (g_reading > 0) return all <= 4 * most + Spare();
        // The engine does not take it well when it is left without the little that it needs to go on, or to say that there is no more. That it
        // still gets, from a part that is kept for this, and the stretch is cut the next time that it asks.
        if (all > most && (more > kLittle || all > most + Spare())) return false;
        // Few instructions can copy a lot of memory, and nobody looks at the clock meanwhile.
        if (more > kLittle && clock_.depth > 0 && (clock_.killing || clock_.Late())) { clock_.Cut(); return false; }
        return true;
    }
    uint64_t Spare() const { return (std::min)((std::max)(setup_.max_memory_bytes / 4, uint64_t(1) << 20), uint64_t(32) << 20); }
    void* Took(void* p)
    {
        stats_.memory_bytes += SizeOf(p);
        if (stats_.memory_bytes > stats_.peak_memory_bytes) stats_.peak_memory_bytes = stats_.memory_bytes;
        return p;
    }
    static void* Malloc(void* self, size_t n) { auto* m = static_cast<JsMachine*>(self); return m->May(n) ? m->Took(std::malloc(n)) : nullptr; }
    static void* Calloc(void* self, size_t count, size_t n)
    {
        auto* m = static_cast<JsMachine*>(self);
        if (n != 0 && count > SIZE_MAX / n) return nullptr;
        return m->May(count * n) ? m->Took(std::calloc(count, n)) : nullptr;
    }
    static void Free(void* self, void* p) { static_cast<JsMachine*>(self)->stats_.memory_bytes -= SizeOf(p); std::free(p); }
    static void* Realloc(void* self, void* p, size_t n)
    {
        auto* m = static_cast<JsMachine*>(self);
        const size_t before = SizeOf(p);
        if (n == 0) { Free(self, p); return nullptr; }
        if (n > before && !m->May(n - before)) return nullptr;
        void* now = std::realloc(p, n);
        if (!now) return nullptr;
        m->stats_.memory_bytes -= before;
        return m->Took(now);
    }

    int Interrupted()
    {
        if (clock_.depth == 0) return 0;
        if (stats_.memory_bytes > setup_.max_memory_bytes) { full_ = true; return 1; }
        if (!clock_.killing && !clock_.Late()) return 0;
        clock_.Cut();
        return 1;
    }

    bool Room(bool outer)
    {
        const size_t left = StackLeft();
        if (left < kLeastStack) return false;
        if (outer) { missing_.clear(); full_ = false; JS_UpdateStackTop(rt_); JS_SetMaxStackSize(rt_, (std::min)(kStack, left / 2)); }
        // What was cut for its memory may have left things that only point to each other. Not each time: when it is all in use this does not help.
        if (outer && ctx_ && stats_.memory_bytes > setup_.max_memory_bytes && now_ >= sweep_) { sweep_ = now_ + kSweepMs; JS_RunGC(rt_); }
        return true;
    }
    static int32_t NoRoom(char* err, uint32_t cap) { WriteErr(err, cap, "too many calls, one inside another"); return -3; }

    // ---------------------------------------------------------------- errors

    std::string TextOf(JSValueConst v)
    {
        size_t n = 0;
        const char* p = JS_ToCStringLen(ctx_, &n, v);
        if (!p) { JS_FreeValue(ctx_, JS_GetException(ctx_)); return "error without a text"; }
        std::string s(p, n);
        JS_FreeCString(ctx_, p);
        return s;
    }
    std::string Describe(JSValueConst e)
    {
        std::string text = clock_.killing ? kCutText : TextOf(e);
        if (full_ && !clock_.killing && text == "InternalError: interrupted") text = kFullText;
        // The engine does not say what was called. It is almost always the last name that nobody knew.
        if (!clock_.killing && !missing_.empty() && text == "TypeError: not a function") text += " (there is no '" + missing_ + "' here)";
        if (!JS_IsError(e)) return text;
        JSValue stack = JS_GetPropertyStr(ctx_, e, "stack");
        std::string where = JS_IsString(stack) ? TextOf(stack) : "";
        JS_FreeValue(ctx_, stack);
        while (!where.empty() && (where.back() == '\n' || where.back() == ' ')) where.pop_back();
        return where.empty() ? text : text + "\n" + where;
    }
    std::string Caught()
    {
        JSValue e = JS_GetException(ctx_);
        std::string text = Describe(e);
        JS_FreeValue(ctx_, e);
        return text;
    }
    void Fail(const std::string& text) { ++stats_.errors; Say(SCARLETT_LOG_ERROR, text); }
    void Say(int level, const std::string& text)
    {
        Bytes out;
        values::PutArrayHeader(out, 2);
        values::PutInt(out, level);
        values::PutString(out, text.data(), text.size());
        Tell(SCARLETT_HOST_LOG, out);
    }
    void Tell(uint32_t fn, const Bytes& out)
    {
        if (setup_.host) setup_.host(setup_.user_data, fn, out.data(), uint32_t(out.size()), [](void*, const uint8_t*, uint32_t) {}, nullptr);
    }

    static void Refused(JSContext* c, JSValueConst promise, JSValueConst reason, bool handled, void* self)
    {
        auto& list = static_cast<JsMachine*>(self)->refused_;
        if (!handled) { list.emplace_back(JS_DupValue(c, promise), JS_DupValue(c, reason)); return; }
        for (auto it = list.begin(); it != list.end(); ++it)
        {
            if (JS_VALUE_GET_PTR(it->first) != JS_VALUE_GET_PTR(promise)) continue;
            JS_FreeValue(c, it->first);
            JS_FreeValue(c, it->second);
            list.erase(it);
            return;
        }
    }

    /// The promises that are ready. Only with nothing of this machine running.
    void Pump()
    {
        JSContext* c = nullptr;
        while (JS_IsJobPending(rt_))
        {
            if (clock_.killing) break;  // the rest, in the next turn
            if (clock_.Late()) { clock_.Cut(); Fail(kCutText); break; }
            if (JS_ExecutePendingJob(rt_, &c) < 0) Fail(Caught());
        }
        const std::vector<std::pair<JSValue, JSValue>> refused = std::move(refused_);
        refused_.clear();
        for (const auto& r : refused)
        {
            Fail("in a promise: " + Describe(r.second));
            JS_FreeValue(ctx_, r.first);
            JS_FreeValue(ctx_, r.second);
        }
    }

    // ---------------------------------------------------------------- timers

    void Drop(Timer& t) { JS_FreeValue(ctx_, t.fn); JS_FreeValue(ctx_, t.args); }

    void Fire(std::map<uint32_t, Timer>::iterator it)
    {
        Timer mine = it->second;
        if (mine.kind == kOnce) timers_.erase(it);
        else
        {
            it->second.due = now_ + (std::max)(mine.every, uint64_t(1));  // never in the same turn
            JS_DupValue(ctx_, mine.fn);
            JS_DupValue(ctx_, mine.args);
        }
        std::vector<JSValue> args;
        const int64_t n = Length(mine.args);
        for (int64_t i = 0; i < n; ++i) args.push_back(JS_GetPropertyUint32(ctx_, mine.args, uint32_t(i)));
        JSValue r = JS_Call(ctx_, mine.fn, JS_UNDEFINED, int(args.size()), args.data());
        if (JS_IsException(r)) Fail(Caught());
        JS_FreeValue(ctx_, r);
        for (JSValue v : args) JS_FreeValue(ctx_, v);
        Drop(mine);
    }

    int64_t Length(JSValueConst list)
    {
        JSValue v = JS_GetPropertyStr(ctx_, list, "length");
        int64_t n = 0;
        if (JS_ToInt64(ctx_, &n, v) < 0) JS_FreeValue(ctx_, JS_GetException(ctx_));
        JS_FreeValue(ctx_, v);
        return n < 0 ? 0 : n;
    }

    // ---------------------------------------------------------------- functions given to others

    void NameOf(JSValueConst fn, uint32_t& instance, uint32_t& ref)
    {
        void* const p = JS_VALUE_GET_PTR(fn);
        if (const auto theirs = proxies_.find(p); theirs != proxies_.end()) { instance = theirs->second.first; ref = theirs->second.second; return; }
        instance = setup_.instance;
        const auto known = numbers_.find(p);
        if (known != numbers_.end()) ref = known->second;
        else
        {
            ref = kJsFunction | ++lastFunction_;
            numbers_[p] = ref;
            given_[ref].fn = JS_DupValue(ctx_, fn);
        }
        given_[ref].touched = now_;
    }

    JSValue Function(uint32_t instance, uint32_t ref)
    {
        if (instance == setup_.instance && (ref & kJsFunction) != 0)
        {
            const auto it = given_.find(ref);
            if (it == given_.end()) return JS_NULL;
            it->second.touched = now_;
            return JS_DupValue(ctx_, it->second.fn);
        }
        JSValue keep = JS_NewObjectClass(ctx_, int(keepClass_));
        if (JS_IsException(keep)) return keep;
        auto* k = new Keep{ this, instance, ref, nullptr };
        JS_SetOpaque(keep, k);
        SayHold(instance, ref, 1);
        JSValue make = JS_GetPropertyStr(ctx_, core_, "proxy");
        JSValue args[3] = { keep, JS_NewInt64(ctx_, instance), JS_NewInt64(ctx_, ref) };
        JSValue fn = JS_Call(ctx_, make, JS_UNDEFINED, 3, args);
        if (!JS_IsException(fn)) { k->function = JS_VALUE_GET_PTR(fn); proxies_[k->function] = { instance, ref }; }
        JS_FreeValue(ctx_, make);
        JS_FreeValue(ctx_, keep);
        return fn;
    }

    static void KeepGone(JSRuntime*, JSValueConst v)
    {
        auto* k = static_cast<Keep*>(JS_GetOpaque(v, JS_GetClassID(v)));
        if (!k) return;
        if (k->function) k->owner->proxies_.erase(k->function);
        if (!k->owner->closing_) k->owner->unused_.emplace_back(k->instance, k->ref);
        delete k;
    }

    void SayHold(uint32_t instance, uint32_t ref, int delta)
    {
        Bytes out;
        values::PutArrayHeader(out, 3);
        values::PutInt(out, instance); values::PutInt(out, ref); values::PutInt(out, delta);
        Tell(SCARLETT_HOST_HOLD, out);
    }

    void Sweep()
    {
        for (auto it = given_.begin(); it != given_.end();)
        {
            if (it->second.held > 0 || now_ - it->second.touched < kFunctionGraceMs) { ++it; continue; }
            numbers_.erase(JS_VALUE_GET_PTR(it->second.fn));
            JS_FreeValue(ctx_, it->second.fn);
            it = given_.erase(it);
        }
    }

    // ---------------------------------------------------------------- values

    struct Above { const void* object; const Above* outside; };

    bool Refuse(const char* why) { JS_ThrowTypeError(ctx_, "%s", why); return false; }

    /// False with an error of JavaScript waiting.
    bool Encode(JSValueConst v, Bytes& o, bool functions, int depth = 0, const Above* outside = nullptr)
    {
        if (depth > values::kMaxDepth) return Refuse("an object is nested too deep");
        if (o.size() > values::kMaxBytes) return Refuse("too much data in one message");
        if (JS_IsBool(v)) { o.push_back(JS_ToBool(ctx_, v) != 0 ? 0xC3 : 0xC2); return true; }
        if (JS_IsNumber(v))
        {
            double d = 0;
            JS_ToFloat64(ctx_, &d, v);
            if (d > -kWhole && d < kWhole && d == double(int64_t(d))) { values::PutInt(o, int64_t(d)); return true; }
            uint64_t u; std::memcpy(&u, &d, 8);
            o.push_back(0xCB); values::PutBE(o, u, 8);
            return true;
        }
        if (JS_IsBigInt(v)) { int64_t i = 0; if (JS_ToBigInt64(ctx_, &i, v) < 0) return false; values::PutInt(o, i); return true; }
        if (JS_IsString(v))
        {
            size_t n = 0;
            const char* p = JS_ToCStringLen(ctx_, &n, v);
            if (!p) return false;
            values::PutString(o, p, n);
            JS_FreeCString(ctx_, p);
            return true;
        }
        if (!JS_IsObject(v)) { o.push_back(0xC0); return true; }
        if (JS_IsFunction(ctx_, v))
        {
            if (!functions) { o.push_back(0xC0); return true; }
            if (given_.size() >= kMaxFunctions) return Refuse("too many functions given to other resources");
            uint32_t instance = 0, ref = 0;
            NameOf(v, instance, ref);
            o.push_back(0xD7); o.push_back(values::kExtFunction); values::PutLE32(o, instance); values::PutLE32(o, ref);
            return true;
        }
        if (JS_GetTypedArrayType(v) == JS_TYPED_ARRAY_UINT8)
        {
            size_t n = 0;
            const uint8_t* p = JS_GetUint8Array(ctx_, &n, v);
            if (!p && n != 0) return false;
            values::PutString(o, reinterpret_cast<const char*>(p), p ? n : 0);
            return true;
        }
        if (JS_IsDate(v))
        {
            double ms = 0;
            if (JS_ToFloat64(ctx_, &ms, v) < 0) return false;
            values::PutInt(o, ms == ms ? int64_t(ms) : 0);
            return true;
        }
        const Above here{ JS_VALUE_GET_PTR(v), outside };
        for (const Above* above = outside; above; above = above->outside)
            if (above->object == here.object) { o.push_back(0xC0); return true; }  // what is already open is not sent again
        return JS_IsArray(v) ? List(v, o, functions, depth, here) : Members(v, o, functions, depth, here);
    }

    bool List(JSValueConst v, Bytes& o, bool functions, int depth, const Above& here)
    {
        JSValue kind = JS_GetPrototype(ctx_, v);
        size_t vector = 0;
        while (vector < vectors_.size() && JS_VALUE_GET_PTR(vectors_[vector]) != JS_VALUE_GET_PTR(kind)) ++vector;
        JS_FreeValue(ctx_, kind);
        const int64_t n = Length(v);
        if (vector < vectors_.size())
        {
            const int count = vector == 0 ? 2 : vector == 1 ? 3 : 4;
            double f[4]{};
            for (int i = 0; i < count; ++i)
            {
                JSValue part = JS_GetPropertyUint32(ctx_, v, uint32_t(i));
                const int rc = JS_ToFloat64(ctx_, &f[i], part);
                JS_FreeValue(ctx_, part);
                if (rc < 0) return false;
            }
            if (count == 2) o.push_back(0xD7); else if (count == 3) { o.push_back(0xC7); o.push_back(12); } else o.push_back(0xD8);
            o.push_back(uint8_t(values::kExtVec2 + vector));
            for (int i = 0; i < count; ++i) values::PutFloat(o, f[i]);
            return true;
        }
        if (size_t(n) > values::kMaxBytes) return Refuse("too much data in one message");
        values::PutArrayHeader(o, size_t(n));
        for (int64_t i = 0; i < n; ++i)
        {
            JSValue item = JS_GetPropertyUint32(ctx_, v, uint32_t(i));
            const bool ok = !JS_IsException(item) && Encode(item, o, functions, depth + 1, &here);
            JS_FreeValue(ctx_, item);
            if (!ok) return false;
        }
        return true;
    }

    bool Members(JSValueConst v, Bytes& o, bool functions, int depth, const Above& here)
    {
        JSPropertyEnum* names = nullptr;
        uint32_t n = 0;
        if (JS_GetOwnPropertyNames(ctx_, &names, &n, v, JS_GPN_STRING_MASK | JS_GPN_ENUM_ONLY) < 0) return false;
        if (n <= 15) o.push_back(uint8_t(0x80 | n));
        else if (n <= 0xFFFF) { o.push_back(0xDE); values::PutBE(o, n, 2); }
        else { o.push_back(0xDF); values::PutBE(o, n, 4); }
        bool ok = true;
        for (uint32_t i = 0; i < n && ok; ++i)
        {
            size_t size = 0;
            const char* name = JS_AtomToCStringLen(ctx_, &size, names[i].atom);
            ok = name != nullptr;
            if (!ok) break;
            values::PutString(o, name, size);
            JS_FreeCString(ctx_, name);
            JSValue member = JS_GetProperty(ctx_, v, names[i].atom);
            ok = !JS_IsException(member) && Encode(member, o, functions, depth + 1, &here);
            JS_FreeValue(ctx_, member);
        }
        JS_FreePropertyEnum(ctx_, names, n);
        return ok;
    }

    /// MessagePack from the host. What does not hold ends in null, and the bytes never leave their buffer.
    struct Input
    {
        const uint8_t* p;
        size_t n, at = 0;
        bool functions = true;

        bool BE(int bytes, uint64_t& v)
        {
            if (n - at < size_t(bytes)) return false;
            v = 0;
            for (int i = 0; i < bytes; ++i) v = (v << 8) | p[at++];
            return true;
        }
        float Float(size_t from) const { const uint32_t u = U32(from); float f; std::memcpy(&f, &u, 4); return f; }
        uint32_t U32(size_t from) const { uint32_t u = 0; for (int i = 3; i >= 0; --i) u = (u << 8) | p[from + size_t(i)]; return u; }
        /// Number of elements of the list that starts here, or -1.
        int64_t List()
        {
            if (at >= n) return -1;
            const uint8_t b = p[at++];
            uint64_t v = 0;
            if ((b & 0xF0) == 0x90) v = b & 0x0F;
            else if (b == 0xDC) { if (!BE(2, v)) return -1; }
            else if (b == 0xDD) { if (!BE(4, v)) return -1; }
            else return -1;
            return v <= n - at ? int64_t(v) : -1;
        }
        /// The text or the bytes that start here.
        bool Text(const uint8_t*& from, size_t& size)
        {
            if (at >= n) return false;
            const uint8_t b = p[at];
            uint64_t v = 0;
            const int wide = b == 0xD9 || b == 0xC4 ? 1 : b == 0xDA || b == 0xC5 ? 2 : b == 0xDB || b == 0xC6 ? 4 : 0;
            if ((b & 0xE0) != 0xA0 && wide == 0) return false;
            ++at;
            if (wide == 0) v = b & 0x1F; else if (!BE(wide, v)) return false;
            if (n - at < v) return false;
            from = p + at; size = size_t(v);
            at += size;
            return true;
        }
    };

    static JSValue Bad() { return JS_UNINITIALIZED; }
    static bool IsBad(JSValueConst v) { return JS_VALUE_GET_TAG(v) == JS_TAG_UNINITIALIZED || JS_IsException(v); }
    JSValue Whole(int64_t v) { return double(v) > -kWhole && double(v) < kWhole ? JS_NewInt64(ctx_, v) : JS_NewBigInt64(ctx_, v); }

    /// Bad() when the bytes are not valid, or an exception.
    JSValue Decode(Input& in, int depth = 0)
    {
        if (in.at >= in.n || depth > values::kMaxDepth) return Bad();
        const uint8_t b = in.p[in.at];
        if ((b & 0xE0) == 0xA0 || (b >= 0xD9 && b <= 0xDB) || (b >= 0xC4 && b <= 0xC6))
        {
            const uint8_t* from = nullptr; size_t size = 0;
            return in.Text(from, size) ? JS_NewStringLen(ctx_, reinterpret_cast<const char*>(from), size) : Bad();
        }
        if ((b & 0xF0) == 0x90 || b == 0xDC || b == 0xDD) { const int64_t n = in.List(); return n < 0 ? Bad() : DecodeList(in, n, depth); }
        ++in.at;
        if (b <= 0x7F || b >= 0xE0) return JS_NewInt32(ctx_, int8_t(b));
        uint64_t v = 0;
        if ((b & 0xF0) == 0x80) return DecodeMap(in, b & 0x0F, depth);
        switch (b)
        {
            case 0xC0: return JS_NULL;
            case 0xC2: case 0xC3: return JS_NewBool(ctx_, b == 0xC3);
            case 0xCA: { if (!in.BE(4, v)) return Bad(); const uint32_t u = uint32_t(v); float f; std::memcpy(&f, &u, 4); return JS_NewFloat64(ctx_, f); }
            case 0xCB: { if (!in.BE(8, v)) return Bad(); double d; std::memcpy(&d, &v, 8); return JS_NewFloat64(ctx_, d); }
            case 0xCC: case 0xCD: case 0xCE: case 0xCF: return in.BE(1 << (b - 0xCC), v) ? Whole(int64_t(v)) : Bad();
            case 0xD0: case 0xD1: case 0xD2: case 0xD3:
            {
                const int bytes = 1 << (b - 0xD0), unused = 64 - 8 * bytes;
                return in.BE(bytes, v) ? Whole(int64_t(v << unused) >> unused) : Bad();
            }
            case 0xDE: return in.BE(2, v) ? DecodeMap(in, v, depth) : Bad();
            case 0xDF: return in.BE(4, v) ? DecodeMap(in, v, depth) : Bad();
            case 0xD4: case 0xD5: case 0xD6: case 0xD7: case 0xD8: return Extension(in, uint64_t(1) << (b - 0xD4));
            case 0xC7: return in.BE(1, v) ? Extension(in, v) : Bad();
            case 0xC8: return in.BE(2, v) ? Extension(in, v) : Bad();
            case 0xC9: return in.BE(4, v) ? Extension(in, v) : Bad();
            default: return Bad();
        }
    }

    JSValue DecodeList(Input& in, int64_t count, int depth)
    {
        JSValue list = JS_NewArray(ctx_);
        for (int64_t i = 0; i < count; ++i)
        {
            JSValue v = Decode(in, depth + 1);
            if (IsBad(v)) { JS_FreeValue(ctx_, list); return v; }
            if (JS_DefinePropertyValueUint32(ctx_, list, uint32_t(i), v, JS_PROP_C_W_E) < 0) { JS_FreeValue(ctx_, list); return JS_EXCEPTION; }
        }
        return list;
    }

    JSValue DecodeMap(Input& in, uint64_t count, int depth)
    {
        if ((in.n - in.at) / 2 < count) return Bad();
        JSValue map = JS_NewObject(ctx_);
        for (uint64_t i = 0; i < count; ++i)
        {
            JSValue key = Decode(in, depth + 1);
            if (IsBad(key)) { JS_FreeValue(ctx_, map); return key; }
            JSValue v = Decode(in, depth + 1);
            JSAtom name = IsBad(v) ? JS_ATOM_NULL : JS_ValueToAtom(ctx_, key);
            JS_FreeValue(ctx_, key);
            if (IsBad(v)) { JS_FreeValue(ctx_, map); return v; }
            // Defined, not assigned: a key called __proto__ is one more.
            const int rc = JS_DefinePropertyValue(ctx_, map, name, v, JS_PROP_C_W_E);
            JS_FreeAtom(ctx_, name);
            if (rc < 0) { JS_FreeValue(ctx_, map); return JS_EXCEPTION; }
        }
        return map;
    }

    JSValue Extension(Input& in, uint64_t len)
    {
        if (in.n - in.at < len + 1) return Bad();
        const uint8_t type = in.p[in.at];
        const size_t body = in.at + 1;
        in.at = body + size_t(len);
        const int count = type == values::kExtVec2 && len == 8 ? 2 : type == values::kExtVec3 && len == 12 ? 3 : (type == values::kExtVec4 || type == values::kExtQuat) && len == 16 ? 4 : 0;
        if (count != 0 && vectors_.size() == 4)
        {
            JSValue v = JS_NewArray(ctx_);
            for (int i = 0; i < count; ++i) JS_DefinePropertyValueUint32(ctx_, v, uint32_t(i), JS_NewFloat64(ctx_, in.Float(body + size_t(i) * 4)), JS_PROP_C_W_E);
            JS_SetPrototype(ctx_, v, vectors_[size_t(type - values::kExtVec2)]);
            return v;
        }
        if (type == values::kExtFunction && len == 8 && in.functions) return Function(in.U32(body), in.U32(body + 4));
        return JS_NULL;
    }

    /// The list of values of one message. Some bring packed values inside, and those are opened too:
    /// `entry` is what is entering, or with kAnswer what a call between resources gave.
    static constexpr uint32_t kAnswer = 1000, kPlain = 1001;
    bool Unpack(const uint8_t* p, size_t n, uint32_t entry, std::vector<JSValue>& out)
    {
        Input in{ p, n };
        const int64_t count = n == 0 ? 0 : in.List();
        if (count < 0 || count > 250) return Refuse("the data received is not valid");
        for (int64_t i = 0; i < count; ++i)
        {
            const auto says = [&](size_t which) { return out.size() > which && JS_ToBool(ctx_, out[which]) == 1; };
            const bool packed = entry == SCARLETT_ENTRY_EVENT ? i == 3 : entry == SCARLETT_ENTRY_EXPORT || entry == SCARLETT_ENTRY_REF ? i == 1
                : entry == SCARLETT_ENTRY_RESOLVE ? i == 2 && says(1) : entry == kAnswer && i == 1 && First(out[0]) == SCARLETT_CALL_DONE;
            JSValue v = JS_UNDEFINED;
            if (packed)
            {
                const uint8_t* from = nullptr; size_t size = 0;
                if (!in.Text(from, size)) return Refuse("the data received is not valid");
                Input inside{ from, size };
                inside.functions = entry != SCARLETT_ENTRY_EVENT || !says(2);  // what comes from the network brings no functions
                const int64_t many = size == 0 ? 0 : inside.List();
                v = many < 0 ? Bad() : DecodeList(inside, many, 0);
            }
            else v = Decode(in);
            if (JS_IsException(v)) return false;
            if (IsBad(v)) return Refuse("the data received is not valid");
            out.push_back(v);
        }
        return true;
    }

    /// A number, or the first of a list, as a whole number.
    int64_t First(JSValueConst v)
    {
        JSValue one = JS_IsArray(v) ? JS_GetPropertyUint32(ctx_, v, 0) : JS_DupValue(ctx_, v);
        int64_t n = -1;
        if (!JS_IsNumber(one) || JS_ToInt64(ctx_, &n, one) < 0) n = -1;
        JS_FreeValue(ctx_, one);
        return n;
    }

    // ---------------------------------------------------------------- what the prelude uses

    JSValue Core(const char* name, JSValueConst arg)
    {
        JSValue fn = JS_GetPropertyStr(ctx_, core_, name);
        JSValue r = JS_Call(ctx_, fn, JS_UNDEFINED, 1, &arg);
        JS_FreeValue(ctx_, fn);
        return r;
    }

    /// Everything after `first` goes. The results come in `out`; false with an error waiting.
    bool Host(uint32_t fn, JSValueConst* argv, int argc, std::vector<JSValue>& out)
    {
        Bytes send, back;
        values::PutArrayHeader(send, size_t(argc));
        for (int i = 0; i < argc; ++i) if (!Encode(argv[i], send, true)) return false;
        const uint64_t elsewhere = g_elsewhereUs;
        const int32_t rc = setup_.host ? setup_.host(setup_.user_data, fn, send.data(), uint32_t(send.size()),
            [](void* to, const uint8_t* p, uint32_t n) { static_cast<Bytes*>(to)->assign(p, p + n); }, &back) : -1;
        clock_.Lend(g_elsewhereUs - elsewhere);
        const bool call = fn == SCARLETT_HOST_CALL_EXPORT || fn == SCARLETT_HOST_CALL_REF || fn == kHostLua;
        if (!Unpack(back.data(), back.size(), rc == 0 && call ? kAnswer : kPlain, out)) return false;
        if (rc == 0) return true;
        JSValue text = out.empty() ? JS_NewString(ctx_, "the host refused the call") : JS_DupValue(ctx_, out[0]);
        JSValue error = Core("error", text);
        JS_FreeValue(ctx_, text);
        if (!JS_IsException(error)) JS_Throw(ctx_, error);
        return false;
    }

    /// host(call, ...) gives the list of the results; invoke(function, ...) gives the result, or a list when there are several.
    static JSValue JsHost(JSContext* c, JSValueConst, int argc, JSValueConst* argv, int invoke)
    {
        JsMachine& m = Of(c);
        int32_t fn = SCARLETT_HOST_INVOKE;
        if (!invoke) { if (argc < 1 || JS_ToInt32(c, &fn, argv[0]) < 0) return JS_EXCEPTION; ++argv; --argc; }
        std::vector<JSValue> got;
        JSValue r = JS_EXCEPTION;
        if (m.Host(uint32_t(fn), argv, argc, got))
        {
            if (invoke && got.empty()) return JS_UNDEFINED;
            if (invoke && got.size() == 1) return got[0];
            r = JS_NewArray(c);
            for (size_t i = 0; i < got.size(); ++i) JS_DefinePropertyValueUint32(c, r, uint32_t(i), got[i], JS_PROP_C_W_E);
            return r;
        }
        for (JSValue v : got) JS_FreeValue(c, v);
        return r;
    }
    static JSValue JsFind(JSContext* c, JSValueConst, int argc, JSValueConst* argv)
    {
        JsMachine& m = Of(c);
        std::vector<JSValue> got;
        if (argc < 1 || !m.Host(SCARLETT_HOST_FIND, argv, 1, got)) { for (JSValue v : got) JS_FreeValue(c, v); return JS_EXCEPTION; }
        return got.empty() || JS_IsNull(got[0]) ? JS_UNDEFINED : got[0];
    }
    static JSValue JsAbsent(JSContext* c, JSValueConst, int argc, JSValueConst* argv)
    {
        if (argc > 0) Of(c).missing_ = Of(c).TextOf(argv[0]);
        return JS_UNDEFINED;
    }
    static JSValue JsPack(JSContext* c, JSValueConst, int argc, JSValueConst* argv)
    {
        Bytes out;
        if (argc < 2 || !Of(c).Encode(argv[1], out, JS_ToBool(c, argv[0]) == 1)) return JS_EXCEPTION;
        return JS_NewUint8ArrayCopy(c, out.data(), out.size());
    }
    static JSValue JsTimer(JSContext* c, JSValueConst, int argc, JSValueConst* argv)
    {
        JsMachine& m = Of(c);
        int32_t kind = 0;
        double ms = 0;
        if (argc < 4 || JS_ToInt32(c, &kind, argv[0]) < 0 || JS_ToFloat64(c, &ms, argv[1]) < 0) return JS_EXCEPTION;
        if (m.timers_.size() >= kMaxTimers) return JS_ThrowRangeError(c, "too many timers (%d)", int(m.timers_.size()));
        const uint64_t wait = ms >= 1 && ms < 9e15 ? uint64_t(ms) : 1;
        const uint32_t id = ++m.lastTimer_;
        m.timers_[id] = Timer{ Kind(kind), m.now_ + wait, wait, JS_DupValue(c, argv[2]), JS_DupValue(c, argv[3]) };
        return JS_NewInt64(c, id);
    }
    static JSValue JsClear(JSContext* c, JSValueConst, int argc, JSValueConst* argv)
    {
        JsMachine& m = Of(c);
        int64_t id = 0;
        if (argc < 1 || JS_ToInt64(c, &id, argv[0]) < 0) return JS_EXCEPTION;
        const auto it = m.timers_.find(uint32_t(id));
        if (it == m.timers_.end()) return JS_UNDEFINED;
        Timer gone = it->second;
        m.timers_.erase(it);
        m.Drop(gone);
        return JS_UNDEFINED;
    }
    static JSValue JsFail(JSContext* c, JSValueConst, int argc, JSValueConst* argv)
    {
        JsMachine& m = Of(c);
        if (argc >= 2) m.Fail(m.TextOf(argv[0]) + ": " + m.Describe(argv[1]));
        return JS_UNDEFINED;
    }
    static JSValue JsDescribe(JSContext* c, JSValueConst, int argc, JSValueConst* argv)
    {
        const std::string text = argc < 1 ? "" : Of(c).Describe(argv[0]);
        return JS_NewStringLen(c, text.data(), text.size());
    }
    static JSValue JsFunctionOf(JSContext* c, JSValueConst, int argc, JSValueConst* argv)
    {
        JsMachine& m = Of(c);
        int64_t number = 0;
        if (argc < 1 || JS_ToInt64(c, &number, argv[0]) < 0) return JS_EXCEPTION;
        const auto it = m.given_.find(uint32_t(number));
        if (it == m.given_.end()) return JS_UNDEFINED;
        it->second.touched = m.now_;
        return JS_DupValue(c, it->second.fn);
    }
    static JSValue JsVectors(JSContext* c, JSValueConst, int argc, JSValueConst* argv)
    {
        JsMachine& m = Of(c);
        for (uint32_t i = 0; argc > 0 && i < 4; ++i) m.vectors_.push_back(JS_GetPropertyUint32(c, argv[0], i));
        return JS_UNDEFINED;
    }
    static JSValue JsNow(JSContext* c, JSValueConst, int, JSValueConst*) { return JS_NewInt64(c, int64_t(Of(c).now_)); }
    static JSValue JsHash(JSContext* c, JSValueConst, int argc, JSValueConst* argv)
    {
        return JS_NewInt32(c, argc < 1 ? 0 : int32_t(ScarlettJoaat(Of(c).TextOf(argv[0]).c_str())));
    }

    void MakeCore()
    {
        core_ = JS_NewObject(ctx_);
        const auto add = [&](const char* name, JSCFunction* fn, int args) { JS_SetPropertyStr(ctx_, core_, name, JS_NewCFunction(ctx_, fn, name, args)); };
        JS_SetPropertyStr(ctx_, core_, "host", JS_NewCFunctionMagic(ctx_, JsHost, "host", 1, JS_CFUNC_generic_magic, 0));
        JS_SetPropertyStr(ctx_, core_, "invoke", JS_NewCFunctionMagic(ctx_, JsHost, "invoke", 1, JS_CFUNC_generic_magic, 1));
        add("find", JsFind, 1); add("absent", JsAbsent, 1); add("pack", JsPack, 2); add("timer", JsTimer, 4); add("clear", JsClear, 1); add("fail", JsFail, 2);
        add("describe", JsDescribe, 1); add("functionOf", JsFunctionOf, 1); add("vectors", JsVectors, 1); add("now", JsNow, 0); add("hash", JsHash, 1);
        JS_SetPropertyStr(ctx_, core_, "enter", JS_NewObject(ctx_));
        JS_SetPropertyStr(ctx_, core_, "server", JS_NewBool(ctx_, setup_.is_server != 0));
        JS_SetPropertyStr(ctx_, core_, "name", JS_NewStringLen(ctx_, name_.data(), name_.size()));
    }

    const std::string name_;
    const ScarlettResourceSetup setup_;
    Clock clock_;
    JSRuntime* rt_ = nullptr;
    JSContext* ctx_ = nullptr;
    JSValue core_ = JS_UNDEFINED;
    JSClassID keepClass_ = 0;
    std::vector<JSValue> vectors_;  // what makes a list a vector of 2, 3 or 4, or a quaternion
    bool closing_ = false;
    uint64_t now_ = 0, nextSweep_ = 0;
    uint32_t lastTimer_ = 0, resumeFrom_ = 0, lastFunction_ = 0;
    std::map<uint32_t, Timer> timers_;
    std::unordered_map<uint32_t, Given> given_;
    std::unordered_map<void*, uint32_t> numbers_;                       // of the functions of given_
    std::unordered_map<void*, std::pair<uint32_t, uint32_t>> proxies_;  // functions of others, while somebody here has them
    std::vector<std::pair<uint32_t, uint32_t>> unused_;
    std::vector<std::pair<JSValue, JSValue>> refused_;                  // promises that failed and that nobody looks after
    std::string missing_;
    bool full_ = false;   // this stretch was cut for its memory
    uint64_t sweep_ = 0;  // until when the memory is not looked through again
    ScarlettResourceStats stats_{};
};
} // namespace

/// The build adds these two inside the engine. This one tells when it starts to read a script, and when it ends.
extern "C" void scarlett_js_reading(int more) { g_reading += more; }

/// The other is where a search in a long text compares the letters: there nobody looks at the clock.
/// Not zero when this stretch has had its time.
extern "C" int scarlett_js_spend(size_t steps)
{
    static thread_local size_t done = 0;
    Clock* const c = g_clock;
    if (!c || c->depth == 0) return 0;
    if (c->killing) return 1;
    done += 1 + (steps >> 4);
    if (done < 1u << 14) return 0;
    done = 0;
    if (!c->Late()) return 0;
    c->Cut();
    return 1;
}

std::unique_ptr<JsSide> scarlett::OpenJs(const char* name, const ScarlettResourceSetup& setup, uint64_t now, char* err, uint32_t cap)
{
    auto machine = std::make_unique<JsMachine>(name, setup);
    if (!machine->Open(now, err, cap)) return nullptr;
    return machine;
}
