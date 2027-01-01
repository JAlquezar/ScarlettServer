-- Scarlett Heists (Apache-2.0). The bag of what is stolen: who carries it, when it is theirs, and where it falls.
local T, notify = Scarlett.text, Scarlett.notify
-- set scarlett_heists_minute 1000: a minute lasts a second. To try the times without waiting.
MINUTE = math.max(20, GetConvarInt('scarlett_heists_minute', 60000))
local GROUND = 0.9  -- from the middle of a body to its feet

local bags, fallen = {}, {}  -- player -> { amount, from, till, worn, at, bucket }, and the number of what is placed -> { amount, from, till }

function Alive(player) return GetPlayerName(player) ~= nil and GetEntityHealth(GetPlayerPed(player)) > 0 end
-- The roleplay of Scarlett, when it is on.
function Roleplay() return GetResourceState('scarlett-roleplay') == 'started' and exports['scarlett-roleplay'] or nil end

local function off(player)
    local bag = bags[player]
    bags[player] = nil
    if bag and bag.worn then ScarlettRemovePlaced(bag.worn) end
    return bag
end

local function pick(player, number)
    local bag = fallen[number]
    if not bag then return end
    fallen[number] = nil
    Scarlett.target('bag' .. number)
    ScarlettRemovePlaced(number)
    if Roleplay() and Roleplay():IsPolice(player) then
        local own = math.floor(bag.amount * Config.bag.reward)
        if own > 0 then Scarlett.money.give(player, own, 'heists: reward', 'bank') end
        return notify(player, T('You take back %s. Your reward is %s, in the bank', 'Recuperas %s. Tu recompensa es de %s, en el banco', Scarlett.cash(bag.amount), Scarlett.cash(own)), 'good')
    end
    Loot(player, bag.amount, bag.from)
    notify(player, T('You pick up a bag with %s', 'Coges una bolsa con %s', Scarlett.cash(bag.amount)), 'good')
end

local function drop(player)
    local bag = off(player)
    if not bag then return end
    local number = ScarlettPlaceObject(Config.bag.model, bag.at.x, bag.at.y, bag.at.z - GROUND, 0.0, { bucket = bag.bucket, solid = false })
    if number == 0 then return end
    fallen[number] = { amount = bag.amount, from = bag.from, till = GetGameTimer() + Config.bag.ground * MINUTE }
    Scarlett.target('bag' .. number, { placed = number, label = T('Pick up the bag', 'Coger la bolsa'), use = function(who) pick(who, number) end })
    if GetPlayerName(player) then notify(player, T('You have dropped the bag', 'Se te ha caído la bolsa'), 'bad') end
end

local watching = false
local function watch()
    if watching then return end
    watching = true
    CreateThread(function()
        while next(bags) or next(fallen) do
            local now = GetGameTimer()
            for player, bag in pairs(bags) do
                local at = Scarlett.where(player)
                if at then bag.at, bag.bucket = at, GetPlayerRoutingBucket(player) end
                if not Alive(player) then drop(player)
                elseif now >= bag.till and #(bag.at - bag.from) >= Config.bag.away and Scarlett.money.give(player, bag.amount, 'heists: loot') then
                    off(player)
                    notify(player, T('Nobody follows the money: %s is yours', 'Nadie sigue el dinero: %s son tuyos', Scarlett.cash(bag.amount)), 'good')
                end
            end
            for number, bag in pairs(fallen) do
                if now >= bag.till then
                    fallen[number] = nil
                    Scarlett.target('bag' .. number)
                    ScarlettRemovePlaced(number)
                end
            end
            Wait(250)
        end
        watching = false
    end)
end

-- More for the bag of a player. from: where it was stolen.
function Loot(player, amount, from)
    local bag = bags[player]
    if not bag then
        local how = Config.bag
        bag = { amount = 0, at = Scarlett.where(player) or from, bucket = GetPlayerRoutingBucket(player) }
        bag.worn = ScarlettAttachObject(GetPlayerPed(player), how.model, how.bone, how.at.x, how.at.y, how.at.z, how.turn.x, how.turn.y, how.turn.z)
        bags[player] = bag
    end
    bag.amount, bag.from, bag.till = bag.amount + amount, from, GetGameTimer() + Config.bag.minutes * MINUTE
    watch()
end
exports('GetLoot', function(player) local bag = bags[tonumber(player)] return bag and bag.amount or 0 end)

AddEventHandler('playerDropped', function() drop(tonumber(source)) end)
AddEventHandler('onResourceStop', function(name)
    if name ~= GetCurrentResourceName() then return end
    for player, bag in pairs(bags) do Scarlett.money.give(player, bag.amount, 'heists: loot') end
end)
