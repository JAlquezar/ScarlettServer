-- Scarlett Roleplay (Apache-2.0). What only the game of the player can do: take health away for hunger, thirst and wounds, and mark a call.
-- None of the three kills: they stop at a part of the health, and dying is the business of the game.
local T = Scarlett.text
local HUNGRY, BLED = 0.25, 0.1  -- it does not go under this part
local food, drink, god = nil, nil, false
local bleeding = false

RegisterNetEvent('admin:god', function(on) god = on == true end)

RegisterNetEvent('scarlett-roleplay:needs', function(f, d)
    if f and food and ((f <= 0 and food > 0) or (d <= 0 and drink > 0)) then Scarlett.notify(T('You are losing health: eat and drink something', 'Estás perdiendo vida: come y bebe algo'), 'bad') end
    food, drink = f, d
    Scarlett.bar('food', f and { label = T('Food', 'Comida'), full = f / 100, colour = { 255, 190, 120 } } or nil)
    Scarlett.bar('water', f and { label = T('Water', 'Agua'), full = d / 100, colour = { 120, 200, 255 } } or nil)
end)
RegisterNetEvent('scarlett-roleplay:closed', function()
    if bleeding then Scarlett.notify(T('You no longer bleed', 'Ya no sangras'), 'good') end
    bleeding = false
end)

local function lose(me, now, most, floor)
    local to = math.max(math.ceil(most * floor), now - math.max(1, math.floor(most * 0.01)))
    if to < now then SetEntityHealth(me, to) end
    return to
end

CreateThread(function()
    local last, seconds = nil, 0
    while true do
        Wait(1000)
        seconds = seconds + 1
        local me = PlayerPedId()
        local now, most = GetEntityHealth(me), GetEntityMaxHealth(me)
        if now <= 0 or most <= 0 or god then last, bleeding = nil, false
        else
            if GetConvar('scarlett_injuries', 'on') == 'off' then bleeding = false
            elseif not bleeding and last and last - now > most * 0.03 and now < most * Config.bleeds_under then
                bleeding = true
                Scarlett.notify(T('You are bleeding: use a bandage, or look for a doctor', 'Estás sangrando: usa una venda o busca a un médico'), 'bad')
            end
            if bleeding and seconds % 4 == 0 then
                now = lose(me, now, most, BLED)
                if now <= math.ceil(most * BLED) then bleeding = false end  -- by itself, and there is nearly nothing left
            end
            if food and (food <= 0 or drink <= 0) and seconds % 10 == 0 then now = lose(me, now, most, HUNGRY) end
            last = now
        end
    end
end)

-- The hands behind the back. The others see it as it is seen here. A new body comes without it, so it is looked at again now and then.
local cuffed = false
local function free() if IsPedCuffed(PlayerPedId()) then UncuffPed(PlayerPedId()) end end
RegisterNetEvent('scarlett-roleplay:cuffs', function(on)
    if on == cuffed then return end
    cuffed = on
    if not on then free() return end
    CreateThread(function()
        while cuffed do
            local me = PlayerPedId()
            if GetEntityHealth(me) > 0 and not IsPedCuffed(me) then CuffPed(me) end
            Wait(500)
        end
        free()
    end)
end)
AddEventHandler('onClientResourceStop', function(name) if name == GetCurrentResourceName() and cuffed then cuffed = false free() end end)

-- On one knee while they search somebody. What the character does, the others already see.
local KNEEL = 0x0A7E6674
RegisterNetEvent('scarlett-roleplay:searching', function(on)
    local me = PlayerPedId()
    if on then TaskStartScenarioInPlaceHash(me, KNEEL, -1, true) elseif IsPedUsingScenarioHash(me, KNEEL) then ClearPedTasks(me) end
end)

-- Only who works as police is offered to stop a car by looking at it. What can be done with it, the server says.
RegisterNetEvent('scarlett-roleplay:police', function(reach)
    Scarlett.target('pullover', reach and { kind = 'vehicle', reach = reach, label = T('Stop this car', 'Dar el alto a este coche'), use = function(what)
        local net = what.entity and NetworkGetEntityIsNetworked(what.entity) and NetworkGetNetworkIdFromEntity(what.entity) or 0
        if net > 0 then TriggerServerEvent('scarlett-roleplay:pullover', net) end
    end } or nil)
end)

local mark
RegisterNetEvent('scarlett-roleplay:mark', function(x, y, z, name, code)
    if mark then RemoveBlip(mark) end
    mark = AddBlipForCoord(x, y, z)
    SetBlipColour(mark, 1)
    SetBlipFlashTimer(mark, 15000)
    BeginTextCommandSetBlipName('STRING')
    name = Scarlett.read(name or T('Call', 'Aviso'))
    AddTextComponentSubstringPlayerName(code and name .. ' (' .. code .. ')' or name)
    EndTextCommandSetBlipName(mark)
    SetBlipRoute(mark, true)
    local mine = mark
    SetTimeout(300000, function() if mark == mine then RemoveBlip(mark) mark = nil end end)
end)
AddEventHandler('onClientResourceStop', function(name) if name == GetCurrentResourceName() and mark then RemoveBlip(mark) end end)

TriggerServerEvent('scarlett-roleplay:here')
