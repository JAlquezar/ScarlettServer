-- Scarlett Builder (Apache-2.0). Keeps the lines of the map, and tells them to everybody. What is a line is in docs/RESOURCES.md.
local KEY, SAY = 'lines', 'scarlett-builder:tell'
local lines, revision = {}, 0
for line in (GetResourceKvpString(KEY) or ''):gmatch('[^\n]+') do lines[#lines + 1] = line end

local function tell(player, ...) TriggerClientEvent(SAY, player, ...) end
local function may(player) return IsPlayerAceAllowed(player, 'command.build') end

-- One thing changed: who has the one before puts it, and who does not asks for all.
local function changed(at, line)
    revision = revision + 1
    SetResourceKvp(KEY, table.concat(lines, '\n'))
    TriggerClientEvent('scarlett-builder:one', -1, revision, at, line)
end

local function all(player) TriggerClientEvent('scarlett-builder:all', player, revision, table.concat(lines, '\n')) end

local function model(text)
    if #text > 64 then return end
    return text:match('^0[xX]%x%x%x%x%x%x%x%x%x%x%x%x%x%x%x%x$') or text:match('^[%a_][%w_%-]*$')
end

local function number(v, low, high) return type(v) == 'number' and v == v and v >= low and v <= high end

local function add(player, line)
    if #lines >= Config.most then return tell(player, 'full', #lines) end
    lines[#lines + 1] = line
    changed(#lines, line)
    tell(player, 'put', #lines, Config.most)
end

RegisterNetEvent('scarlett-builder:ready', function() all(tonumber(source)) end)

-- { model } or { red, green, blue }, the place, how it is turned and whether it is solid.
RegisterNetEvent('scarlett-builder:put', function(what, x, y, z, heading, solid)
    local player = tonumber(source)
    if not may(player) or type(what) ~= 'table' then return end
    if not (number(x, -50000, 50000) and number(y, -50000, 50000) and number(z, -50000, 50000) and number(heading, -360, 360)) then return end
    local line
    if type(what[1]) == 'string' then
        local name = model(what[1])
        if not name then return end
        line = ('object %s %.2f %.2f %.2f heading %.1f%s'):format(name, x, y, z, heading, solid == false and ' solid no' or '')
    else
        for i = 1, 3 do if not number(what[i], 0, 255) then return end end
        line = ('light %.2f %.2f %.2f color %d %d %d'):format(x, y, z, math.floor(what[1]), math.floor(what[2]), math.floor(what[3]))
    end
    add(player, line)
end)

local function remove(player, at)
    local line = table.remove(lines, at)
    changed(at, nil)
    tell(player, 'removed', line)
end

-- A piece of the city, as ScarlettPieceInFront gives it, out of sight for everybody.
RegisterNetEvent('scarlett-builder:hide', function(what, x, y, z, radius)
    local player = tonumber(source)
    if not may(player) or type(what) ~= 'string' or not what:match('^0x%x%x%x%x%x%x%x%x%x%x%x%x%x%x%x%x$') then return end
    if not (number(x, -50000, 50000) and number(y, -50000, 50000) and number(z, -50000, 50000) and number(radius, 0.1, 25)) then return end
    add(player, ('hide %s %.2f %.2f %.2f radius %.1f'):format(what, x, y, z, radius))
end)

-- The line is said too: meanwhile somebody else may have removed another one.
RegisterNetEvent('scarlett-builder:remove', function(at, line)
    local player = tonumber(source)
    if may(player) and math.type(at) == 'integer' and line ~= nil and lines[at] == line then remove(player, at) end
end)

local orders = {}

function orders.light(player, words)
    local colour = { tonumber(words[1]) or 255, tonumber(words[2]) or 236, tonumber(words[3]) or 200 }
    for i = 1, 3 do colour[i] = math.floor(math.max(0, math.min(255, colour[i]))) end
    TriggerClientEvent('scarlett-builder:hold', player, colour)
end

function orders.hide(player, words) TriggerClientEvent('scarlett-builder:ahead', player, math.max(0.1, math.min(25, tonumber(words[1]) or 0.5))) end

-- A part of the city that the game keeps out of sight. Whether it has one with that name is known in the game of each player.
function orders.show(player, words)
    local part = model(words[1] or '')
    if not part then return tell(player, 'bad_part') end
    TriggerClientEvent('scarlett-builder:part', player, part)
    add(player, 'show ' .. part)
end

function orders.air(player) TriggerClientEvent('scarlett-builder:solid', player) end
function orders.remove(player) TriggerClientEvent('scarlett-builder:nearest', player) end
function orders.undo(player) if #lines == 0 then tell(player, 'nothing') else remove(player, #lines) end end
function orders.list(player) if #lines == 0 then tell(player, 'nothing') else TriggerClientEvent('scarlett-builder:count', player, #lines) end end

function orders.save(player, words)
    local name = (words[1] or ''):match('^[%w_%-]+$')
    if not name or #name > 40 then return tell(player, 'bad_name') end
    if #lines == 0 then return tell(player, 'nothing') end
    local file = ('maps/%s.map'):format(name)
    local head = ('scarlett-map 1\n# %s, %s\n'):format(GetConvar('sv_hostname', 'Scarlett'):gsub('%c', ' '), os.date('%Y-%m-%d %H:%M'))
    if not SaveResourceFile(GetCurrentResourceName(), file, head .. table.concat(lines, '\n') .. '\n', -1) then return tell(player, 'not_saved') end
    tell(player, 'saved', GetResourcePath(GetCurrentResourceName()) .. '/' .. file, file)
end

function orders.clear(player, words)
    if #lines == 0 then return tell(player, 'nothing') end
    if words[1] ~= 'yes' then return tell(player, 'clear', #lines) end
    lines, revision = {}, revision + 1
    SetResourceKvp(KEY, '')
    all(-1)
    tell(player, 'cleared')
end

RegisterCommand('build', function(player, args)
    if player == 0 then return print('/build is for the players') end
    local first = args[1] or ''
    local order = orders[first:lower()]
    if order then return order(player, { table.unpack(args, 2) }) end
    if first == '' then return tell(player, 'help') end
    if #lines >= Config.most then return tell(player, 'full', #lines) end
    if not model(first) then return tell(player, 'bad_model', first:sub(1, 40)) end
    TriggerClientEvent('scarlett-builder:hold', player, first)
end, true)
