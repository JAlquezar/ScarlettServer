-- Scarlett (Apache-2.0). The places of the map, as this player sees them: a circle on the ground, a mark on the map, and which key uses them.
--   setr scarlett_places off     no circles and no points. The places go on working
local SEEN = 40.0  -- metres
local places, marks, near = {}, {}, nil

local function on() return GetConvar('scarlett_places', 'on') ~= 'off' end

-- The colours of the marks of the map, by their number, and how each one looks.
local INKS = { [0] = { 255, 255, 255 }, [1] = { 230, 60, 60 }, [2] = { 100, 210, 120 }, [3] = { 90, 160, 255 }, [5] = { 255, 205, 90 }, [7] = { 165, 120, 240 }, [8] = { 255, 130, 180 }, [15] = { 90, 220, 220 } }
local function nearest(colour)
    local best, least = 0, math.huge
    for number, ink in pairs(INKS) do
        local away = (ink[1] - colour[1]) ^ 2 + (ink[2] - colour[2]) ^ 2 + (ink[3] - colour[3]) ^ 2
        if away < least then best, least = number, away end
    end
    return best
end

local function onMap(p, place)
    local mark = AddBlipForCoord(p.x, p.y, p.z)
    if p.icon then SetBlipSprite(mark, p.icon) end
    SetBlipColour(mark, nearest(place.colour))
    SetBlipAsShortRange(mark, true)
    BeginTextCommandSetBlipName('STRING')
    AddTextComponentSubstringPlayerName(place.label)
    EndTextCommandSetBlipName(mark)
    return mark
end

local function unmark()
    for _, mark in ipairs(marks) do RemoveBlip(mark) end
    marks = {}
end

RegisterNetEvent('scarlett:places', function(all)
    unmark()
    places = {}
    for i, p in ipairs(all) do
        places[i] = { id = p.id, at = vector3(p.x, p.y, p.z), reach = p.reach, label = Scarlett.read(p.label), note = p.note and Scarlett.read(p.note), colour = p.colour or { 255, 134, 180 } }
        if on() then marks[#marks + 1] = onMap(p, places[i]) end
    end
end)

local function hint()
    SendNUIMessage({ type = 'place', label = near and near.label, note = near and near.note })
end
AddEventHandler('scarlett:pageReady', hint)

CreateThread(function()
    while true do
        local pause, best, metres = 700, nil, nil
        if #places > 0 then
            local me = GetEntityCoords(PlayerPedId())
            for _, p in ipairs(places) do
                local far = #(me - p.at)
                if far < SEEN then
                    pause = 0
                    -- Where somebody is, is the middle of their body: the ground is one metre below.
                    if on() then DrawMarker(1, p.at.x, p.at.y, p.at.z - 1.0, 0, 0, 0, 0, 0, 0, p.reach * 1.2, p.reach * 1.2, 0.35, p.colour[1], p.colour[2], p.colour[3], 130, false, false, 2, false) end
                    if far <= p.reach and (not metres or far < metres) then best, metres = p, far end
                end
            end
        end
        if best ~= near then near = best hint() end
        Wait(pause)
    end
end)

RegisterCommand('use', function()
    if near and not exports.scarlett:isOpen() then TriggerServerEvent('scarlett:place:use', near.id) end
end, false)
RegisterKeyMapping('use', Scarlett.read(Scarlett.text('Use the place where you are', 'Usar el sitio donde estás')), 'keyboard', 'E')
TriggerEvent('chat:addSuggestion', '/use', Scarlett.read(Scarlett.text('Uses the place where you are', 'Usa el sitio donde estás')))

AddEventHandler('onClientResourceStop', function(name) if name == GetCurrentResourceName() then unmark() end end)
