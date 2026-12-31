// SPDX-License-Identifier: Apache-2.0
// How long a stretch of script may last. The Lua machine and the one of JavaScript of a resource share these rules.
#pragma once

#include "scarlett_vm_internal.h"

#include <algorithm>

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

namespace scarlett
{
// What counts is what the thread works. A computer that is busy with something else may make a stretch last longer than its limit: in a game,
// up to this many times. In the server everybody waits for it, so only a stretch that has hardly worked is waited for: less than this part of
// its limit. And there is only so much to spare, for all the stretches of a while together. The one that works without a pause is cut on time,
// also in a slow computer: a resource that blocks the server again and again is stopped before a launcher gives up waiting.
constexpr uint64_t kBusyClient = 4, kHardlyWorked = 5;
constexpr uint64_t kSpareUs = 750 * 1000, kSpareEveryUs = 10 * 1000 * 1000;
constexpr int kMaxNested = 12;           // calls from one resource to another, and back
constexpr size_t kMaxFunctions = 8192;   // given to other resources and still alive
constexpr uint64_t kFunctionGraceMs = 30000;
constexpr const char* kCutText = "the script ran for too long without a Wait and was cut";

inline thread_local uint64_t g_elsewhereUs = 0;  // spent by other machines, called from the one that is running
inline thread_local int g_nested = 0;
struct Clock;
inline thread_local Clock* g_clock = nullptr;    // the one of the machine that is running

/// What this thread has worked. While other programs have the processor it does not advance.
inline uint64_t WorkedUs()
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

/// The time of one machine.
struct Clock
{
    explicit Clock(bool isServer) : server(isServer) {}

    /// Whether this stretch has had its time. A computer that is busy with something else, as when the game loads, is not a slow script:
    /// what counts is what the thread worked, up to a limit that nobody passes.
    bool Late()
    {
        const uint64_t now = ScarlettSteadyUs();
        if (now <= deadline) return false;
        if (now > last) return true;
        const uint64_t all = WorkedUs() - before, worked = all > lent ? all - lent : 0;
        const uint64_t most = server ? limit / kHardlyWorked : limit;
        if (worked >= most) return true;
        deadline = now + (std::max)(most - worked, uint64_t(2000));
        return false;
    }
    /// What another machine or the host took, inside this stretch.
    void Lend(uint64_t us) { deadline += us; last += us; lent += us; }

    void Cut() { if (!killing) { killing = true; ++cuts; } }

    /// Until when this stretch may last, whatever the reason.
    uint64_t Last(uint64_t started)
    {
        if (!server) return started + limit * kBusyClient;
        if (spare < kSpareUs && started - spentSince > kSpareEveryUs) spare = kSpareUs;
        return started + limit + spare;
    }
    /// A stretch ended: what it took over its limit is not there for the next ones.
    void Spend(uint64_t took)
    {
        const uint64_t mine = took > lent ? took - lent : 0, over = mine > limit ? mine - limit : 0;
        if (!server || over == 0) return;
        if (spare == kSpareUs) spentSince = ScarlettSteadyUs();
        spare -= (std::min)(spare, over);
    }

    const bool server;
    uint64_t spare = kSpareUs, spentSince = 0;
    int depth = 0;
    uint32_t cuts = 0;     // stretches that lasted too long
    bool killing = false;  // this stretch was cut: nothing else of it runs
    uint64_t usedUs = 0;
    uint64_t limit = 0, deadline = 0, last = 0, before = 0, lent = 0;
};

/// One stretch of script. The limit starts again with each one, but not when a machine is entered while it is already running.
class Stretch
{
public:
    Stretch(Clock& c, uint32_t ms) : c_(c), outer_(c.depth++ == 0), started_(ScarlettSteadyUs()), elsewhere_(g_elsewhereUs), before_(g_clock)
    {
        ++g_nested;
        g_clock = &c;
        if (!outer_) return;
        c.limit = uint64_t(ms) * 1000;
        c.deadline = started_ + c.limit;
        c.last = c.Last(started_);
        c.before = WorkedUs();
        c.lent = 0;
        c.killing = false;
    }
    ~Stretch()
    {
        const uint64_t all = ScarlettSteadyUs() - started_;
        const uint64_t inside = g_elsewhereUs - elsewhere_;
        --g_nested;
        g_clock = before_;
        if (--c_.depth == 0) { c_.Spend(all); c_.usedUs += all > inside ? all - inside : 0; c_.killing = false; }
        g_elsewhereUs = elsewhere_ + all;
    }
    Stretch(const Stretch&) = delete;
    Stretch& operator=(const Stretch&) = delete;
    bool Outer() const { return outer_; }

private:
    Clock& c_;
    const bool outer_;
    const uint64_t started_, elsewhere_;
    Clock* const before_;
};
} // namespace scarlett
