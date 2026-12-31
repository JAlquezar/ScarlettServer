// SPDX-License-Identifier: Apache-2.0
// The JavaScript of a resource. It has a machine of its own beside the one of Lua, and for the host both are one resource:
// Resource, in resource_vm.cpp, shares out what comes in.
#pragma once

#include "scarlett_script_abi.h"

#include <memory>

namespace scarlett
{
/// In the number of a function that is given to others: whether it is one of JavaScript. Lua counts from 1 and never gets here.
constexpr uint32_t kJsFunction = 0x40000000;
/// Only between the two machines of a resource. To the host: name, packed arguments or nil, ticket -> state, packed results.
constexpr uint32_t kHostLua = 100;
/// The same for the Lua machine. Without arguments it only says whether there is a function of the library with that name.
constexpr uint32_t kEntryLibrary = 100;

struct JsSide
{
    virtual ~JsSide() = default;
    virtual int32_t Load(const char* file, const char* code, uint32_t len, uint64_t now, char* err, uint32_t cap) = 0;
    virtual int32_t Enter(uint32_t entry, const uint8_t* args, uint32_t len, uint64_t now, ScarlettReplyFn reply, void* ctx, char* err, uint32_t cap) = 0;
    virtual void Tick(uint64_t now, uint32_t budgetUs, uint64_t* next) = 0;
    virtual void Hold(uint32_t function, int32_t delta) = 0;
    virtual void Stats(ScarlettResourceStats& out) const = 0;
};

std::unique_ptr<JsSide> OpenJs(const char* name, const ScarlettResourceSetup& setup, uint64_t now, char* err, uint32_t cap);
} // namespace scarlett
