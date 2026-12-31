// SPDX-License-Identifier: Apache-2.0
// Version 2 of the script runtime: one Lua machine per resource, closed (no disk, processes, network, modules or bytecode)
// and with limits that a script cannot dodge: memory, threads and time, also inside pcall and inside the string library.
#ifndef SCARLETT_SCRIPT_EXPORTS
#define SCARLETT_SCRIPT_EXPORTS
#endif
#include "scarlett_vm_internal.h"
#include "resource_values.h"
#include "resource_tables.h"
#include "resource_compat.h"
#include "resource_fivem.h"
#include "resource_prelude.h"
#include "resource_time.h"

extern "C" {
#include "lualib.h"
#include "lstate.h"  // allowhook: see Machine::Cut
}

#include <map>
#include <memory>
#include <unordered_map>

#ifdef _WIN32
#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#else
#include <time.h>
#endif

using namespace scarlett;
using values::Bytes;

namespace
{
constexpr int kHookEvery = 250;
// In a game, a stretch may last this many times its limit if the thread was not working all that time. In the server never: everybody waits for it.
constexpr uint64_t kBusyClient = 4, kBusyServer = 1;
constexpr int kMaxNested = 12;           // calls from one resource to another, and back
constexpr size_t kMaxFunctions = 8192;   // given to other resources and still alive
constexpr uint64_t kFunctionGraceMs = 30000;
constexpr lua_Integer kMaxSpan = 1 << 22;  // elements that one library call may walk through
constexpr lua_Integer kMaxSort = 1 << 18;
const char kParkMark = 0, kProxies = 0, kFunctions = 0;

thread_local uint64_t g_elsewhereUs = 0;  // spent by other machines, called from the one that is running
thread_local int g_nested = 0;

/// What this thread has worked. While other programs have the processor it does not advance.
uint64_t WorkedUs()
{
#ifdef _WIN32
    FILETIME made{}, ended{}, kernel{}, user{};
    if (!GetThreadTimes(GetCurrentThread(), &made, &ended, &kernel, &user)) return ScarlettSteadyUs();
    const auto whole = [](const FILETIME& t) { return (uint64_t(t.dwHighDateTime) << 32 | t.dwLowDateTime) / 10; };
    return whole(kernel) + whole(user);
#else
    timespec t{};
    return clock_gettime(CLOCK_THREAD_CPUTIME_ID, &t) == 0 ? uint64_t(t.tv_sec) * 1000000 + uint64_t(t.tv_nsec) / 1000 : ScarlettSteadyUs();
#endif
}

struct Thread
{
    lua_State* co = nullptr;
    int anchor = LUA_NOREF;
    uint64_t wake = 0;
    bool parked = false, running = false, cancelled = false;
    lua_Integer owes = 0;  // ticket of the call that waits for this thread
};

struct Given { int anchor = LUA_NOREF; int32_t held = 0; uint64_t touched = 0; };

class Machine final : public values::FunctionBridge
{
public:
    Machine(const char* name, const ScarlettResourceSetup& setup) : name_(name ? name : ""), setup_(setup) {}
    ~Machine() override { if (L_) { closing_ = true; lua_close(L_); } }

    bool Open(char* err, uint32_t cap)
    {
        L_ = lua_newstate(Alloc, this);
        if (!L_) { WriteErr(err, cap, "not enough memory"); return false; }
        *static_cast<Machine**>(lua_getextraspace(L_)) = this;
        Slice slice(*this, setup_.load_ms);
        lua_pushcfunction(L_, Prepare);
        if (lua_pcall(L_, 0, 0, 0) == LUA_OK) return true;
        WriteErr(err, cap, lua_tostring(L_, -1));
        return false;
    }

    int32_t Load(const char* file, const char* code, uint32_t len, uint64_t now, char* err, uint32_t cap)
    {
        now_ = now;
        Slice slice(*this, setup_.load_ms);
        LoadCall call{ file, code, len };
        const uint32_t before = stats_.errors;
        if (Protected(DoLoad, &call, err, cap)) return 0;
        stats_.errors = before + 1;  // once, also when the thread had already counted it
        return -2;
    }

    int32_t Enter(uint32_t entry, const uint8_t* args, uint32_t len, uint64_t now, ScarlettReplyFn reply, void* ctx, char* err, uint32_t cap)
    {
        if (g_nested >= kMaxNested) { WriteErr(err, cap, "too many calls between resources, one inside another"); return -3; }
        now_ = now;
        Slice slice(*this, setup_.slice_ms);
        EntryCall call{ entry, args, len, reply, ctx };
        if (Protected(DoEnter, &call, err, cap)) return 0;
        ++stats_.errors;
        return -2;
    }

