// SPDX-License-Identifier: Apache-2.0
// What a library made of several files expects from the Lua of FiveM: modules, the names that it adds to string, os and msgpack, and a
// small library of sums. In both sides and for everybody. The code is our own.
#pragma once

namespace scarlett
{
constexpr const char* kPreludeModules = R"LUA(
local core = ...
local type, tostring, tonumber, error, select, setmetatable = type, tostring, tonumber, error, select, setmetatable
local floor, abs, sin, cos = math.floor, math.abs, math.sin, math.cos
local tunpack = table.unpack
local G = _G

-- ---------------------------------------------------------------- texts

local function letters(text) return (tostring(text):gsub("[%^%]%-%%]", "%%%0")) end
-- strsplit(separators, text [, pieces]): each letter of the first one separates, and with none of them each letter is a piece.
function string.strsplit(between, text, most)
    between, text, most = tostring(between), tostring(text), tonumber(most) or math.huge
    local out, n, from = {}, 0, 1
    if between == "" then
        for letter in text:gmatch(utf8.charpattern) do n = n + 1; out[n] = letter end
        return tunpack(out, 1, n)
    end
    local any = "[" .. letters(between) .. "]"
    while n + 1 < most do
        local at = text:find(any, from)
        if not at then break end
        n = n + 1
        out[n], from = text:sub(from, at - 1), at + 1
    end
    out[n + 1] = text:sub(from)
    return tunpack(out, 1, n + 1)
end
function string.strtrim(text, what)
    local set = what and letters(what) or "%s"
    text = tostring(text)
    local from, last = text:find("[^" .. set .. "]"), #text
    if not from then return "" end
    while text:find("[" .. set .. "]", last) == last do last = last - 1 end
    return text:sub(from, last)
end
function string.tostringall(...)
    local all = table.pack(...)
    for i = 1, all.n do all[i] = tostring(all[i]) end
    return tunpack(all, 1, all.n)
end
function string.strjoin(between, ...) return table.concat({ string.tostringall(...) }, tostring(between)) end
string.strconcat = function(...) return string.strjoin("", ...) end

function os.nanotime() return core.nanoseconds() end
function os.microtime() return core.nanoseconds() // 1000 end
function os.deltatime(before) return before and (core.nanoseconds() - before) // 1000000 or 0 end

-- Again and again, until ClearInterval or until the function gives false.
local every = {}
function SetInterval(fn, ms)
    if type(fn) ~= "function" then fn, ms = ms, fn end
    if type(fn) ~= "function" then error("SetInterval: a function and how many milliseconds were expected", 2) end
    ms = tonumber(ms) or 0
    local number = CreateThread(function(id)
        while every[id] do
            Wait(ms)
            if every[id] and fn() == false then every[id] = nil end
        end
    end)
    every[number] = true
    return number
end
function ClearInterval(number) if number then every[number] = nil end end

-- ---------------------------------------------------------------- MessagePack

local sentinel = setmetatable({}, { __tostring = function() return "nil" end, __metatable = false })
function msgpack.sentinel() return sentinel end
-- Here what cannot travel is always nil, whole numbers stay whole and a list is a list: there is nothing to choose.
function msgpack.setoption() end
function msgpack.getoption() return false end

-- ---------------------------------------------------------------- a small library of sums

local glm, turn = {}, math.pi / 180.0
function glm.rad(v) return v * turn end
function glm.deg(v) return v / turn end
function glm.right() return vector3(1.0, 0.0, 0.0) end
function glm.forward() return vector3(0.0, 1.0, 0.0) end
function glm.up() return vector3(0.0, 0.0, 1.0) end
function glm.tointeger(v) return math.tointeger(v) or type(v) == "number" and floor(v) or nil end
function glm.dot(a, b) return a.x * b.x + a.y * b.y + a.z * b.z end
function glm.cross(a, b) return vector3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x) end
function glm.length(v) return #v end
function glm.distance(a, b) return #(a - b) end
function glm.normalize(v) local long = #v return long > 0.0 and v / long or v end
-- Around z, then y and then x.
function glm.quatEulerAngleZYX(z, y, x)
    local cz, sz, cy, sy, cx, sx = cos(z / 2), sin(z / 2), cos(y / 2), sin(y / 2), cos(x / 2), sin(x / 2)
    return quat(cz * cy * cx + sz * sy * sx, cz * cy * sx - sz * sy * cx, cz * sy * cx + sz * cy * sx, sz * cy * cx - cz * sy * sx)
end
-- Where a point of the screen looks, from -1 to 1, with the middle at 0.
function glm.rayPicking(ahead, up, view, ratio, _, _, x, y)
    ahead = glm.normalize(ahead)
    local tall = math.tan(view / 2)
    local right = glm.normalize(glm.cross(ahead, up))
    return glm.normalize(ahead + right * ((x or 0) * tall * ratio) + glm.cross(right, ahead) * ((y or 0) * tall))
end

-- A flat shape in the world: a list of points that can also be turned and moved as a whole.
local Shape = {}
local function shape(points) return setmetatable(points, Shape) end
local function each(points, fn)
    local out = {}
    for i = 1, #points do out[i] = fn(points[i]) end
    return shape(out)
