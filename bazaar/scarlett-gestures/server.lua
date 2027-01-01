-- Scarlett Gestures (Apache-2.0). The gestures for two: one asks, the other one says yes, and both begin at the same time. Who goes where is worked
-- out in the game of each one (two.lua); here it is only looked at that both can and want to.
local T, notify = Scarlett.text, Scarlett.notify
local ASKS, READY = 12000, 9000   -- how long an answer is waited for, and how long both have to get to their place
local REACH = Config.together_reach or 3.0
local byId = {}
for _, g in ipairs(Gestures) do if g.two then byId[g.id] = g end end
local asked = {}   -- who is asked -> { from, gesture, till }
local doing = {}   -- each one of both -> { with, gesture, side, ready }
local after = {}   -- who asks -> when they may ask again

local function able(player)
    local body = GetPlayerPed(player)
    return GetPlayerName(player) ~= nil and body ~= 0 and GetEntityHealth(body) > 0 and GetVehiclePedIsIn(body, false) == 0 and not doing[player]
end
local function finish(player, word)
    local mine = doing[player]
    if not mine then return end
    doing[player], doing[mine.with] = nil, nil
    for _, one in ipairs({ player, mine.with }) do if GetPlayerName(one) then TriggerClientEvent('scarlett-gestures:over', one, word) end end
end

RegisterNetEvent('scarlett-gestures:two', function(id)
    local player, g = source, byId[id]
    if not g or Config.together == false then return end
    if (after[player] or 0) > GetGameTimer() then return notify(player, T('Wait a little before asking again', 'Espera un poco antes de volver a pedirlo'), 'bad') end
    if not able(player) then return notify(player, T('Not now: you have to be on your feet', 'Ahora no: tienes que estar a pie'), 'bad') end
    for _, other in ipairs(Scarlett.near(player, REACH)) do
        if able(other.player) and not (asked[other.player] and asked[other.player].till > GetGameTimer()) then
            after[player] = GetGameTimer() + 4000
            asked[other.player] = { from = player, gesture = g, till = GetGameTimer() + ASKS }
            TriggerClientEvent('scarlett-gestures:asked', other.player, ASKS)
            notify(other.player, T('%s asks you: %s. /e yes, or its key', '%s te propone: %s. /e si, o su tecla', Scarlett.name(player), T(g.en, g.es)))
            return notify(player, T('You have asked %s: %s', 'Se lo has propuesto a %s: %s', other.name, T(g.en, g.es)))
        end
    end
    notify(player, T('There is nobody near you who can do it with you', 'No hay nadie cerca que pueda hacerlo contigo'), 'bad')
end)

RegisterNetEvent('scarlett-gestures:answer', function(yes)
    local player = source
    local mine = asked[player]
    asked[player] = nil
    if not mine or mine.till < GetGameTimer() then return end
    if yes ~= true then
        if GetPlayerName(mine.from) then notify(mine.from, T('%s does not want to', '%s no quiere', Scarlett.name(player)), 'bad') end
        return
    end
    local here, there = able(mine.from) and Scarlett.where(mine.from), able(player) and Scarlett.where(player)
    local apart = here and there and GetPlayerRoutingBucket(player) == GetPlayerRoutingBucket(mine.from) and #(here - there)
    if not apart or apart > REACH + 1.5 or math.abs(here.z - there.z) > 0.6 then
        for _, one in ipairs({ player, mine.from }) do notify(one, T('You are too far from each other, or not on the same ground', 'Estáis demasiado lejos, o no al mismo nivel del suelo'), 'bad') end
        return
    end
    local heading = apart > 0.05 and math.deg(math.atan(here.x - there.x, there.y - here.y)) % 360 or GetEntityHeading(GetPlayerPed(mine.from))
    doing[mine.from] = { with = player, gesture = mine.gesture, side = 'a' }
    doing[player] = { with = mine.from, gesture = mine.gesture, side = 'b' }
    local this = doing[player]
    for _, one in ipairs({ mine.from, player }) do TriggerClientEvent('scarlett-gestures:prepare', one, mine.gesture.id, doing[one].side, here, heading) end
    SetTimeout(READY, function() if doing[player] == this and not this.began then finish(player, 'late') end end)
end)

RegisterNetEvent('scarlett-gestures:ready', function(can)
    local mine = doing[source]
    if not mine or mine.ready then return end
    if can ~= true then return finish(source, 'cannot') end
    mine.ready = true
    local other = doing[mine.with]
    if not other.ready then return end
    mine.began, other.began = true, true
    TriggerClientEvent('scarlett-gestures:begin', source)
    TriggerClientEvent('scarlett-gestures:begin', mine.with)
end)

RegisterNetEvent('scarlett-gestures:end', function() finish(source) end)
AddEventHandler('playerDropped', function()
    local player = tonumber(source)
    finish(player, 'left')
    asked[player], after[player] = nil, nil
end)
AddEventHandler('onResourceStop', function(name)
    if name ~= GetCurrentResourceName() then return end
    for player in pairs(doing) do finish(player) end
end)

-- For other resources: who somebody is doing one with, and which one.
exports('with', function(player)
    local mine = doing[tonumber(player)]
    if mine then return mine.with, mine.gesture.id end
end)