    void Tick(uint64_t now, uint32_t budgetUs, uint64_t* next)
    {
        now_ = now;
        ++stats_.ticks;
        const uint64_t start = ScarlettSteadyUs();
        const uint32_t newest = lastThread_;
        auto it = threads_.lower_bound(resumeFrom_);
        bool late = false;
        for (size_t left = threads_.size(); left > 0 && !threads_.empty(); --left)
        {
            if (it == threads_.end()) it = threads_.begin();
            const uint32_t id = it->first;
            Thread& t = it->second;
            if (id <= newest && !t.parked && !t.running && t.wake <= now)
            {
                if (budgetUs != 0 && ScarlettSteadyUs() - start >= budgetUs) { late = true; resumeFrom_ = id; break; }
                Slice slice(*this, setup_.slice_ms);
                Resume(id, t, L_, lua_status(t.co) == LUA_YIELD ? 0 : lua_gettop(t.co) - 1);
            }
            it = threads_.upper_bound(id);
        }
        if (!late) resumeFrom_ = 0;
        ReleaseProxies();
        if (now >= nextSweep_) { nextSweep_ = now + 5000; SweepFunctions(); }
        if (!next) return;
        *next = late ? now : UINT64_MAX;
        for (const auto& kv : threads_) if (!kv.second.parked && kv.second.wake < *next) *next = kv.second.wake;
    }

    void Hold(uint32_t function, int32_t delta)
    {
        const auto it = given_.find(function);
        if (it == given_.end()) return;
        it->second.held += delta;
        it->second.touched = now_;
    }

    void Stats(ScarlettResourceStats& out) const
    {
        out = stats_;
        out.threads = uint32_t(threads_.size());
        out.functions = uint32_t(given_.size());
    }

    static Machine* Of(lua_State* s) { return *static_cast<Machine**>(lua_getextraspace(s)); }
    static bool Owns(lua_State* s) { void* ud = nullptr; return lua_getallocf(s, &ud) == Alloc; }

    /// Called by the string library while it looks for a pattern. There the hook cannot act.
    void Spend(lua_State* s, size_t steps)
    {
        steps_ += steps;
        if (steps_ < 1u << 16) return;
        steps_ = 0;
        if (killing_ || Late()) Cut(s);
    }

    /// Whether this stretch has had its time. A computer that is busy with something else, as when the game loads, is not a slow script:
    /// what counts is what the thread worked, up to a limit that nobody passes.
    bool Late()
    {
        const uint64_t now = ScarlettSteadyUs();
        if (now <= deadline_) return false;
        if (now > lastDeadline_) return true;
        const uint64_t all = WorkedUs() - workedBefore_, worked = all > lentUs_ ? all - lentUs_ : 0;
        if (worked >= limitUs_) return true;
        deadline_ = now + (std::max)(limitUs_ - worked, uint64_t(2000));
        return false;
    }

private:
    struct LoadCall { const char* file; const char* code; uint32_t len; };
    struct EntryCall { uint32_t entry; const uint8_t* args; uint32_t len; ScarlettReplyFn reply; void* ctx; };

    /// One stretch of script. The limit starts again with each one, but not when a machine is entered while it is already running.
    struct Slice
    {
        Slice(Machine& m, uint32_t ms) : m_(m), outer_(m.depth_++ == 0), started_(ScarlettSteadyUs()), elsewhere_(g_elsewhereUs), scratch_(m.scratchUsed_)
        {
            ++g_nested;
            if (!outer_) return;
            m.limitUs_ = uint64_t(ms) * 1000;
            m.deadline_ = started_ + m.limitUs_;
            m.lastDeadline_ = started_ + m.limitUs_ * (m.setup_.is_server ? kBusyServer : kBusyClient);
            m.workedBefore_ = WorkedUs();
            m.lentUs_ = 0;
            m.killing_ = false;
            m.steps_ = 0;
        }
        ~Slice()
        {
            const uint64_t all = ScarlettSteadyUs() - started_;
            const uint64_t inside = g_elsewhereUs - elsewhere_;
            --g_nested;
            m_.scratchUsed_ = scratch_;
            if (--m_.depth_ == 0) { m_.stats_.cpu_us += all > inside ? all - inside : 0; m_.killing_ = false; }
            g_elsewhereUs = elsewhere_ + all;
        }
        Machine& m_;
        bool outer_;
        uint64_t started_, elsewhere_;
        size_t scratch_;
    };

    static void* Alloc(void* ud, void* ptr, size_t osize, size_t nsize)
    {
        auto* m = static_cast<Machine*>(ud);
        const size_t old = ptr ? osize : 0;
        if (nsize == 0) { m->stats_.memory_bytes -= old; std::free(ptr); return nullptr; }
        if (nsize > old && m->stats_.memory_bytes + (nsize - old) > m->setup_.max_memory_bytes) return nullptr;
        // Few instructions can copy a lot of memory. This stops them, because the hook only counts instructions.
        if (nsize > old + 65536 && m->depth_ > 0 && m->Late())
        {
            if (!m->killing_) { m->killing_ = true; ++m->stats_.cuts; }
            return nullptr;
        }
        void* p = std::realloc(ptr, nsize);
        if (!p) return nullptr;
        m->stats_.memory_bytes += nsize - old;
        if (m->stats_.memory_bytes > m->stats_.peak_memory_bytes) m->stats_.peak_memory_bytes = m->stats_.memory_bytes;
        return p;
    }

    [[noreturn]] void Cut(lua_State* s)
    {
        if (!killing_) { killing_ = true; ++stats_.cuts; }
        // From here on every instruction fails, so no pcall can keep the script going.
        if (lua_gethookcount(s) != 1) lua_sethook(s, Hook, LUA_MASKCOUNT, 1);
        // Lua turns hooks off while one runs, and leaves them off in a thread that dies here: its `defer` blocks would have no limit.
        s->allowhook = 1;
        luaL_error(s, "the script ran for too long without a Wait and was cut");
        std::abort();
    }

