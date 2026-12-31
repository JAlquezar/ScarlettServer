-- Scarlett (Apache-2.0). Who is in the server, for whoever has the list open. It is made once each second at most, however many ask for it.
local made, at = nil, -1000

local function clean(text, most)
    text = tostring(text):gsub('%^%d', ''):gsub('%c', ' ')
    return utf8.len(text) and utf8.len(text) > most and text:sub(1, utf8.offset(text, most + 1) - 1) or text
end

local function list()
    if made and GetGameTimer() - at < 1000 then return made end
    local all = {}
    for i, id in ipairs(GetPlayers()) do
        local badge = Player(id).state.badge
        all[i] = { id = tonumber(id), name = clean(GetPlayerName(id) or '?', 40), ping = GetPlayerPing(id), badge = type(badge) == 'string' and badge ~= '' and clean(badge, 24) or nil }
    end
    table.sort(all, function(a, b) return a.id < b.id end)
    made, at = all, GetGameTimer()
    return all
end

RegisterNetEvent('playerlist:ask', function() TriggerClientEvent('playerlist:here', source, list(), GetConvarInt('sv_maxclients', 0), GetConvar('sv_hostname', '')) end)
