local T = Scarlett.text
local COLOURS = { wrong = { 255, 120, 110 }, print = { 150, 190, 255 }, fine = { 150, 230, 160 } }
local asked, last = {}, 0  -- number -> { by = who wrote it, on = whose game runs it, code }
local places = {}          -- by player: what their lines have left

-- The answer goes to who asked, and to the log: there it can be copied, and an assistant reads it.
local function tell(by, what, text)
    text = what == 'fine' and text == '' and T('Done. It answers nothing', 'Hecho. No contesta nada') or text
    if by ~= 0 and GetPlayerName(by) then TriggerClientEvent('chat:addMessage', by, { color = COLOURS[what], args = { 'try', Scarlett.read(text) } }) end
    print(('%s%s'):format(({ wrong = '^1error: ', print = 'print: ' })[what] or '-> ', Scarlett.read(text)))
end

local function code(raw) return (raw:match('^%S+%s+(.-)%s*$')) end
local function how(by) tell(by, 'wrong', T('Write a line of Lua: /try GetEntityCoords(me)', 'Escribe una línea de Lua: /try GetEntityCoords(me)')) end

local function inGame(by, player, line)
    last = last + 1
    asked[last] = { by = by, on = player, left = 50 }
    print(('%s tries in the game of %s: %s'):format(by == 0 and 'the console' or GetPlayerName(by), GetPlayerName(player), line))
    TriggerClientEvent('scarlett-try:run', player, last, line)
end

local LINE = { name = T('Lua', 'Lua'), help = T('me is you, car the one you are in, and at where you are', 'me eres tú, car el coche en el que vas y at dónde estás') }

RegisterCommand('try', function(by, _, raw)
    local line = code(raw)
    if not line then return how(by) end
    if by == 0 then return print('In the console: /tryserver <Lua>, or /tryat <number of a player> <Lua>') end
    inGame(by, by, line)
end, true)

RegisterCommand('tryat', function(by, args, raw)
    local player, line = tonumber(args[1]), raw:match('^%S+%s+%S+%s+(.-)%s*$')
    if not player or not GetPlayerName(player) or not line or line == '' then
        return tell(by, 'wrong', T('Write the number of a player and a line: /tryat 2 GetEntityHealth(me)', 'Escribe el número de un jugador y una línea: /tryat 2 GetEntityHealth(me)'))
    end
    inGame(by, math.tointeger(player), line)
end, true)

RegisterCommand('tryserver', function(by, _, raw)
    local line = code(raw)
    if not line then return how(by) end
    if not places[by] then
        places[by] = Place({ me = function() return by end })
        rawset(places[by], 'print', function(...) tell(by, 'print', Written(...)) end)
    end
    print(('%s tries in the server: %s'):format(by == 0 and 'the console' or GetPlayerName(by), line))
    Try(line, places[by], function(fine, text) tell(by, fine and 'fine' or 'wrong', text) end)
end, true)

-- Only what was asked, from the game that it was asked to, and not without end.
RegisterNetEvent('scarlett-try:said', function(ask, what, text)
    local mine = asked[ask]
    if not mine or mine.on ~= tonumber(source) or type(text) ~= 'string' or (what ~= 'fine' and what ~= 'wrong' and what ~= 'print') then return end
    mine.left = mine.left - 1
    if mine.left < 0 then asked[ask] = nil return end
    tell(mine.by, what, #text > 1000 and text:sub(1, 1000) or text)
end)

AddEventHandler('playerDropped', function()
    local gone = tonumber(source)
    places[gone] = nil
    for ask, mine in pairs(asked) do if mine.on == gone or mine.by == gone then asked[ask] = nil end end
end)

local function explain()
    TriggerEvent('chat:describe', '/try', T('Runs a line of Lua in your game, and says what it answers', 'Ejecuta una línea de Lua en tu juego y dice qué contesta'), { LINE })
    TriggerEvent('chat:describe', '/tryserver', T('The same in the server', 'Lo mismo en el servidor'), { LINE })
    TriggerEvent('chat:describe', '/tryat', T('The same in the game of somebody else', 'Lo mismo en el juego de otra persona'), { { name = T('player', 'jugador'), type = 'player' }, LINE })
end
AddEventHandler('chat:ready', explain)
explain()
