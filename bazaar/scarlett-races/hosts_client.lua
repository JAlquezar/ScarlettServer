-- Scarlett Races (Apache-2.0). Who stands at the start of a track, for this player: their mark on the map, and the key that speaks to them.
local hosts, marks = {}, {}
local NEAR, DRIVING = 3.0, 7.0  -- meters, on foot and from a vehicle

local function unmark()
    for _, mark in ipairs(marks) do RemoveBlip(mark) end
    marks = {}
end

RegisterNetEvent('scarlett-races:hosts', function(all)
    unmark()
    hosts = {}
    for i, host in ipairs(all) do
        hosts[i] = { name = host.name, at = vector3(host.x, host.y, host.z) }
        marks[i] = AddBlipForCoord(host.x, host.y, host.z)
        SetBlipSprite(marks[i], 38)
        SetBlipColour(marks[i], 5)
        SetBlipAsShortRange(marks[i], true)
        BeginTextCommandSetBlipName('STRING')
        AddTextComponentSubstringPlayerName(('%s: %s'):format(RaceText('title'), host.name))
        EndTextCommandSetBlipName(marks[i])
    end
end)
TriggerServerEvent('scarlett-races:here')

RegisterNetEvent('scarlett-races:way', function(x, y) SetNewWaypoint(x + 0.0, y + 0.0) end)

local function busy() return Racing() or IsEntityDead(PlayerPedId()) or GetResourceState('scarlett') == 'started' and exports.scarlett:isOpen() end

-- The nearest one, and how far.
local function nearest(here)
    local found, metres
    for _, host in ipairs(hosts) do
        local away = #(here - host.at)
        if not metres or away < metres then found, metres = host, away end
    end
    return found, metres
end

CreateThread(function()
    while true do
        local me, pause = PlayerPedId(), 1000
        local host, away = nearest(GetEntityCoords(me))
        if host and away < 40.0 then
            pause = 250
            if away <= (GetVehiclePedIsIn(me, false) ~= 0 and DRIVING or NEAR) and not busy() then
                pause = 0
                BeginTextCommandDisplayHelp('STRING')
                AddTextComponentSubstringPlayerName('~INPUT_CONTEXT~ ' .. RaceText('host_near', host.name))
                EndTextCommandDisplayHelp(0, false, false, -1)
                if IsControlJustPressed(0, 38) then
                    TriggerServerEvent('scarlett-races:talk', host.name)
                    pause = 800
                end
            end
        end
        Wait(pause)
    end
end)

AddEventHandler('onClientResourceStop', function(name) if name == GetCurrentResourceName() then unmark() end end)