    static void Hook(lua_State* s, lua_Debug*)
    {
        Machine* m = Of(s);
        if (m->killing_ || m->Late()) m->Cut(s);
        if (lua_gethookcount(s) != kHookEvery) lua_sethook(s, Hook, LUA_MASKCOUNT, kHookEvery);
    }

    /// Buffers that survive a Lua error. Each stretch gives its own back.
    Bytes& Scratch()
    {
        if (scratchUsed_ == scratch_.size()) scratch_.push_back(std::make_unique<Bytes>());
        Bytes& b = *scratch_[scratchUsed_++];
        b.clear();
        return b;
    }

    lua_State* Base() const { return active_ ? active_ : L_; }

    /// Everything that may fail runs inside this. An error outside would end the whole program.
    bool Protected(lua_CFunction fn, void* data, char* err, uint32_t cap)
    {
        lua_State* s = Base();
        if (!lua_checkstack(s, 8)) { WriteErr(err, cap, "not enough memory"); return false; }
        lua_pushcfunction(s, fn);
        lua_pushlightuserdata(s, data);
        if (lua_pcall(s, 1, 0, 0) == LUA_OK) return true;
        WriteErr(err, cap, lua_type(s, -1) == LUA_TSTRING ? lua_tostring(s, -1) : "error without a text");
        lua_pop(s, 1);
        return false;
    }

    // ---------------------------------------------------------------- host

    static void OnReply(void* ctx, const uint8_t* mp, uint32_t len) { static_cast<Bytes*>(ctx)->assign(mp, mp + len); }

    /// Arguments: everything from `first` up. Leaves the results in their place and says how many there are.
    int Host(lua_State* s, uint32_t fn, int first)
    {
        const size_t mark = scratchUsed_;
        Bytes& out = Scratch();
        Bytes& in = Scratch();
        const int top = lua_gettop(s);
        values::PutArrayHeader(out, size_t(top - first + 1));
        for (int i = first; i <= top; ++i) values::Encode(s, i, out, this);
        lua_State* before = active_;
        active_ = s;
        const uint64_t elsewhere = g_elsewhereUs;
        const int32_t rc = setup_.host ? setup_.host(setup_.user_data, fn, out.data(), uint32_t(out.size()), OnReply, &in) : -1;
        const uint64_t lent = g_elsewhereUs - elsewhere;
        deadline_ += lent;
        lastDeadline_ += lent;
        lentUs_ += lent;
        active_ = before;
        lua_settop(s, first - 1);
        const int n = Unpack(s, in.data(), in.size(), this);
        scratchUsed_ = mark;
        if (rc == 0) return n;
        if (n == 0) lua_pushliteral(s, "the host refused the call");
        luaL_where(s, 2);  // the line of the script that called
        lua_insert(s, first);
        lua_settop(s, first + 1);
        lua_concat(s, 2);
        return lua_error(s);
    }

    static int Unpack(lua_State* s, const uint8_t* p, size_t n, values::FunctionBridge* functions)
    {
        if (n == 0) return 0;
        values::Decoder d(p, n, functions);
        const int64_t count = d.ArrayHeader();
        const int top = lua_gettop(s);
        if (count < 0 || count > 250) return luaL_error(s, "the data received is not valid");
        luaL_checkstack(s, int(count) + 4, "too many values");
        for (int64_t i = 0; i < count; ++i)
            if (!d.Push(s)) { lua_settop(s, top); return luaL_error(s, "the data received is not valid"); }
        return int(count);
    }

    static int LuaHost(lua_State* s)
    {
        const auto fn = uint32_t(luaL_checkinteger(s, 1));
        return Of(s)->Host(s, fn, 2);
    }

    void Say(int level, const char* text)
    {
        Bytes out;
        values::PutArrayHeader(out, 2);
        values::PutInt(out, level);
        values::PutString(out, text, std::strlen(text));
        if (setup_.host) setup_.host(setup_.user_data, SCARLETT_HOST_LOG, out.data(), uint32_t(out.size()), [](void*, const uint8_t*, uint32_t) {}, nullptr);
    }

    // ---------------------------------------------------------------- functions given to other resources

    void Name(lua_State* s, int idx, uint32_t& instance, uint32_t& ref) override
    {
        lua_rawgetp(s, LUA_REGISTRYINDEX, &kProxies);
        lua_pushvalue(s, idx);
        if (lua_rawget(s, -2) == LUA_TUSERDATA)
        {
            const auto* id = static_cast<const uint32_t*>(lua_touserdata(s, -1));
            instance = id[0]; ref = id[1];
            lua_pop(s, 2);
            return;
        }
        lua_pop(s, 2);
        lua_rawgetp(s, LUA_REGISTRYINDEX, &kFunctions);
        lua_pushvalue(s, idx);
        instance = setup_.instance;
        if (lua_rawget(s, -2) == LUA_TNUMBER) ref = uint32_t(lua_tointeger(s, -1));
        else
        {
            if (given_.size() >= kMaxFunctions) luaL_error(s, "too many functions given to other resources");
            ref = ++lastFunction_;
            lua_pushvalue(s, idx);
            lua_pushinteger(s, ref);
            lua_rawset(s, -4);
            lua_pushvalue(s, idx);
            const int anchor = luaL_ref(s, LUA_REGISTRYINDEX);
            given_[ref].anchor = anchor;
        }
        given_[ref].touched = now_;
        lua_pop(s, 2);
    }