end
-- The side that it faces. It adds all its corners, so that three of them in a line do not matter.
local function facing(p)
    local x, y, z, last = 0.0, 0.0, 0.0, p[#p]
    for i = 1, #p do
        local at = p[i]
        x, y, z = x + (last.y - at.y) * (last.z + at.z), y + (last.z - at.z) * (last.x + at.x), z + (last.x - at.x) * (last.y + at.y)
        last = at
    end
    return glm.normalize(vector3(x, y, z))
end
-- Its corners seen from the front, as x and y.
local function flat(p, face)
    local out, drop = {}, abs(face.z) >= abs(face.x) and abs(face.z) >= abs(face.y) and 3 or abs(face.y) >= abs(face.x) and 2 or 1
    for i = 1, #p do out[i] = drop == 3 and { p[i].x, p[i].y } or drop == 2 and { p[i].x, p[i].z } or { p[i].y, p[i].z } end
    return out
end
local function side(a, b, c) return (b[1] - a[1]) * (c[2] - a[2]) - (b[2] - a[2]) * (c[1] - a[1]) end

local methods = {}
function methods.centroid(p)
    local sum = vector3(0.0, 0.0, 0.0)
    for i = 1, #p do sum = sum + p[i] end
    return sum / #p
end
function methods.isPlanar(p)
    local face = facing(p)
    for i = 2, #p do if abs(glm.dot(face, p[i] - p[1])) > 0.001 then return false end end
    return true
end
function methods.isConvex(p)
    local f, sign = flat(p, facing(p)), 0
    for i = 1, #f do
        local s = side(f[i], f[i % #f + 1], f[(i + 1) % #f + 1])
        if s * sign < 0 then return false end
        if s ~= 0 then sign = s end
    end
    return true
end
-- None of its sides crosses another.
function methods.isSimple(p)
    local f = flat(p, facing(p))
    for i = 1, #f do
        local a, b = f[i], f[i % #f + 1]
        for j = i + 2, #f do
            local c, d = f[j], f[j % #f + 1]
            if d ~= a and side(a, b, c) * side(a, b, d) < 0 and side(c, d, a) * side(c, d, b) < 0 then return false end
        end
    end
    return true
end
-- A quarter of how thick it is: half of the half that there is on each side of it.
function methods.contains(p, point, quarter)
    if #p < 3 then return false end
    local face = facing(p)
    if abs(glm.dot(face, point - p[1])) > (quarter or 0.001) * 2 then return false end
    local f, within = flat(p, face), false
    local at, last = flat({ point }, face)[1], f[#f]
    for i = 1, #f do
        local a = f[i]
        if (a[2] > at[2]) ~= (last[2] > at[2]) and at[1] < (last[1] - a[1]) * (at[2] - a[2]) / (last[2] - a[2]) + a[1] then within = not within end
        last = a
    end
    return within
end
Shape.__index = methods
Shape.__add = function(p, by) return each(p, function(v) return v + by end) end
Shape.__sub = function(p, by) return each(p, function(v) return v - by end) end
Shape.__mul = function(by, p)
    if getmetatable(by) == Shape then by, p = p, by end
    return each(p, function(v) return by * v end)
end
glm.polygon = setmetatable({ new = function(points) return each(points, function(v) return vector3(v.x, v.y, v.z) end) end }, { __index = methods })

-- ---------------------------------------------------------------- files

-- A file of the same resource, or of another one with @name. Each one runs once.
local inside, loaded = { glm = glm }, {}
-- A library that brings its own begins with pcall(require, name), to see whether the engine has that one inside: it only finds those, as in FiveM.
local function library()
    if core.info(3, "S").what ~= "C" then return false end
    local by = core.info(4, "S")
    local owner, path = (by and by.source or ""):match("^@+([^/]+)(/.*)$")
    return owner ~= nil and (owner ~= GetCurrentResourceName() or path:find("/require", 1, true) ~= nil)
end
function require(name)
    if type(name) ~= "string" then error("require needs a name", 2) end
    if inside[name] or loaded[name] ~= nil and not library() then return inside[name] or loaded[name] end
    if library() then error(("module '%s' not found"):format(name), 2) end
    local owner, path = name:match("^@([^/.]+)[/.](.+)$")
    path = (path or name):gsub("%.lua$", ""):gsub("%.", "/") .. ".lua"
    local code = LoadResourceFile(owner or GetCurrentResourceName(), path)
    if not code then error(("module '%s' was not found: there is no %s"):format(name, path), 2) end
    local run, why = load(code, "@" .. (owner or GetCurrentResourceName()) .. "/" .. path)
    if not run then error(why, 2) end
    local value = run(name)
    if value == nil then value = true end
    loaded[name] = value
    return value
end

if not core.server then return end

-- Only to look: what there is in a folder of a resource.
io = {}
function io.readdir(path)
    local names = G.ScarlettListFolder(tostring(path))
    if not names then return nil, ("%s: there is no such folder in a resource"):format(tostring(path)) end
    local folder, at = {}, 0
    local function following() at = at + 1; return names[at] end
    function folder:lines() return following end
    folder.read = following
    function folder:close() names = {} end
    return folder
end
)LUA";
} // namespace scarlett
