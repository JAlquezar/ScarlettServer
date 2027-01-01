// SPDX-License-Identifier: Apache-2.0
// The part of the scripting API that is built on the rest of it: requests with an answer, settings that change, zones, the web and
// the names that the resources of FiveM and VI-MP call without needing what is behind them. The code is our own.
// Each text stays under 16 KB, the most that MSVC takes in one literal.
#pragma once

namespace scarlett
{
constexpr const char* kPreludeCalls = R"LUA(
local core = ...
local run, expect, trace, current = core.run, core.expect, core.trace, core.current
local isServer = core.server
local type, tostring, tonumber, error, xpcall, select = type, tostring, tonumber, error, xpcall, select
local tpack, tunpack = table.pack, table.unpack
local G = _G

-- ---------------------------------------------------------------- requests with an answer

local ASK, REPLY = "__scarlett_ask:" .. core.name, "__scarlett_reply:" .. core.name
local MOST_WAITING, MOST_RUNNING, LONGEST = 1024, 64, 0x7FFFFFFF
local handlers, asked, count, lastTicket, windows, busy, opened = {}, {}, 0, 0, {}, {}, false

local function send(event, target, ...)
    if isServer then G.TriggerClientEvent(event, target, ...) else G.TriggerServerEvent(event, ...) end
end

local function settle(ticket, ...)
    local a = asked[ticket]
    if not a then return end
    asked[ticket], count = nil, count - 1
    if a.timer then ClearTimeout(a.timer) end
    run(a.fn, ...)
end

local function attend(name, ticket, ...)
    local who = isServer and G.source or 0
    local function say(state, ...) send(REPLY, who, ticket, state, ...) end
    local fn = type(name) == "string" and handlers[name]
    if not fn then return say("not_found") end
    if (busy[who] or 0) >= MOST_RUNNING then return say("busy") end
    busy[who] = (busy[who] or 0) + 1
    local r
    if isServer then r = tpack(xpcall(fn, trace, who, ...)) else r = tpack(xpcall(fn, trace, ...)) end
    busy[who] = busy[who] and busy[who] > 1 and busy[who] - 1 or nil
    if r[1] and pcall(say, "ok", tunpack(r, 2, r.n)) then return end
    say("handler_error")
    error(r[1] and ("callback '" .. name .. "' gave something that cannot travel") or r[2], 0)
end

local function open()
    if opened then return end
    opened = true
    RegisterNetEvent(ASK, attend)
    RegisterNetEvent(REPLY, function(ticket, state, ...)
        local a = asked[ticket]
        if not a or isServer and a.target ~= G.source then return end  -- nobody answers for another
        if state == "ok" then settle(ticket, ...) else settle(ticket, nil, tostring(state)) end
    end)
    if not isServer then return end
    AddEventHandler("playerDropped", function()
        local gone, left = G.source, {}
        for ticket, a in pairs(asked) do if a.target == gone then left[#left + 1] = ticket end end
        for i = 1, #left do settle(left[i], nil, "disconnected") end
        windows[gone], busy[gone] = nil, nil
    end)
end

local function register(name, fn, how)
    expect(name, "string", 1, how)
    expect(fn, "function", 2, how)
    if #name == 0 or #name > 128 then error(how .. ": the name must have from 1 to 128 bytes", 3) end
    if handlers[name] then error(("%s: '%s' is already registered"):format(how, name), 3) end
    handlers[name] = fn
    open()
end

local function whole(value, least, what, how)
    local n = math.tointeger(value)
    if not n or n < least or n > LONGEST then error(("%s: %s must be a whole number from %d to %d"):format(how, what, least, LONGEST), 4) end
    return n
end

local function request(how, what, target, fn, ...)
    local name, timeout, cooldown = what, nil, 0
    if type(what) == "table" then
        name = what.name
        if what.timeout ~= nil then timeout = whole(what.timeout, 1, "timeout", how) end
        if what.cooldown ~= nil then cooldown = whole(what.cooldown, 0, "cooldown", how) end
    end
    if type(name) ~= "string" or #name == 0 or #name > 128 then error(how .. ": argument 1 must be the name of a callback, or a table with it", 3) end
    if isServer then
        target = math.tointeger(tonumber(target))
        if not target or target < 1 then error(how .. ": argument 2 must be the number of one player", 3) end
    end
    open()
    if isServer and not G.DoesPlayerExist(target) then return SetTimeout(0, function() fn(nil, "disconnected") end) end
    local now, mine = GetGameTimer(), windows[target]
    if cooldown > 0 then
        if mine and mine[name] and now < mine[name] then return SetTimeout(0, function() fn(nil, "cooldown") end) end
        if not mine then mine = {}; windows[target] = mine end
        mine[name] = now + cooldown
    end
    if count >= MOST_WAITING then error(how .. ": too many requests are waiting for an answer", 3) end
    if not timeout then
        for _, setting in ipairs({ "scarlett_callback_timeout_ms", "vimp_callback_timeout_ms" }) do
            local set = math.tointeger(tonumber(G.GetConvar(setting, "")))
            if set and set > 0 and set <= LONGEST then timeout = set; break end
        end
    end
    lastTicket, count = lastTicket + 1, count + 1
    local ticket = lastTicket
    asked[ticket] = { target = target, fn = fn, timer = SetTimeout(timeout or 5000, function()
        if asked[ticket] then asked[ticket].timer = nil end
        settle(ticket, nil, "timeout")
    end) }
    send(ASK, target, name, ticket, ...)
end

local function waitFor(how, what, target, ...)
    if not current() then error(how .. " needs to wait: call it from a thread", 3) end
    local answer = promise.new()
    request(how, what, target, function(...) answer:resolve(tpack(...)) end, ...)
    local r = Citizen.Await(answer)
    return tunpack(r, 1, r.n)
end

if isServer then
    function RegisterServerCallback(name, fn) register(name, fn, "RegisterServerCallback") end
    function TriggerClientCallback(name, target, fn, ...)
        expect(fn, "function", 3, "TriggerClientCallback")
        request("TriggerClientCallback", name, target, fn, ...)
    end
    function TriggerClientCallbackAwait(name, target, ...) return waitFor("TriggerClientCallbackAwait", name, target, ...) end
else
    function RegisterClientCallback(name, fn) register(name, fn, "RegisterClientCallback") end
    function TriggerServerCallback(name, fn, ...)
        expect(fn, "function", 2, "TriggerServerCallback")
        request("TriggerServerCallback", name, 0, fn, ...)
    end
    function TriggerServerCallbackAwait(name, ...) return waitFor("TriggerServerCallbackAwait", name, 0, ...) end
end

-- ---------------------------------------------------------------- settings

function GetConvarBool(name, default)
    local value = G.GetConvar(name, "")
    if value == "" then return default == true end
    value = value:lower()
    return value == "true" or value == "on" or value == "yes" or (tonumber(value) or 0) ~= 0
end
function GetConvarFloat(name, default) return tonumber(G.GetConvar(name, "")) or default or 0.0 end

local watching, lastWatch = {}, 0
core.own("#convar", function(name)
    for _, w in pairs(watching) do
        local start = w.filter:match("^(.*)%*$")
        if start and name:lower():sub(1, #start) == start or not start and name:lower() == w.filter then run(w.fn, name, nil) end
    end
end)
function AddConvarChangeListener(filter, fn)
    expect(fn, "function", 2, "AddConvarChangeListener")
    lastWatch = lastWatch + 1
    watching[lastWatch] = { filter = filter and tostring(filter):lower() or "*", fn = fn }
    G.ScarlettWatchConvars(true)
    return lastWatch
end
function RemoveConvarChangeListener(cookie)
    watching[cookie] = nil
    if not next(watching) then G.ScarlettWatchConvars(false) end
end

-- ---------------------------------------------------------------- the same with another name

AddNetEventHandler = RegisterNetEvent
CreateThreadNow = Citizen.CreateThreadNow
msgpack.pack_args = function(...) return core.pack(true, ...) end
msgpack.unpack_args = core.unpack

-- Already packed by whoever calls: a list with the arguments.
function TriggerEventInternal(name, packed) return TriggerEvent(name, core.unpack(packed)) end
if isServer then
    function TriggerClientEventInternal(name, target, packed) return TriggerClientEvent(name, target, core.unpack(packed)) end
    TriggerLatentClientEventInternal = TriggerClientEventInternal
else
    function TriggerServerEventInternal(name, packed) return TriggerServerEvent(name, core.unpack(packed)) end
    TriggerLatentServerEventInternal = TriggerServerEventInternal
end

function RconPrint(text) Citizen.Trace(text) end
function RconLog(what) Citizen.Trace(type(what) == "table" and json.encode(what) or what) end
function FormatStackTrace() return core.traceback() end

function StateBagHasKey(name, key) return GetStateBagValue(name, key) ~= nil end
function EnsureEntityStateBag() end  -- here they exist as soon as somebody writes in them
function GetEntityHandleFromStateBagName(name) return G.GetEntityFromStateBagName(name) end
function GetEntityStateBagNameFromHandle(entity) if G.DoesEntityExist(entity) then return G.GetStateBagNameForEntity(entity) end end

-- Every write is already saved when the call returns, or goes in the next one.
function SetResourceKvpNoSync(key, value) return G.SetResourceKvp(key, value) end
function SetResourceKvpIntNoSync(key, value) return G.SetResourceKvpInt(key, value) end
function SetResourceKvpFloatNoSync(key, value) return G.SetResourceKvpFloat(key, value) end
function DeleteResourceKvpNoSync(key) return G.DeleteResourceKvp(key) end
function FlushResourceKvp() end

-- ---------------------------------------------------------------- what does not exist here, with the answer that says so

local function nothing() end
for _, name in ipairs({ "RegisterResourceAsEventHandler", "ScheduleResourceTick", "ProfilerEnterScope", "ProfilerExitScope",
    "EnableEnhancedHostSupport", "FlagServerAsPrivate", "LoadPlayerCommerceData", "LoadPlayerCommerceDataExt", "RequestPlayerCommerceSession",
    "DeleteFunctionReference", "GetPlayerToken" }) do G[name] = nothing end
local function no() return false end
for _, name in ipairs({ "ProfilerIsRecording", "CanPlayerStartCommerceSession", "DoesPlayerOwnSku", "DoesPlayerOwnSkuExt",
    "IsPlayerCommerceInfoLoaded", "IsPlayerCommerceInfoLoadedExt" }) do G[name] = no end
function DuplicateFunctionReference(reference) return reference end
function GetNumPlayerTokens() return 0 end
function GetPlayerTokens() return {} end
function GetInstanceId() return 0 end
function GetHostId() return "0" end
function IsScarlett() return true end
function GetGameName() return "fivem" end  -- what the resources of FiveM compare with, so that they do not stop
-- VI-MP's own names say more than its units, but a resource that asks is choosing between its way and the one of FiveM.
function IsVimp() return G.ScarlettDialect() == "gta6" end
)LUA";

constexpr const char* kPreludeWorld = R"LUA(
local core = ...
local run, expect, trace, entry = core.run, core.expect, core.trace, core.entry
local isServer = core.server
local type, tostring, error, xpcall = type, tostring, error, xpcall
local G = _G

-- ---------------------------------------------------------------- zones

-- The numbers that the game gives to what may enter in one: a player, a person of the game and any vehicle.
local PLAYER, PERSON, VEHICLE, TYPES = 11, 6, 0, 13
local EVERY_MS = isServer and 200 or 100
local shapes, lastShape, checking = {}, 0, false

local function place(x, ...)
    if type(x) == "vector3" then return x.x, x.y, x.z, ... end
    return x, ...
end

local inside = {
    Circle = function(s, x, y) local dx, dy = x - s[1], y - s[2]; return dx * dx + dy * dy <= s[3] * s[3] end,
    Sphere = function(s, x, y, z) local dx, dy, dz = x - s[1], y - s[2], z - s[3]; return dx * dx + dy * dy + dz * dz <= s[4] * s[4] end,
    Cylinder = function(s, x, y, z)
        local dx, dy = x - s[1], y - s[2]
        return dx * dx + dy * dy <= s[4] * s[4] and math.abs(z - s[3]) <= s[5] / 2
    end,
    Cuboid = function(s, x, y, z) return math.abs(x - s[1]) <= s[4] / 2 and math.abs(y - s[2]) <= s[5] / 2 and math.abs(z - s[3]) <= s[6] / 2 end,
    -- Its depth goes the way that somebody with that heading looks.
    Rectangle = function(s, x, y)
        local dx, dy = x - s[1], y - s[2]
        return math.abs(dx * s.cos + dy * s.sin) <= s[4] / 2 and math.abs(dy * s.cos - dx * s.sin) <= s[5] / 2
    end,
    Polygon = function(s, x, y, z)
        if z < s[1] or z > s[2] then return false end
        local p, within = s.points, false
        local bx, by = p[#p - 1], p[#p]
        for i = 1, #p, 2 do
            local ax, ay = p[i], p[i + 1]
            if (ay > y) ~= (by > y) and x < (bx - ax) * (y - ay) / (by - ay) + ax then within = not within end
            bx, by = ax, ay
        end
        return within
    end,
}

local function tell(what, entity, number)
    entry[1](what, "", false, core.pack(true, entity, number))  -- only here: the numbers of the zones are of each resource
end

local function check()
    local list, changes = G.ScarlettEntitiesNow(), {}
    for number, s in pairs(shapes) do
        local before, now, within = s.there, {}, s.within
        for i = 1, #list, 5 do
            local id, kind = list[i], list[i + 1]
            if not s.off[kind] and within(s, list[i + 2], list[i + 3], list[i + 4]) then
                now[id] = true
                if not before[id] then changes[#changes + 1] = { "onColshapeEnter", id, number } end
            end
        end
        for id in pairs(before) do if not now[id] then changes[#changes + 1] = { "onColshapeExit", id, number } end end
        s.there = now
    end
    for i = 1, #changes do
        local c = changes[i]
        if shapes[c[3]] then tell(c[1], c[2], c[3]) end
    end
end

local function add(kind, sizes, ...)
    local s = { ... }
    for i = 1, sizes do
        s[i] = tonumber(s[i])
        if not s[i] or s[i] ~= s[i] then error(("CreateColshape%s: argument %d must be a number"):format(kind, i), 3) end
    end
    s.kind, s.within, s.off, s.there, s.sizes = kind, inside[kind], {}, {}, sizes
    lastShape = lastShape + 1
    shapes[lastShape] = s
    if not checking then
        checking = true
        CreateThread(function()
            while next(shapes) do check(); Wait(EVERY_MS) end
            checking = false
        end)
    end
    return lastShape, s
end

function CreateColshapeCircle(x, y, radius)
    if type(x) == "vector3" then x, y, radius = x.x, x.y, y end
    return (add("Circle", 3, x, y, radius))
end
function CreateColshapeSphere(...) return (add("Sphere", 4, place(...))) end
function CreateColshapeCylinder(...) return (add("Cylinder", 5, place(...))) end
function CreateColshapeCuboid(...) return (add("Cuboid", 6, place(...))) end
function CreateColshapeRectangle(...)
    local number, s = add("Rectangle", 6, place(...))
    local turn = G.ScarlettDialect() == "gta6" and s[6] or math.rad(s[6])
    s.cos, s.sin = math.cos(turn), math.sin(turn)
    return number
end
function CreateColshapePolygon(low, high, points)
    expect(points, "table", 3, "CreateColshapePolygon")
    if #points < 6 or #points % 2 ~= 0 then error("CreateColshapePolygon: argument 3 must have x and y of three points or more", 2) end
    local copy = {}
    for i = 1, #points do copy[i] = tonumber(points[i]) or error("CreateColshapePolygon: argument 3 must only have numbers", 2) end
    local number, s = add("Polygon", 2, low, high)
    s.points = copy
    return number
end
function DeleteColshape(shape) shapes[shape] = nil end
function DoesColshapeExist(shape) return shapes[shape] ~= nil end
for kind in pairs(inside) do
    G["IsColshape" .. kind] = function(shape) return shapes[shape] ~= nil and shapes[shape].kind == kind end
    G["GetColshape" .. kind .. "Data"] = function(shape)
        local s = shapes[shape]
        if not s or s.kind ~= kind then return false end
        return true, table.unpack(s, 1, s.sizes)
    end
end
function IsPointInsideColshape(shape, ...)
    local s = shapes[shape]
    return s ~= nil and s:within(place(...))
end
function SetColshapeEntityType(shape, kind, on)
    if shapes[shape] and math.tointeger(kind) and kind >= 0 and kind <= TYPES then shapes[shape].off[math.tointeger(kind)] = not on or nil end
end
function IsColshapeEntityTypeSet(shape, kind) return shapes[shape] ~= nil and not shapes[shape].off[kind] end

-- Always the nearest first.
function GetEntitiesInRadius(...)
    local x, y, z, radius, what, _, models = place(...)
    local list, found, wanted = G.ScarlettEntitiesNow(), {}, nil
    if type(models) == "table" and next(models) then
        wanted = {}
        for _, model in pairs(models) do wanted[model] = true end
    end
    for i = 1, #list, 5 do
        local vehicle = list[i + 1] == VEHICLE
        if what == 1 and not vehicle or what == 2 and vehicle then
            local dx, dy, dz = list[i + 2] - x, list[i + 3] - y, list[i + 4] - z
            local far = dx * dx + dy * dy + dz * dz
            if far <= radius * radius and (not wanted or wanted[G.GetEntityModel(list[i])]) then found[#found + 1] = { far, list[i] } end
        end
    end
    table.sort(found, function(a, b) return a[1] < b[1] end)
    for i = 1, #found do found[i] = found[i][2] end
    return found
end

local pools = { CPed = function(kind) return kind ~= VEHICLE end, CVehicle = function(kind) return kind == VEHICLE end }
function GetGamePool(name)
    if name == "CObject" and not isServer then return G.ScarlettObjectsNow() end
    local wanted, out = pools[name], {}
    if not wanted then return out end
    local list = G.ScarlettEntitiesNow()
    for i = 1, #list, 5 do if wanted(list[i + 1]) then out[#out + 1] = list[i] end end
    return out
end

-- The way of before pools: one by one, with a number for the search.
if not isServer then
    local searches, lastSearch = {}, 0
    for what, pool in pairs({ Ped = "CPed", Vehicle = "CVehicle", Object = "CObject", Pickup = "CPickup" }) do
        G["FindFirst" .. what] = function()
            lastSearch = lastSearch + 1
            searches[lastSearch] = { list = GetGamePool(pool), at = 1 }
            return lastSearch, searches[lastSearch].list[1] or 0
        end
        G["FindNext" .. what] = function(number)
            local s = searches[number]
            if not s then return false, 0 end
            s.at = s.at + 1
            return s.list[s.at] ~= nil, s.list[s.at] or 0
        end
        G["EndFind" .. what] = function(number) searches[number] = nil end
    end
end

if not isServer then return end

-- ---------------------------------------------------------------- the web, only in the server

local pages, lastPage = {}, 0
core.own("#http", function(ticket, ...)
    local fn = pages[ticket]
    pages[ticket] = nil
    if fn then fn(...) end
end)

-- PerformHttpRequest(url, function(status, body, headers, problem) end [, method, data, headers, options])
function PerformHttpRequest(url, fn, method, data, headers, options)
    expect(url, "string", 1, "PerformHttpRequest")
    lastPage = lastPage + 1
    pages[lastPage] = fn or nil
    G.ScarlettAskWeb(lastPage, url, tostring(method or "GET"):upper(), data ~= nil and tostring(data) or "", headers or {}, not (options and options.followLocation == false))
    return lastPage
end
function PerformHttpRequestAwait(url, method, data, headers, options)
    local answer = promise.new()
    PerformHttpRequest(url, function(...) answer:resolve(table.pack(...)) end, method, data, headers, options)
    local r = Citizen.Await(answer)
    return table.unpack(r, 1, r.n)
end

-- A line that stays open. options: headers, protocols, open(socket), message(socket, text, binary) and close(socket, code, why).
local lines, lastLine = {}, 0
core.own("#socket", function(ticket, what, number, text)
    local line = lines[ticket]
    if not line then return end
    local socket, options = line.socket, line.options
    if what == "open" then
        socket.state, socket.protocol = "open", text
        if options.open then options.open(socket) end
    elseif what == "message" then
        if options.message then options.message(socket, text, number == 1) end
    else
        lines[ticket], socket.state = nil, "closed"
        if options.close then options.close(socket, number, text) end
    end
end)
function ConnectWebSocket(url, options)
    expect(url, "string", 1, "ConnectWebSocket")
    lastLine = lastLine + 1
    local ticket, socket = lastLine, { url = url, state = "connecting" }
    -- With a colon or without it: a script of JavaScript has none.
    function socket.send(a, b, c)
        if a == socket then a, b = b, c end
        return G.ScarlettSendSocket(ticket, type(a) == "table" and json.encode(a) or tostring(a), b == true)
    end
    function socket.close(a, b, c)
        if a == socket then a, b = b, c end
        G.ScarlettCloseSocket(ticket, a, b)
    end
    lines[ticket] = { socket = socket, options = options or {} }
    G.ScarlettOpenSocket(ticket, url, options and options.headers or {}, options and options.protocols or {})
    return socket
end

-- Who asks for http://<server>:<port>/<this resource>/...
function SetHttpHandler(fn)
    expect(fn, "function", 1, "SetHttpHandler")
    core.own("#web", function(ticket, address, method, path, headers, body)
        local status, heads, parts, over = 200, {}, {}, false
        local function finish()
            if over then return end
            over = true
            G.ScarlettAnswerWeb(ticket, status, heads, table.concat(parts))
        end
        local request = { address = address, method = method, path = path, headers = headers,
            setDataHandler = function(f) run(f, body) end, setCancelHandler = function() end }  -- it is already here, whole
        local response = {
            writeHead = function(code, more) status = code; for k, v in pairs(more or {}) do heads[tostring(k)] = v end end,
            write = function(text) parts[#parts + 1] = tostring(text) end,
            send = function(text) if text ~= nil then parts[#parts + 1] = tostring(text) end finish() end,
        }
        local ok, problem = xpcall(fn, trace, request, response)
        if ok then return end
        status, heads, parts = 500, {}, {}
        finish()
        error(problem, 0)
    end)
    G.ScarlettServeWeb(true)
end

-- ---------------------------------------------------------------- the console

local readers = {}
core.own("#console", function(channel, line) for i = 1, #readers do run(readers[i], channel, line) end end)
function RegisterConsoleListener(fn)
    expect(fn, "function", 1, "RegisterConsoleListener")
    readers[#readers + 1] = fn
    G.ScarlettReadConsole(true)
end
)LUA";

/// Only on a client: what takes the game several frames, and the plate and the names that FiveM has for the same.
constexpr const char* kPreludeClient = R"LUA(
local core = ...
local type, tostring, tonumber, error = type, tostring, tonumber, error
local G = _G

-- The game makes things little by little. In a thread, the function waits and gives back the entity; it cannot be called outside of one.
local VEHICLE, PED, OBJECT = 0, 1, 2
local function make(how, kind, model, x, y, z, heading, shared)
    if not coroutine.isyieldable() then error(how .. ": call it inside a thread (CreateThread): the game takes several frames to make it", 3) end
    local ticket = G.ScarlettMake(kind, model, x, y, z, heading or 0, shared and true or false)
    if ticket == 0 then return 0 end
    while true do
        local entity, why = G.ScarlettMade(ticket)
        if entity then
            if entity == 0 and why then print(("%s: %s"):format(how, why)) end
            return entity
        end
        Wait(0)
    end
end
local function spread(x, ...)
    if type(x) == "vector3" or type(x) == "vector4" then return x.x, x.y, x.z, ... end
    return x, ...
end

local function vehicle(model, x, y, z, heading, shared)
    -- VI-MP has the plate where FiveM has whether the others see it.
    local plate = type(shared) == "string" and shared or nil
    local car = make("CreateVehicle", VEHICLE, model, x, y, z, heading, shared == true)
    if plate and car ~= 0 then SetVehicleNumberPlateText(car, plate) end
    return car
end
function CreateVehicle(model, ...) return vehicle(model, spread(...)) end
local function ped(model, x, y, z, heading) return make("CreatePed", PED, model, x, y, z, heading, false) end
function CreatePed(_, model, ...) return ped(model, spread(...)) end
-- The fifth is whether the others see it: they do while it hangs from the body of this player.
local function object(model, x, y, z, everybody) return make("CreateObject", OBJECT, model, x, y, z, 0, everybody) end
function CreateObject(model, ...) return object(model, spread(...)) end
CreateObjectNoOffset = CreateObject
function CreatePedInsideVehicle(car, _, model, seat)
    local at = GetEntityCoords(car)
    local who = ped(model, at.x, at.y, at.z + 1.0, 0)
    if who ~= 0 then SetPedIntoVehicle(who, car, seat or -1) end
    return who
end

-- The plate that a script gives is a state, as in the server, and the plugin writes it on the car. Any other car has the one of the game.
local PLATE <const> = "scarlett:plate"
function GetVehicleNumberPlateText(car)
    if not DoesEntityExist(car) then return nil end
    local given = Entity(car).state[PLATE]
    if given then return given end
    local own = ScarlettPlateOf and ScarlettPlateOf(car)
    return own ~= "" and own or nil
end
function SetVehicleNumberPlateText(car, text)
    text = tostring(text):upper():sub(1, 8)
    if text:find("[^%w ]") or not DoesEntityExist(car) then return false end
    Entity(car).state:set(PLATE, text, true)
    return true
end

function GetRenderingCam() return -1 end
-- VI-MP also says for how long a key was down between two looks. Here a tap shorter than a frame is not seen.
function GetVimpMovementInput(code) return IsRawKeyDown(code) and true or false, 0 end
function MumbleGetVoiceChannelFromPlayer(player) return MumbleGetVoiceChannelFromServerId(player) end
-- What FiveM does to its own window or to a cache that there is not here.
for _, name in ipairs({ "SetFocusEntity", "ClearFocus", "DisableIdleCamera", "InvalidateIdleCam", "InvalidateVehicleIdleCam" }) do
    if not rawget(G, name) and not core.host(9, name) then rawset(G, name, function() end) end
end
)LUA";
} // namespace scarlett