    void Push(lua_State* s, uint32_t instance, uint32_t ref) override
    {
        if (instance == setup_.instance)
        {
            const auto it = given_.find(ref);
            if (it == given_.end()) lua_pushnil(s); else lua_rawgeti(s, LUA_REGISTRYINDEX, it->second.anchor);
            return;
        }
        // proxy(keep, instance, ref), and note down which function it is in case it travels again
        lua_rawgeti(s, LUA_REGISTRYINDEX, core_);
        lua_getfield(s, -1, "proxy");
        lua_remove(s, -2);
        auto* id = static_cast<uint32_t*>(lua_newuserdatauv(s, 2 * sizeof(uint32_t), 0));
        id[0] = instance; id[1] = ref;
        luaL_setmetatable(s, "scarlett.keep");
        SayHold(instance, ref, 1);
        lua_pushvalue(s, -1);
        lua_insert(s, -3);  // keep, proxy, keep
        lua_pushinteger(s, instance);
        lua_pushinteger(s, ref);
        lua_call(s, 3, 1);  // keep, function
        lua_rawgetp(s, LUA_REGISTRYINDEX, &kProxies);
        lua_pushvalue(s, -2);
        lua_pushvalue(s, -4);
        lua_rawset(s, -3);
        lua_pop(s, 1);
        lua_remove(s, -2);
    }

    void SayHold(uint32_t instance, uint32_t ref, int delta)
    {
        Bytes& out = Scratch();
        values::PutArrayHeader(out, 3);
        values::PutInt(out, instance); values::PutInt(out, ref); values::PutInt(out, delta);
        if (setup_.host) setup_.host(setup_.user_data, SCARLETT_HOST_HOLD, out.data(), uint32_t(out.size()), [](void*, const uint8_t*, uint32_t) {}, nullptr);
        --scratchUsed_;
    }

    static int KeepGone(lua_State* s)
    {
        Machine* m = Of(s);
        const auto* id = static_cast<const uint32_t*>(lua_touserdata(s, 1));
        if (!m->closing_) m->unused_.emplace_back(id[0], id[1]);
        return 0;
    }

    void ReleaseProxies()
    {
        for (const auto& u : unused_) SayHold(u.first, u.second, -1);
        unused_.clear();
    }

    void SweepFunctions()
    {
        for (auto it = given_.begin(); it != given_.end();)
        {
            if (it->second.held > 0 || now_ - it->second.touched < kFunctionGraceMs) { ++it; continue; }
            // Assigning nil to an entry that exists asks for no memory.
            lua_rawgetp(L_, LUA_REGISTRYINDEX, &kFunctions);
            lua_rawgeti(L_, LUA_REGISTRYINDEX, it->second.anchor);
            lua_pushnil(L_);
            lua_rawset(L_, -3);
            lua_pop(L_, 1);
            luaL_unref(L_, LUA_REGISTRYINDEX, it->second.anchor);
            it = given_.erase(it);
        }
    }

    // ---------------------------------------------------------------- threads

    /// The function and its arguments are on top of the stack of s.
    uint32_t AddThread(lua_State* s, int args, uint64_t wake)
    {
        if (threads_.size() >= setup_.max_threads) luaL_error(s, "too many threads (%d)", int(threads_.size()));
        lua_State* co = lua_newthread(s);
        lua_insert(s, -(args + 2));
        if (!lua_checkstack(co, args + 4)) luaL_error(s, "not enough memory for a thread");
        lua_xmove(s, co, args + 1);
        const int anchor = luaL_ref(s, LUA_REGISTRYINDEX);
        Thread& t = threads_[++lastThread_];
        t.co = co; t.anchor = anchor; t.wake = wake;
        return lastThread_;
    }

    /// True while the thread is still alive.
    bool Resume(uint32_t id, Thread& t, lua_State* from, int args)
    {
        lua_State* before = active_;
        const uint32_t beforeId = current_;
        active_ = t.co; current_ = id; t.running = true;
        int n = 0;
        const int rc = lua_resume(t.co, from, args, &n);
        active_ = before; current_ = beforeId; t.running = false;
        if (rc == LUA_YIELD && !t.cancelled)
        {
            const lua_Integer ms = n > 0 && lua_isinteger(t.co, -n) ? lua_tointeger(t.co, -n) : 0;
            t.parked = n > 0 && lua_touserdata(t.co, -n) == &kParkMark;
            t.wake = now_ + uint64_t(ms > 0 ? ms : 1);  // never in the same turn: the host repeats it while somebody is ready
            lua_pop(t.co, n);
            return true;
        }
        const lua_Integer owes = t.owes;
        if (rc != LUA_YIELD && rc != LUA_OK)
        {
            ++stats_.errors;
            struct Report { lua_State* co; Machine* m; } report{ t.co, this };
            char text[2048];
            // The message is built inside Lua and comes back as the error of a protected call.
            const bool failed = !Protected([](lua_State* s) -> int {
                auto* r = static_cast<Report*>(lua_touserdata(s, 1));
                const char* what = lua_tostring(r->co, -1);
                luaL_traceback(s, r->co, what ? what : "error without a text", 0);
                return lua_error(s);
            }, &report, text, sizeof(text));
            Say(SCARLETT_LOG_ERROR, failed ? text : "error in a thread");
        }
        lua_resetthread(t.co);
        luaL_unref(L_, LUA_REGISTRYINDEX, t.anchor);
        threads_.erase(id);
        if (owes != 0)
        {
            Bytes out;
            const char* why = "the function stopped with an error before giving its result";
            values::PutArrayHeader(out, 3);
            values::PutInt(out, owes); out.push_back(0xC2); values::PutString(out, why, std::strlen(why));
            if (setup_.host) setup_.host(setup_.user_data, SCARLETT_HOST_RESOLVE, out.data(), uint32_t(out.size()), [](void*, const uint8_t*, uint32_t) {}, nullptr);
        }
        return false;
    }

