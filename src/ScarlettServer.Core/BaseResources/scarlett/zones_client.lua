-- Scarlett (Apache-2.0). The circles of zones.lua, on the map of this player.
local me = GetCurrentResourceName()

function Scarlett.zones(order)
    local event, marks = ('%s:zones:%s'):format(me, order), {}
    local function clear()
        for _, mark in ipairs(marks) do RemoveBlip(mark) end
        marks = {}
    end
    RegisterNetEvent(event, function(all)
        clear()
        for _, zone in ipairs(all) do
            local colour = zone.colour or 2
            local circle = AddBlipForRadius(zone.x, zone.y, zone.z, zone.reach + 0.0)
            SetBlipColour(circle, colour)
            SetBlipAlpha(circle, 90)
            local middle = AddBlipForCoord(zone.x, zone.y, zone.z)
            SetBlipColour(middle, colour)
            SetBlipAsShortRange(middle, true)
            BeginTextCommandSetBlipName('STRING')
            AddTextComponentSubstringPlayerName(Scarlett.read(zone.label))
            EndTextCommandSetBlipName(middle)
            marks[#marks + 1], marks[#marks + 2] = circle, middle
        end
    end)
    AddEventHandler('onClientResourceStop', function(name) if name == me then clear() end end)
    TriggerServerEvent(event .. ':here')
end
