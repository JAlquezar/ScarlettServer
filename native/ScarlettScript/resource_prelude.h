// SPDX-License-Identifier: Apache-2.0
// The part of the scripting API that is easier to say in Lua: events, exports, promises, state bags and commands.
// Function names follow FiveM so that its resources are recognised. The code is our own.
// Each text stays under 16 KB, the most that MSVC takes in one literal.
#pragma once

namespace scarlett
{
constexpr const char* kPreludeEvents = R"LUA(
local core = ...
local host, run, spawn, park, wake, current = core.host, core.run, core.spawn, core.park, core.wake, core.current
local pack, unpack, trace, cancel = core.pack, core.unpack, core.trace, core.cancel
local isServer = core.server
local LOG, EMIT, EMIT_NET, LISTEN, CALL_EXPORT, CALL_REF, RESOLVE, FIND, INVOKE = 1, 2, 3, 4, 5, 6, 7, 9, 10
local MISSING, DONE, WAITING, FAILED = 0, 1, 2, 3
local rawget, rawset, type, select, error, tostring, xpcall, pcall = rawget, rawset, type, select, error, tostring, xpcall, pcall
local tpack, tunpack = table.pack, table.unpack
local G = _G
local entry = {}
core.entry = entry

local function expect(value, kind, place, name)
    if type(value) ~= kind then error(("%s: argument %d must be a %s, not a %s"):format(name, place, kind, type(value)), 3) end
end
core.expect = expect

-- ---------------------------------------------------------------- basic

Citizen = {}

function print(...)
    local parts = tpack(...)
    for i = 1, parts.n do parts[i] = tostring(parts[i]) end
    host(LOG, 0, table.concat(parts, "\t", 1, parts.n))
end
function Citizen.Trace(text) host(LOG, 0, (tostring(text):gsub("\n$", ""))) end

function IsDuplicityVersion() return isServer end
GetGameTimer = core.now
GetHashKey = core.hash
joaat = core.hash
GetCurrentResourceName = function() return core.name end

debug = { traceback = core.traceback, getinfo = core.info }
msgpack = { pack = core.packOne, unpack = core.unpackOne }
json = { encode = core.jsonEncode, decode = core.jsonDecode }

-- Only text can be loaded: hand-made bytecode could break out of the machine.
local rawload = core.load
function load(chunk, name, _, ...)
    if select("#", ...) > 0 then return rawload(chunk, name, "t", (...)) end
    return rawload(chunk, name, "t")
end
function collectgarbage(what) return what == "count" and core.memory() or 0 end

-- ---------------------------------------------------------------- threads

function CreateThread(fn) expect(fn, "function", 1, "CreateThread"); return core.begin(0, fn) end
function Citizen.CreateThreadNow(fn) expect(fn, "function", 1, "CreateThreadNow"); return core.begin(nil, fn) end
function SetTimeout(ms, fn) expect(fn, "function", 2, "SetTimeout"); return core.begin(ms or 0, fn) end
function ClearTimeout(id) if id then cancel(id) end end
Citizen.CreateThread, Citizen.SetTimeout, Citizen.ClearTimeout, Citizen.Wait = CreateThread, SetTimeout, ClearTimeout, Wait

-- ---------------------------------------------------------------- promises

promise = {}
local Promise = {}
Promise.__index = Promise

local function settle(p, state, value)
    if p.state ~= 0 then return end
    p.state, p.value = state, value
    local waiting = p.waiting
    p.waiting = nil
    for i = 1, #waiting do
        if type(waiting[i]) == "number" then wake(waiting[i]) else spawn(0, waiting[i]) end
    end
end

function Promise:resolve(value)
    if getmetatable(value) == Promise then
        value:next(function(v) settle(self, 1, v) end, function(e) settle(self, 2, e) end)
    else settle(self, 1, value) end
    return self
end
function Promise:reject(reason) settle(self, 2, reason); return self end

function Promise:next(done, failed)
    local after = promise.new()
    local function follow()
        local fn = self.state == 1 and done or self.state == 2 and failed or nil
        if not fn then
            if self.state == 1 then after:resolve(self.value) else after:reject(self.value) end
            return
        end
        local ok, value = pcall(fn, self.value)
        if ok then after:resolve(value) else after:reject(value) end
    end
    if self.state == 0 then self.waiting[#self.waiting + 1] = follow else spawn(0, follow) end
    return after
end
Promise["catch"] = function(self, failed) return self:next(nil, failed) end

function promise.new(start)
    local p = setmetatable({ state = 0, waiting = {} }, Promise)
    if type(start) == "function" then  -- promise:new() gives itself
        local ok, err = pcall(start, function(v) p:resolve(v) end, function(e) p:reject(e) end)
        if not ok then p:reject(err) end
    end
    return p
end
function promise.all(list)
    local all, results, left = promise.new(), {}, #list
    if left == 0 then return all:resolve(results) end
    for i = 1, #list do
        list[i]:next(function(v)
            results[i], left = v, left - 1
            if left == 0 then all:resolve(results) end
        end, function(e) all:reject(e) end)
    end
    return all
end
function promise.first(list)
    local any = promise.new()
    for i = 1, #list do list[i]:next(function(v) any:resolve(v) end, function(e) any:reject(e) end) end
    return any
end

function Citizen.Await(p)
    if type(p) ~= "table" or getmetatable(p) ~= Promise then error("Await needs a promise", 2) end
    if p.state == 0 then
        local id = current()
        if not id then error("Await can only be used inside a thread", 2) end
        p.waiting[#p.waiting + 1] = id
        while p.state == 0 do park() end
    end
    if p.state == 1 then return p.value end
    error(p.value, 2)
end
Await = Citizen.Await

-- ---------------------------------------------------------------- calls between resources

local tickets = {}

local function finish(state, value, what)
    if state == DONE then return unpack(value) end
    if state == FAILED then error(value, 0) end
    if state == MISSING then error("there is no " .. what .. " (its resource may not be running)", 3) end
    local id = current()
    if not id then error(what .. " needs to wait, and it was not called from a thread", 3) end
    tickets[value] = { id = id }
    local ticket = tickets[value]
    while ticket.ok == nil do park() end
    tickets[value] = nil
    if ticket.ok then return unpack(ticket.value) end
    error(ticket.value, 0)
end

entry[4] = function(number, ok, value)
    local ticket = tickets[number]
    if not ticket then return end
    ticket.ok, ticket.value = ok, value
    wake(ticket.id)
end

-- Runs a function for somebody else. If it has to wait, the result travels later with RESOLVE.
local function answer(fn, args, ticket)
    local waiting, state, value, id = false, nil, nil, nil
    id = run(function()
        local r = tpack(xpcall(fn, trace, unpack(args)))
        local ok, out = r[1], nil
        if ok then ok, out = pcall(pack, true, tunpack(r, 2, r.n)) else out = tostring(r[2]) end
        if waiting then core.owe(id, nil); host(RESOLVE, ticket, ok, ok and out or tostring(out)) end
        state, value = ok and DONE or FAILED, ok and out or tostring(out)
    end)
    if state then return state, value end
    waiting = true
    core.owe(id, ticket)  -- if the thread dies before answering, the machine answers for it
    return WAITING
end

core.answer = answer

local exported = {}
entry[2] = function(name, args, ticket)
    local fn = exported[name]
    if fn == nil then return MISSING end
    return answer(fn, args, ticket)
end
entry[3] = function(number, args, ticket)
    local fn = core.functionOf(number)
    if fn == nil then return MISSING end
    return answer(fn, args, ticket)
end

-- A function that lives in another resource. `keep` tells its owner when nobody uses it any more.
core.proxy = function(keep, instance, number)
    return function(...)
        local _ = keep
        local state, value = host(CALL_REF, instance, number, pack(true, ...))
        return finish(state, value, "function of another resource")
    end
end

-- Some libraries do not say exports('name', fn): they answer the event that FiveM asks with, also in the name of another resource.
local lent, watching = {}, false
local function ask(resource, name)
    local key = resource .. "\0" .. name
    if not lent[key] then
        TriggerEvent(("__cfx_export_%s_%s"):format(resource, name), function(fn) lent[key] = fn end)
        if lent[key] and not watching then
            watching = true
            AddEventHandler("onResourceStop", function() lent = {} end)  -- whoever answered may be the one that stops
        end
    end
    return lent[key]
end

exports = setmetatable({}, {
    __call = function(_, name, fn)
        expect(name, "string", 1, "exports")
        exported[name] = fn
    end,
    __index = function(all, resource)
        local proxy = {}
        setmetatable(proxy, { __index = function(_, name)
            local what = ("export '%s' in resource '%s'"):format(tostring(name), tostring(resource))
            local function call(...)
                local state, value = host(CALL_EXPORT, resource, name, pack(true, ...))
                local other = state == MISSING and ask(tostring(resource), tostring(name))
                if other then return other(...) end
                return finish(state, value, what)
            end
            local fn = function(...)
                -- exports.name:Something(1), or exports.name.Something(nil, 1) with the place of "self" empty.
                local self = ...
                if self == proxy or self == nil and select("#", ...) > 1 then return call(select(2, ...)) end
                return call(...)
            end
            rawset(proxy, name, fn)
            return fn
        end })
        rawset(all, resource, proxy)
        return proxy
    end,
})

-- ---------------------------------------------------------------- events

local events, lastKey = {}, 0
core.extra = {}  -- events that get something that cannot travel as data

local function eventOf(name)
    local e = events[name]
    if not e then e = { net = false, list = {} }; events[name] = e end
    return e
end

-- For what the host tells only to this machine: nobody has to be told that it is listening.
function core.own(name, fn) eventOf(name).list[1] = { key = 0, fn = fn } end

function AddEventHandler(name, fn)
    expect(name, "string", 1, "AddEventHandler")
    expect(fn, "function", 2, "AddEventHandler")
    local list = eventOf(name).list
    lastKey = lastKey + 1
    list[#list + 1] = { key = lastKey, fn = fn }
    if #list == 1 then host(LISTEN, name, true) end
    return { key = lastKey, name = name }
end

function RemoveEventHandler(handler)
    expect(handler, "table", 1, "RemoveEventHandler")
    local list = eventOf(handler.name).list
    for i = 1, #list do
        if list[i].key == handler.key then
            table.remove(list, i)
            if #list == 0 then host(LISTEN, handler.name, false) end
            return
        end
    end
end

function RegisterNetEvent(name, fn)
    expect(name, "string", 1, "RegisterNetEvent")
    eventOf(name).net = true
    if fn then return AddEventHandler(name, fn) end
end
RegisterServerEvent = RegisterNetEvent

entry[1] = function(name, source, net, args)
    local e = events[name]
    if not e then return 0 end
    if net and not e.net then return -1 end
    local before, now, more = rawget(G, "source"), {}, not net and core.extra[name]
    for i = 1, #e.list do now[i] = e.list[i].fn end  -- a handler may add or remove others
    for i = 1, #now do
        rawset(G, "source", source)
        if more then run(now[i], more(source, core.unpackFor(net, args))) else run(now[i], core.unpackFor(net, args)) end
    end
    rawset(G, "source", before)
    return #now
end

function TriggerEvent(name, ...)
    expect(name, "string", 1, "TriggerEvent")
    return host(EMIT, name, pack(true, ...))
end
if isServer then
    function TriggerClientEvent(name, target, ...)
        expect(name, "string", 1, "TriggerClientEvent")
        host(EMIT_NET, name, math.tointeger(tonumber(target)) or error("TriggerClientEvent: argument 2 must be a player number, or -1 for everybody", 2), pack(false, ...))
    end
    function TriggerLatentClientEvent(name, target, _, ...) return TriggerClientEvent(name, target, ...) end
else
    function TriggerServerEvent(name, ...)
        expect(name, "string", 1, "TriggerServerEvent")
        host(EMIT_NET, name, 0, pack(false, ...))
    end
    function TriggerLatentServerEvent(name, _, ...) return TriggerServerEvent(name, ...) end
end
)LUA";

constexpr const char* kPreludeState = R"LUA(
local core = ...
local host, run, expect, entry = core.host, core.run, core.expect, core.entry
local FIND, INVOKE, BAG_GET, BAG_SET, BAG_WATCH, COMMAND = 9, 10, 11, 12, 13, 14
local isServer = core.server
local rawset, type, setmetatable = rawset, type, setmetatable
local G = _G

-- ---------------------------------------------------------------- state bags

local function bag(name)
    local proxy = {}
    local function set(_, key, value, replicated) return host(BAG_SET, name, key, value, replicated == true) end
    return setmetatable(proxy, {
        __index = function(_, key) if key == "set" then return set end return host(BAG_GET, name, key) end,
        -- What the server writes reaches everybody. What a client writes stays here unless it asks for it with set().
        __newindex = function(_, key, value) host(BAG_SET, name, key, value, isServer) end,
        __metatable = false,
    })
end

-- "private" is the one of a player that only that player receives, and that only the server writes.
local function holder(name, hidden)
    return setmetatable({}, { __index = function(_, k)
        if k == "state" then return bag(name()) end
        if hidden and k == "private" then return bag((name():gsub("^player", "private"))) end
    end })
end

GlobalState = bag("global")
function Player(number)
    return holder(function()
        if not isServer and number == -1 then return "player:" .. G.GetPlayerServerId(G.PlayerId()) end
        return "player:" .. math.tointeger(tonumber(number))
    end, true)
end
function Entity(handle) return holder(function() return G.GetStateBagNameForEntity(handle) end) end
if not isServer then LocalPlayer = Player(-1) end

local watchers, count, lastWatcher = {}, 0, 0
function AddStateBagChangeHandler(key, name, fn)
    expect(fn, "function", 3, "AddStateBagChangeHandler")
    lastWatcher, count = lastWatcher + 1, count + 1
    watchers[lastWatcher] = { key = key ~= "" and key or nil, bag = name ~= "" and name or nil, fn = fn }
    if count == 1 then host(BAG_WATCH, true) end
    return lastWatcher
end
function RemoveStateBagChangeHandler(cookie)
    if not watchers[cookie] then return end
    watchers[cookie], count = nil, count - 1
    if count == 0 then host(BAG_WATCH, false) end
end
entry[6] = function(name, key, value, replicated)
    local now = {}
    for _, w in pairs(watchers) do
        if (not w.key or w.key == key) and (not w.bag or w.bag == name) then now[#now + 1] = w.fn end
    end
    for i = 1, #now do run(now[i], name, key, value, 0, replicated) end
end
function GetStateBagValue(name, key) return host(BAG_GET, name, key) end
-- With five values it is the function of FiveM: the value comes packed, with how long it is.
function SetStateBagValue(name, key, value, replicated, ...)
    if select("#", ...) > 0 then value, replicated = core.unpackOne(value), (...) end
    return host(BAG_SET, name, key, value, replicated == true)
end

-- ---------------------------------------------------------------- commands

local commands = {}
function RegisterCommand(name, fn, restricted)
    expect(name, "string", 1, "RegisterCommand")
    expect(fn, "function", 2, "RegisterCommand")
    commands[name:lower()] = fn
    host(COMMAND, name, restricted == true)
end
entry[5] = function(name, source, args, line)
    local fn = commands[name:lower()]
    if not fn then return false end
    run(fn, source, args, line)
    return true
end

-- ---------------------------------------------------------------- players at the door

if isServer then
    local cards = {}
    local function door(id, name)
        local function say(what, value) return G.ScarlettDoor(id, what, value) end
        local function text(value) return value ~= nil and tostring(value) or nil end
        return name, function(reason) say("reason", text(reason)) end, {
            defer = function() say("defer") end,
            update = function(message) say("update", text(message)) end,
            done = function(reason) cards[id] = nil; say("done", text(reason)) end,
            handover = function(data) say("handover", core.jsonEncode(data)) end,
            presentCard = function(card, answered)
                cards[id] = answered
                say("card", type(card) == "table" and core.jsonEncode(card) or text(card))
            end,
        }
    end
    core.extra.playerConnecting = door
    core.own("#card", function(id, raw)
        local answered = cards[id]
        if answered then answered(core.jsonDecode(raw), raw) end
    end)
end

-- ---------------------------------------------------------------- the database

if isServer then
    local asked, last = {}, 0
    core.own("#sql", function(ticket, ok, value, columns)
        local answered = asked[ticket]
        asked[ticket] = nil
        if answered then answered(ok, value, columns) end
    end)

    -- ScarlettDb(what, sql, parameters, function(ok, value, columns) ... end [, transaction]). Without the function it waits, and
    -- gives the value and the names of the columns, or raises the error.
    function ScarlettDb(what, sql, parameters, answered, transaction)
        local wait = answered == nil and core.current() ~= nil and promise.new()
        if answered == nil and not wait then return G.ScarlettDbNow(what, sql, parameters) end
        last = last + 1
        asked[last] = answered or function(ok, value, columns)
            if ok then wait:resolve({ value, columns }) else wait:reject(value) end
        end
        G.ScarlettDbSubmit(last, transaction or 0, what, sql, parameters)
        if not wait then return end
        local got = Citizen.Await(wait)
        return got[1], got[2]
    end
end

-- ---------------------------------------------------------------- everything else comes from the host

local missing, theirs = {}, {}
setmetatable(G, {
    __metatable = false,
    __index = function(_, name)
        if type(name) ~= "string" or missing[name] then return nil end
        local number = host(FIND, name)
        if not number then missing[name] = true; return nil end
        local fn = function(...) return host(INVOKE, number, ...) end
        theirs[name] = true
        rawset(G, name, fn)
        return fn
    end,
})

-- What is written here, for the JavaScript of the same resource. Without arguments it only says whether it is there. What the host has and
-- what the scripts write are not: JavaScript asks the host itself.
entry[100] = function(name, args, ticket)
    local fn = not theirs[name] and G.rawget(G, name)
    if type(fn) ~= "function" or core.info(fn, "S").source ~= "=scarlett" then return 0 end
    if not args then return 1 end
    return core.answer(fn, args, ticket)
end

-- By its hash. FiveM needs to be told what comes back and where the game may write; here the table of functions knows it, so those
-- marks are taken away and only the arguments go.
local mark = {}
for _, name in ipairs({ "ResultAsInteger", "ResultAsFloat", "ResultAsString", "ResultAsVector", "ResultAsLong", "ResultAsObject",
    "ReturnResultAnyway", "PointerValueInt", "PointerValueFloat", "PointerValueVector", "PointerValueEntity" }) do
    Citizen[name] = function() return mark end
end
function Citizen.PointerValueIntInitialized(value) return value end
Citizen.PointerValueFloatInitialized = Citizen.PointerValueIntInitialized
local stackTrace = core.hash("FORMAT_STACK_TRACE") & 0xFFFFFFFF  -- the one that is of the engine and not of the game
function Citizen.InvokeNative(hash, ...)
    if hash == stackTrace then return core.traceback() end
    local call = G.InvokeNative
    if not call then error("the functions of the game are only for the scripts of the client", 2) end
    local args, count = {}, 0
    for i = 1, select("#", ...) do
        local value = select(i, ...)
        if value ~= mark then count = count + 1; args[count] = value end
    end
    return call(hash, table.unpack(args, 1, count))
end
)LUA";

/// Only on a client: the page of the resource, and the keys.
constexpr const char* kPreludePages = R"LUA(
local core = ...
local run, expect, entry, trace = core.run, core.expect, core.entry, core.trace
local encode, decode = core.jsonEncode, core.jsonDecode
local type, tostring, pcall, xpcall, error = type, tostring, pcall, xpcall, error
local G = _G

-- ---------------------------------------------------------------- the page

function SendNUIMessage(message) return G.SendNuiMessage(encode(message)) end
-- To the loading screen of the server. FiveM takes a text; a table is also understood.
function SendLoadingScreenMessage(message) return G.ScarlettTellLoadingScreen(type(message) == "string" and message or encode(message)) end

local answers = {}
function RegisterNUICallback(name, fn)
    expect(name, "string", 1, "RegisterNUICallback")
    expect(fn, "function", 2, "RegisterNUICallback")
    answers[name] = { fn = fn }
end
RegisterNuiCallback = RegisterNUICallback
function RegisterRawNuiCallback(name, fn)
    expect(name, "string", 1, "RegisterRawNuiCallback")
    expect(fn, "function", 2, "RegisterRawNuiCallback")
    answers[name] = { fn = fn, raw = true }
end
function UnregisterRawNuiCallback(name) answers[name] = nil end
-- The oldest way: the call arrives as an event of this name.
function RegisterNuiCallbackType(name)
    expect(name, "string", 1, "RegisterNuiCallbackType")
    if answers[name] then return end
    local event = "__cfx_nui:" .. name
    answers[name] = { fn = function(data, reply) TriggerEvent(event, data, reply) end }
end

local JSON = { ["Content-Type"] = "application/json; charset=utf-8" }
local PLAIN = { ["Content-Type"] = "text/plain; charset=utf-8" }

entry[7] = function(name, path, method, headers, body, ticket)
    local a = answers[path] or answers[name]
    if not a then return false end
    local done = false
    local function reply(status, heads, text)
        if done then return end
        done = true
        G.ScarlettAnswerPage(ticket, status, heads, text)
    end
    local data, back
    if a.raw then
        data = {
            method = method, path = "/" .. path, headers = headers, body = body,
            setDataHandler = function(fn) run(fn, body) end,  -- it is already here, whole
            setCancelHandler = function() end,
        }
        back = function(r)
            if type(r) ~= "table" then r = { body = r } end
            local text = r.body
            if type(text) == "table" then text = encode(text) end
            reply(math.tointeger(tonumber(r.status)) or 200, type(r.headers) == "table" and r.headers or PLAIN, text == nil and "" or tostring(text))
        end
    else
        data = {}
        if body ~= "" then
            local ok, value = pcall(decode, body)
            if ok and value ~= nil then data = value end
        end
        back = function(value)
            local ok, text = pcall(encode, value)
            if not ok then reply(500, JSON, "null") error(text, 2) end
            reply(200, JSON, text)
        end
    end
    run(function()
        local ok, err = xpcall(a.fn, trace, data, back)
        if not ok then reply(500, JSON, "null") error(err, 0) end
    end)
    return true
end

-- ---------------------------------------------------------------- keys without a command

local keys, numbers, last = {}, {}, 0
function RegisterRawKeymap(name, down, up, key)
    expect(name, "string", 1, "RegisterRawKeymap")
    local id = numbers[name]
    if not id then last = last + 1; id = last; numbers[name] = id end
    keys[id] = { down = down or nil, up = up or nil }
    G.ScarlettWatchKey(id, math.tointeger(tonumber(key)) or error("RegisterRawKeymap: argument 4 must be the number of a key", 2))
end
function RemapRawKeymap(name, key)
    if numbers[name] then G.ScarlettWatchKey(numbers[name], math.tointeger(tonumber(key)) or error("RemapRawKeymap: argument 2 must be the number of a key", 2)) end
end
entry[8] = function(id, pressed)
    local k = keys[id]
    local fn
    if k then if pressed then fn = k.down else fn = k.up end end
    if fn then run(fn) end
end
)LUA";
} // namespace scarlett
