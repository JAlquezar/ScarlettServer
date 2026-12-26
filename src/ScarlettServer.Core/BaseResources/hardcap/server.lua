-- The server has its own limit. This one is for the scripts that lower it while it runs: SetConvar('sv_maxclients', '8').
local LOADING = 180000  -- how long somebody who has passed the door keeps the place, in milliseconds
local entering = {}     -- license -> when they passed

local function license(player) return GetPlayerIdentifierByType(player, 'license') or '?' end

AddEventHandler('playerConnecting', function(_, refuse)
    local limit, now, me = GetConvarInt('sv_maxclients', 0), GetGameTimer(), license(source)
    if limit <= 0 then return end
    local taken = 0
    for _, player in ipairs(GetPlayers()) do
        if license(player) == me then return end  -- the same person, who lost the connection
        taken = taken + 1
    end
    for who, since in pairs(entering) do
        if now - since > LOADING then entering[who] = nil elseif who ~= me then taken = taken + 1 end
    end
    if taken < limit then entering[me] = now return end
    refuse(('The server is full (%d/%d)'):format(taken, limit))
    CancelEvent()
end)

AddEventHandler('playerJoining', function() entering[license(source)] = nil end)
