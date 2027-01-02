-- The character of each player (Apache-2.0). The server knows who has one, and keeps it. The game of the player shows the page, and only when it
-- is seen does it say so and go to the place where it is made: a player whose page does not open plays with the character of their game.
local ROOM = 7000     -- each one makes theirs alone, in the bucket 7000 + their number
local JUMP = 30000    -- milliseconds in which it is us who move them
local MAKING = 'scarlett:making'

local asked = {}      -- player -> true: has to make it
local inside = {}     -- player -> the bucket where they were
local last = {}       -- player -> when they kept one

local function needs(player)
    local has, asks = ScarlettGetCharacter(player), ScarlettCreatorSettings()
    return has ~= nil and asks and not has.created
end

local function ask(player)
    if not GetPlayerName(player) then return end
    asked[player] = true
    Player(player).state:set(MAKING, true, true)
    local _, making, world = ScarlettCreatorSettings()
    TriggerClientEvent('character:make', player, making, world)
end

local function out(player)
    local bucket = inside[player]
    asked[player], inside[player] = nil, nil
    if not GetPlayerName(player) then return end
    Player(player).state:set(MAKING, false, true)
    if not bucket then return end
    VimpAllowTeleport(player, JUMP)
    if GetPlayerRoutingBucket(player) == ROOM + player then SetPlayerRoutingBucket(player, bucket) end
end

-- The camera of the entrance looks at this: whoever is going to make their character sees it at the end.
AddEventHandler('playerJoining', function()
    local player = tonumber(source)
    if needs(player) then Player(player).state:set(MAKING, true, true) end
end)

RegisterNetEvent('character:hello', function()
    local player = tonumber(source)
    if asked[player] or needs(player) then ask(player) end
end)

-- /creator <player>, and the panel.
AddEventHandler('scarlett:creator', function(player) ask(player) end)

RegisterNetEvent('character:in', function()
    local player = tonumber(source)
    if not asked[player] or inside[player] then return end
    inside[player] = GetPlayerRoutingBucket(player)
    VimpAllowTeleport(player, JUMP)
    SetPlayerRoutingBucket(player, ROOM + player)
end)

RegisterNetEvent('character:out', function() out(tonumber(source)) end)

RegisterNetEvent('character:done', function(body, model, pieces)
    local player = tonumber(source)
    local first, now = asked[player], GetGameTimer()
    if not first and GetConvar('scarlett_character_edit', 'on') == 'off' then return end
    if last[player] and now - last[player] < 1000 then return end
    last[player] = now
    local list = {}
    if type(pieces) == 'table' then
        for i = 1, math.min(#pieces, 32) do if math.type(pieces[i]) == 'integer' then list[#list + 1] = pieces[i] end end
    end
    local fine, kept = pcall(ScarlettSaveCharacter, player, body, type(model) == 'string' and model or nil, list)
    out(player)
    fine = fine and kept == true
    TriggerClientEvent('character:kept', player, fine)
    if fine then TriggerEvent('scarlett:characterMade', player, body, first == true) end
end)

AddEventHandler('playerDropped', function()
    local player = tonumber(source)
    asked[player], inside[player], last[player] = nil, nil, nil
end)
AddEventHandler('onResourceStop', function(name)
    if name ~= GetCurrentResourceName() then return end
    for player in pairs(inside) do out(player) end
end)
