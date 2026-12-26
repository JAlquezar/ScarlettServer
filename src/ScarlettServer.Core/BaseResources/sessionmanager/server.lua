-- In FiveM this decides whose computer keeps the session. Here the server does, so it only says who is in.
local since = {}

local function enter(player) since[tonumber(player)] = GetGameTimer() end
for _, player in ipairs(GetPlayers()) do enter(player) end
AddEventHandler('playerJoining', function() enter(source) end)
AddEventHandler('playerDropped', function() since[source] = nil end)

local function session(bucket)
    local list = {}
    for player, start in pairs(since) do
        if not bucket or GetPlayerRoutingBucket(player) == bucket then list[player] = { name = GetPlayerName(player), since = start } end
    end
    return list
end
exports('getSession', function() return session() end)
exports('getSessionInBucket', function(bucket) return type(bucket) == 'number' and session(bucket) or {} end)

-- Who waits for a host is told that there is no need of one.
RegisterNetEvent('hostingSession', function() TriggerClientEvent('sessionHostResult', source, 'free') end)
RegisterNetEvent('hostedSession', function() end)
