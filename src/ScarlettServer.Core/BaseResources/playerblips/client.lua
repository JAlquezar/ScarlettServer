-- Marks for the players that are too far away to be in this game. The ones that are here have the one of Scarlett.
local marks = {}

local function forget(player)
    if marks[player] then RemoveBlip(marks[player]) marks[player] = nil end
end

RegisterNetEvent('scarlett:playerblips', function(places)
    local me, here, bucket, seen = PlayerId(), {}, 0, {}
    for _, player in ipairs(GetActivePlayers()) do here[player] = true end
    for _, place in ipairs(places) do if place[1] == me then bucket = place[5] end end
    for _, place in ipairs(places) do
        local player = place[1]
        if player ~= me and not here[player] and place[5] == bucket then
            seen[player] = true
            if marks[player] then SetBlipCoords(marks[player], place[2], place[3], place[4])
            else
                marks[player] = AddBlipForCoord(place[2], place[3], place[4])
                SetBlipColour(marks[player], 3)
                SetBlipNameToPlayerName(marks[player], player)
            end
        end
    end
    for player in pairs(marks) do if not seen[player] then forget(player) end end
end)

AddEventHandler('onClientResourceStop', function(name)
    if name == GetCurrentResourceName() then for player in pairs(marks) do forget(player) end end
end)