    static int LuaWait(lua_State* s)
    {
        if (!lua_isyieldable(s)) return luaL_error(s, "Wait can only be used inside a thread");
        const lua_Number ms = luaL_optnumber(s, 1, 0);
        lua_settop(s, 0);
        lua_pushinteger(s, ms > 0 && ms < 9e15 ? lua_Integer(ms) : 0);
        return lua_yield(s, 1);
    }
    static int LuaPark(lua_State* s)
    {
        lua_settop(s, 0);
        lua_pushlightuserdata(s, const_cast<char*>(&kParkMark));
        return lua_yield(s, 1);
    }
    static int LuaRun(lua_State* s)
    {
        Machine* m = Of(s);
        luaL_checktype(s, 1, LUA_TFUNCTION);
        const int args = lua_gettop(s) - 1;
        const uint32_t id = m->AddThread(s, args, m->now_);
        if (m->Resume(id, m->threads_[id], s, args)) lua_pushinteger(s, id); else lua_pushnil(s);
        return 1;
    }
    static int LuaSpawn(lua_State* s)
    {
        Machine* m = Of(s);
        const lua_Number ms = luaL_checknumber(s, 1);
        luaL_checktype(s, 2, LUA_TFUNCTION);
        lua_pushinteger(s, m->AddThread(s, lua_gettop(s) - 2, m->now_ + uint64_t(ms > 0 && ms < 9e15 ? ms : 0)));
        return 1;
    }
    static int LuaWake(lua_State* s)
    {
        Machine* m = Of(s);
        const auto it = m->threads_.find(uint32_t(luaL_checkinteger(s, 1)));
        if (it == m->threads_.end() || !it->second.parked) return 0;
        it->second.parked = false;
        it->second.wake = m->now_;
        return 0;
    }
    static int LuaCancel(lua_State* s)
    {
        Machine* m = Of(s);
        const auto it = m->threads_.find(uint32_t(luaL_checkinteger(s, 1)));
        if (it == m->threads_.end()) return 0;
        if (it->second.running) { it->second.cancelled = true; return 0; }
        const int anchor = it->second.anchor;
        m->threads_.erase(it);
        luaL_unref(s, LUA_REGISTRYINDEX, anchor);
        return 0;
    }
    static int LuaCurrent(lua_State* s)
    {
        Machine* m = Of(s);
        const auto it = m->threads_.find(m->current_);
        if (it == m->threads_.end() || it->second.co != s) return 0;  // also inside a coroutine of the script's own
        lua_pushinteger(s, m->current_);
        return 1;
    }
    static int LuaOwe(lua_State* s)
    {
        Machine* m = Of(s);
        const auto it = m->threads_.find(uint32_t(luaL_optinteger(s, 1, 0)));
        if (it != m->threads_.end()) it->second.owes = luaL_optinteger(s, 2, 0);
        return 0;
    }

    // ---------------------------------------------------------------- the rest of what the prelude uses

