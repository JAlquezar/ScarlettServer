-- Scarlett Events (Apache-2.0). Where it is, on the map of this player.
local circle, middle

local function clear()
    if circle then RemoveBlip(circle) end
    if middle then RemoveBlip(middle) end
    circle, middle = nil, nil
end

RegisterNetEvent('scarlett-events:mark', function(mark)
    clear()
    if not mark then return end
    circle = AddBlipForRadius(mark.x, mark.y, mark.z, mark.reach + 0.0)
    SetBlipColour(circle, 5)
    middle = AddBlipForCoord(mark.x, mark.y, mark.z)
    SetBlipColour(middle, 5)
    SetBlipFlashes(middle, true)
    BeginTextCommandSetBlipName('STRING')
    AddTextComponentSubstringPlayerName(Scarlett.read(mark.label))
    EndTextCommandSetBlipName(middle)
end)
TriggerServerEvent('scarlett-events:here')

AddEventHandler('onClientResourceStop', function(name) if name == GetCurrentResourceName() then clear() end end)
