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

local mark
RegisterNetEvent('scarlett-roleplay:mark', function(x, y, z)
    if mark then RemoveBlip(mark) end
    mark = AddBlipForCoord(x, y, z)
    local mine = mark
    SetTimeout(300000, function() if mark == mine then RemoveBlip(mark) mark = nil end end)
end)
AddEventHandler('onClientResourceStop', function(name) if name == GetCurrentResourceName() and mark then RemoveBlip(mark) end end)

TriggerServerEvent('scarlett-roleplay:here')