    static int PackFrom(lua_State* s, int first, bool functions)
    {
        Machine* m = Of(s);
        const size_t mark = m->scratchUsed_;
        Bytes& out = m->Scratch();
        const int top = lua_gettop(s);
        values::PutArrayHeader(out, size_t(top - first + 1));
        for (int i = first; i <= top; ++i) values::Encode(s, i, out, functions ? m : nullptr);
        lua_pushlstring(s, reinterpret_cast<const char*>(out.data()), out.size());
        m->scratchUsed_ = mark;
        return 1;
    }
    static int LuaPack(lua_State* s) { return PackFrom(s, 2, lua_toboolean(s, 1) != 0); }
    static int LuaUnpack(lua_State* s)
    {
        size_t n = 0; const char* p = luaL_checklstring(s, 1, &n);
        return Unpack(s, reinterpret_cast<const uint8_t*>(p), n, Of(s));
    }
    static int LuaUnpackFor(lua_State* s)
    {
        size_t n = 0; const char* p = luaL_checklstring(s, 2, &n);
        return Unpack(s, reinterpret_cast<const uint8_t*>(p), n, lua_toboolean(s, 1) ? nullptr : Of(s));
    }
    static int LuaPackOne(lua_State* s)
    {
        Machine* m = Of(s);
        luaL_checkany(s, 1);
        Bytes& out = m->Scratch();
        values::Encode(s, 1, out, nullptr);
        lua_pushlstring(s, reinterpret_cast<const char*>(out.data()), out.size());
        --m->scratchUsed_;
        return 1;
    }
    static int LuaUnpackOne(lua_State* s)
    {
        size_t n = 0; const char* p = luaL_checklstring(s, 1, &n);
        values::Decoder d(reinterpret_cast<const uint8_t*>(p), n, nullptr);
        return d.Push(s) ? 1 : luaL_error(s, "this is not valid MessagePack");
    }
    static int LuaJsonEncode(lua_State* s)
    {
        Machine* m = Of(s);
        bool indent = false;
        if (lua_istable(s, 2)) { lua_getfield(s, 2, "indent"); indent = lua_toboolean(s, -1) != 0; lua_pop(s, 1); }
        if (lua_gettop(s) == 0) lua_pushnil(s);
        Bytes& out = m->Scratch();
        values::JsonEncode(s, 1, out, indent);
        lua_pushlstring(s, reinterpret_cast<const char*>(out.data()), out.size());
        --m->scratchUsed_;
        return 1;
    }
    static int LuaJsonDecode(lua_State* s)
    {
        Machine* m = Of(s);
        if (lua_isnoneornil(s, 1)) { lua_pushnil(s); return 1; }  // what a database does not have: QBCore reads it before it asks
        size_t n = 0; const char* p = luaL_checklstring(s, 1, &n);
        values::JsonReader reader(p, n, m->Scratch());
        const int top = lua_gettop(s);
        const bool ok = reader.Read(s);
        --m->scratchUsed_;
        if (ok) return 1;
        lua_settop(s, top);
        lua_pushnil(s);
        lua_pushliteral(s, "this is not valid JSON");
        return 2;
    }
    static int LuaNow(lua_State* s) { lua_pushinteger(s, lua_Integer(Of(s)->now_)); return 1; }
    static int LuaHash(lua_State* s) { lua_pushinteger(s, int32_t(ScarlettJoaat(luaL_checkstring(s, 1)))); return 1; }
    static int LuaMemory(lua_State* s) { lua_pushnumber(s, double(Of(s)->stats_.memory_bytes) / 1024.0); return 1; }
    static int LuaTraceback(lua_State* s)
    {
        if (!lua_isnoneornil(s, 1) && lua_type(s, 1) != LUA_TSTRING) { lua_settop(s, 1); return 1; }
        luaL_traceback(s, s, lua_tostring(s, 1), int(luaL_optinteger(s, 2, 1)));
        return 1;
    }
    /// Handler of xpcall: the text of the error with the place where it happened.
    static int LuaTrace(lua_State* s)
    {
        const char* text = luaL_tolstring(s, 1, nullptr);
        luaL_traceback(s, s, text, 1);
        return 1;
    }
    static int LuaFunctionOf(lua_State* s)
    {
        Machine* m = Of(s);
        const auto it = m->given_.find(uint32_t(luaL_checkinteger(s, 1)));
        if (it == m->given_.end()) return 0;
        it->second.touched = m->now_;
        lua_rawgeti(s, LUA_REGISTRYINDEX, it->second.anchor);
        return 1;
    }

    // Library functions with a loop that the hook cannot see. The original runs once the size is known to be sensible.

    static int Original(lua_State* s)
    {
        Machine* m = Of(s);
        if (m->killing_ || m->Late()) m->Cut(s);
        const int args = lua_gettop(s);
        lua_pushvalue(s, lua_upvalueindex(1));
        lua_insert(s, 1);
        lua_call(s, args, LUA_MULTRET);
        return lua_gettop(s);
    }
    static int SafeListCall(lua_State* s)  // insert, remove
    {
        luaL_checkany(s, 1);
        const lua_Integer n = lua_type(s, 1) == LUA_TTABLE ? luaL_len(s, 1) : 0;
        if (n > kMaxSpan || n < 0) return luaL_error(s, "this table says that it has too many elements");
        return Original(s);
    }
    static int SafeSort(lua_State* s)
    {
        luaL_checktype(s, 1, LUA_TTABLE);
        if (luaL_len(s, 1) > kMaxSort) return luaL_error(s, "too many elements to sort in one go");
        return Original(s);
    }
    static int SafeMove(lua_State* s)
    {
        const lua_Integer from = luaL_checkinteger(s, 2), to = luaL_checkinteger(s, 3);
        if (to >= from && (from < -kMaxSpan || to > kMaxSpan * 2 || to - from > kMaxSpan)) return luaL_error(s, "too many elements to move");
        return Original(s);
    }
    static int SafeRep(lua_State* s)
    {
        size_t a = 0, b = 0;
        luaL_checklstring(s, 1, &a);
        const lua_Integer n = luaL_checkinteger(s, 2);
        luaL_optlstring(s, 3, "", &b);
        if (a + b == 0 || n <= 0) { lua_pushliteral(s, ""); return 1; }
        return Original(s);
    }
    static int SafeFind(lua_State* s)
    {
        size_t a = 0, b = 0;
        luaL_checklstring(s, 1, &a);
        luaL_checklstring(s, 2, &b);
        if (b > 0 && a / 64 > (size_t(1) << 26) / b) return luaL_error(s, "the text is too long to look for this in it");
        return Original(s);
    }
    static int SafeSetMetatable(lua_State* s)
    {
        if (lua_type(s, 2) == LUA_TTABLE)
        {
            // Lua runs finalizers with the hook off: nothing could stop one that never ends.
            lua_pushliteral(s, "__gc");
            if (lua_rawget(s, 2) != LUA_TNIL) return luaL_error(s, "__gc is not available");
            lua_pop(s, 1);
        }
        return Original(s);
    }

