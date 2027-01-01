-- Sounds (Apache-2.0). The same as in client.lua, asked from the server: the first thing is for which player, and -1 is for all of them.
for _, name in ipairs({ 'PlayUrl', 'PlayUrlPos', 'Position', 'Distance', 'setVolume', 'setVolumeMax', 'setTimeStamp', 'setSoundLoop', 'setSoundDynamic',
    'setSoundURL', 'repeatSound', 'destroyOnFinish', 'Destroy', 'Pause', 'Resume', 'fadeOut', 'fadeIn' }) do
    exports(name, function(player, ...) TriggerClientEvent('sounds:do', player, name, ...) end)
end

-- ---------------------------------------------------------------- interact-sound: here it is the game of a player who asks

local MOST_METRES, EACH = 50.0, 250   -- how far a player may be heard with this, and how many milliseconds between two of them
local last, told = {}, {}

local function may(player)
    local now = GetGameTimer()
    if last[player] and now - last[player] < EACH then return false end
    last[player] = now
    return true
end
local function right(name, volume) return type(name) == 'string' and #name <= 100 and (volume == nil or type(volume) == 'number') end
local function at(player) local ped = GetPlayerPed(player) return ped ~= 0 and GetEntityCoords(ped) or nil end

RegisterNetEvent('InteractSound_SV:PlayOnSource', function(name, volume)
    local player = source
    if right(name, volume) and may(player) then TriggerClientEvent('InteractSound_CL:PlayOnOne', player, name, volume) end
end)
RegisterNetEvent('InteractSound_SV:PlayWithinDistance', function(metres, name, volume)
    local player = source
    if type(metres) ~= 'number' or metres ~= metres or not right(name, volume) or not may(player) then return end
    local here = at(player)
    if here then TriggerClientEvent('InteractSound_CL:PlayWithinDistance', -1, here, math.max(1.0, math.min(MOST_METRES, metres + 0.0)), name, volume) end
end)

-- To somebody else, or to everybody wherever they are: only a script of the server, or an admin.
local function trusted(what)
    local player = source
    if player == '' or not tonumber(player) or tonumber(player) <= 0 or IsPlayerAceAllowed(player, 'command.sounds') then return true end
    if not told[what] then
        told[what] = true
        print(('%s: %s asked for it from the game. It is only for scripts of the server and for admins'):format(what, GetPlayerName(player) or '?'))
    end
    return false
end
RegisterNetEvent('InteractSound_SV:PlayOnOne', function(who, name, volume)
    if trusted('InteractSound_SV:PlayOnOne') and tonumber(who) and right(name, volume) then TriggerClientEvent('InteractSound_CL:PlayOnOne', tonumber(who), name, volume) end
end)
RegisterNetEvent('InteractSound_SV:PlayOnAll', function(name, volume)
    if trusted('InteractSound_SV:PlayOnAll') and right(name, volume) then TriggerClientEvent('InteractSound_CL:PlayOnAll', -1, name, volume) end
end)

AddEventHandler('playerDropped', function() last[source] = nil end)