    void Guard(const char* library, const char* name, lua_CFunction fn)
    {
        if (library) lua_getglobal(L_, library); else lua_pushglobaltable(L_);
        lua_getfield(L_, -1, name);
        lua_pushcclosure(L_, fn, 1);
        lua_setfield(L_, -2, name);
        lua_pop(L_, 1);
    }

    static int Prepare(lua_State* s)
    {
        static const luaL_Reg libs[] = { { LUA_GNAME, luaopen_base }, { LUA_COLIBNAME, luaopen_coroutine }, { LUA_TABLIBNAME, luaopen_table },
            { LUA_STRLIBNAME, luaopen_string }, { LUA_MATHLIBNAME, luaopen_math }, { LUA_UTF8LIBNAME, luaopen_utf8 } };
        for (const luaL_Reg& lib : libs) { luaL_requiref(s, lib.name, lib.func, 1); lua_pop(s, 1); }
        Machine* m = Of(s);
        lua_getglobal(s, "load");  // for the prelude, which only lets text through
        const int load = lua_gettop(s);
        for (const char* name : { "dofile", "loadfile", "collectgarbage", "warn", "load" }) { lua_pushnil(s); lua_setglobal(s, name); }
        lua_getglobal(s, "string"); lua_pushnil(s); lua_setfield(s, -2, "dump"); lua_pushnil(s); lua_setfield(s, -2, "blob"); lua_pop(s, 1);
        m->Guard("table", "insert", SafeListCall);
        m->Guard("table", "remove", SafeListCall);
        m->Guard("table", "move", SafeMove);
        m->Guard("table", "sort", SafeSort);
        lua_getglobal(s, "table");
        lua_pushcfunction(s, tables::Clone); lua_setfield(s, -2, "clone");
        lua_pushcfunction(s, tables::Wipe); lua_setfield(s, -2, "wipe");
        lua_pop(s, 1);
        // A field that a vector does not have is nil, as in a table: there are resources that look for the w of one of three.
        const lua_Float4 none{ 0, 0, 0, 0 };
        lua_pushvector(s, none, LUA_VVECTOR3);
        lua_newtable(s);
        lua_pushcfunction(s, [](lua_State*) { return 0; }); lua_setfield(s, -2, "__index");
        lua_setmetatable(s, -2);
        lua_pop(s, 1);
        m->Guard("string", "rep", SafeRep);
        m->Guard("string", "find", SafeFind);
        m->Guard(nullptr, "setmetatable", SafeSetMetatable);
        OpenTime(s);

        luaL_newmetatable(s, "scarlett.keep");
        lua_pushcfunction(s, KeepGone);
        lua_setfield(s, -2, "__gc");
        lua_pop(s, 1);
        lua_newtable(s);  // function -> keep, without holding either of them
        lua_newtable(s);
        lua_pushliteral(s, "k");
        lua_setfield(s, -2, "__mode");
        lua_setmetatable(s, -2);
        lua_rawsetp(s, LUA_REGISTRYINDEX, &kProxies);
        lua_newtable(s);
        lua_rawsetp(s, LUA_REGISTRYINDEX, &kFunctions);

        static const luaL_Reg core[] = {
            { "host", LuaHost }, { "run", LuaRun }, { "spawn", LuaSpawn }, { "park", LuaPark }, { "wake", LuaWake }, { "cancel", LuaCancel },
            { "current", LuaCurrent }, { "owe", LuaOwe }, { "pack", LuaPack }, { "unpack", LuaUnpack }, { "unpackFor", LuaUnpackFor },
            { "packOne", LuaPackOne }, { "unpackOne", LuaUnpackOne }, { "jsonEncode", LuaJsonEncode }, { "jsonDecode", LuaJsonDecode },
            { "now", LuaNow }, { "hash", LuaHash }, { "memory", LuaMemory }, { "traceback", LuaTraceback }, { "trace", LuaTrace }, { "info", tables::Info },
            { "functionOf", LuaFunctionOf }, { nullptr, nullptr } };
        luaL_newlib(s, core);
        lua_pushvalue(s, load); lua_setfield(s, -2, "load");
        lua_pushboolean(s, m->setup_.is_server != 0); lua_setfield(s, -2, "server");
        lua_pushstring(s, m->name_.c_str()); lua_setfield(s, -2, "name");
        lua_pushvalue(s, -1);
        m->core_ = luaL_ref(s, LUA_REGISTRYINDEX);
        lua_pushcfunction(s, LuaWait); lua_setglobal(s, "Wait");
        lua_sethook(s, Hook, LUA_MASKCOUNT, kHookEvery);  // every coroutine made from here on inherits it
        lua_sethook(m->L_, Hook, LUA_MASKCOUNT, kHookEvery);
        for (const char* part : { kPreludeEvents, kPreludeState, kPreludeCalls, kPreludeWorld, m->setup_.is_server != 0 ? "" : kPreludePages, m->setup_.is_server != 0 ? "" : kPreludeClient, m->setup_.is_server != 0 ? "" : kPreludeFiveM })
        {
            if (luaL_loadbufferx(s, part, std::strlen(part), "=scarlett", "t") != LUA_OK) return lua_error(s);
            lua_pushvalue(s, -2);
            lua_call(s, 1, 0);
        }
        return 0;
    }

    static int DoLoad(lua_State* s)
    {
        const auto* call = static_cast<const LoadCall*>(lua_touserdata(s, 1));
        Machine* m = Of(s);
        lua_pushfstring(s, "@%s", call->file ? call->file : "script");
        if (luaL_loadbufferx(s, call->code ? call->code : "", call->len, lua_tostring(s, -1), "t") != LUA_OK) return lua_error(s);
        const uint32_t errors = m->stats_.errors;
        const uint32_t id = m->AddThread(s, 0, m->now_);
        m->Resume(id, m->threads_[id], s, 0);
        // The details are already in the log.
        return m->stats_.errors != errors ? luaL_error(s, "%s did not finish loading", call->file ? call->file : "script") : 0;
    }

    static int DoEnter(lua_State* s)
    {
        const auto* call = static_cast<const EntryCall*>(lua_touserdata(s, 1));
        Machine* m = Of(s);
        lua_rawgeti(s, LUA_REGISTRYINDEX, m->core_);
        lua_getfield(s, -1, "entry");
        if (lua_rawgeti(s, -1, lua_Integer(call->entry)) != LUA_TFUNCTION) return luaL_error(s, "unknown entry %d", int(call->entry));
        const int fn = lua_gettop(s);
        const int args = Unpack(s, call->args, call->len, m);
        lua_call(s, args, LUA_MULTRET);
        if (!call->reply) return 0;
        const size_t mark = m->scratchUsed_;
        Bytes& out = m->Scratch();
        const int top = lua_gettop(s);
        values::PutArrayHeader(out, size_t(top - fn + 1));
        for (int i = fn; i <= top; ++i) values::Encode(s, i, out, m);
        call->reply(call->ctx, out.data(), uint32_t(out.size()));
        m->scratchUsed_ = mark;
        return 0;
    }

    std::string name_;
    ScarlettResourceSetup setup_;
    lua_State* L_ = nullptr;
    lua_State* active_ = nullptr;  // innermost state that is running, while something is
    int core_ = LUA_NOREF;
    bool killing_ = false, closing_ = false;
    int depth_ = 0;
    size_t steps_ = 0;
    uint64_t limitUs_ = 0, lastDeadline_ = 0, workedBefore_ = 0, lentUs_ = 0;
    uint64_t deadline_ = 0, now_ = 0, nextSweep_ = 0;
    uint32_t lastThread_ = 0, current_ = 0, resumeFrom_ = 0, lastFunction_ = 0;
    std::map<uint32_t, Thread> threads_;
    std::unordered_map<uint32_t, Given> given_;
    std::vector<std::pair<uint32_t, uint32_t>> unused_;
    std::vector<std::unique_ptr<Bytes>> scratch_;
    size_t scratchUsed_ = 0;
    ScarlettResourceStats stats_{};
};
} // namespace

extern "C" {

/// The build adds a call to this one inside the pattern functions of the string library.
void scarlett_spend(lua_State* s, size_t steps)
{
    if (Machine::Owns(s)) Machine::Of(s)->Spend(s, steps);
}

SCARLETT_SCRIPT_API uint32_t scarlett_resource_abi(void) { return SCARLETT_RESOURCE_ABI_VERSION; }

SCARLETT_SCRIPT_API void* scarlett_resource_create(const char* name, const ScarlettResourceSetup* setup, char* err, uint32_t cap)
{
    if (!setup || setup->struct_size != sizeof(ScarlettResourceSetup)) { WriteErr(err, cap, "the host was built for another version"); return nullptr; }
    try
    {
        auto machine = std::make_unique<Machine>(name, *setup);
        return machine->Open(err, cap) ? machine.release() : nullptr;
    }
    catch (...) { WriteErr(err, cap, "not enough memory"); return nullptr; }
}

SCARLETT_SCRIPT_API void scarlett_resource_destroy(void* vm) { delete static_cast<Machine*>(vm); }

SCARLETT_SCRIPT_API int32_t scarlett_resource_load(void* vm, const char* file, const char* code, uint32_t len, uint64_t now, char* err, uint32_t cap)
{
    return vm ? static_cast<Machine*>(vm)->Load(file, code, len, now, err, cap) : -1;
}

SCARLETT_SCRIPT_API int32_t scarlett_resource_tick(void* vm, uint64_t now, uint32_t budgetUs, uint64_t* next)
{
    if (!vm) return -1;
    static_cast<Machine*>(vm)->Tick(now, budgetUs, next);
    return 0;
}

SCARLETT_SCRIPT_API int32_t scarlett_resource_enter(void* vm, uint32_t entry, const uint8_t* args, uint32_t len, uint64_t now,
    ScarlettReplyFn reply, void* ctx, char* err, uint32_t cap)
{
    return vm ? static_cast<Machine*>(vm)->Enter(entry, args, len, now, reply, ctx, err, cap) : -1;
}

SCARLETT_SCRIPT_API void scarlett_resource_hold(void* vm, uint32_t function, int32_t delta) { if (vm) static_cast<Machine*>(vm)->Hold(function, delta); }

SCARLETT_SCRIPT_API int32_t scarlett_resource_stats(void* vm, ScarlettResourceStats* out)
{
    if (!vm || !out) return -1;
    static_cast<Machine*>(vm)->Stats(*out);
    return 0;
}

} // extern "C"
