-- Scarlett (Apache-2.0). Where the name and the money of a player come from. By itself it is the server of Scarlett, the same money of the
-- panel. If ESX or QBCore are running, it is the character that the player has chosen in them, and its money is moved by their own
-- functions: this file does not write in their tables. The phone and the resource "scarlett" have the same file, each one its copy.
--
--   set scarlett_phone_money auto        what is running (this is how it comes)
--   set scarlett_phone_money scarlett    the money of Scarlett, also with ESX or QBCore. Or "esx", or "qbcore"
--
-- One of these for each place: owner, name, money (cash, bank), send, deposit, withdraw, take and give. "number" only if it gives its own
-- to each one, and "characters" if the name of the player is not the name of who they play.
--   take (player, amount, why)             from the cash first and the rest from the bank. All of it or nothing
--   give (player, amount, why, 'bank')     in cash, or in the bank
--
-- Every movement of the money of a player, whoever made it, comes out of here as one event of the server:
--   scarlett-phone:moneyMoved (player, cash, bank, why, resource)       the changes: -50 is what they no longer have
--   scarlett-phone:character (player)                                    who plays that player is known, or is another one
-- In the resource "scarlett" they are scarlett:money and scarlett:character.
local CORE = GetCurrentResourceName() == 'scarlett'
local MOVED = CORE and 'scarlett:money' or 'scarlett-phone:moneyMoved'
local CHARACTER = CORE and 'scarlett:character' or 'scarlett-phone:character'

local places = {}
local moved, changed  -- below: they say what moved

places.scarlett = {
    owner = function(player) return GetPlayerIdentifierByType(player, 'license') or GetPlayerIdentifier(player, 0) end,
    name = GetPlayerName,
    money = GetPlayerMoney,
    send = SendPlayerMoney,
    deposit = DepositPlayerMoney,
    withdraw = WithdrawPlayerMoney,
    take = TakePlayerMoney,
    give = function(player, amount, why, to) return (to == 'bank' and GivePlayerBankMoney or GivePlayerMoney)(player, amount, why) end,
}

-- ---------------------------------------------------------------- what ESX and QBCore have in common

-- The object of the framework, asked for once. It is another one when that resource starts again.
local function shared(resource, ask)
    local object
    AddEventHandler('onResourceStop', function(name) if name == resource then object = nil end end)
    return function()
        if GetResourceState(resource) ~= 'started' then return nil end
        if not object then
            local ok, got = pcall(ask)
            object = ok and got or nil
        end
        return object
    end
end

-- From one account to another, all of it or nothing. Neither of the two frameworks does this in one step, so what the balance says is what
-- counts: some of their versions do not answer whether they took it, and QBCore lets the bank go below zero.
local function move(from, to, amount, why)
    local before = from.read()
    if not before or before < amount then return false end
    local ok, problem = pcall(from.take, amount, why)
    if not ok or (from.read() or before) > before - amount then
        if not ok then print('the money could not be taken: ' .. tostring(problem)) end
        return false
    end
    local had = to.read()
    ok, problem = pcall(to.give, amount, why)
    if ok and had and (to.read() or had) >= had + amount then return true end
    print('the money could not be given, and it goes back: ' .. tostring(problem))
    pcall(from.give, amount, 'it could not be sent')
    return false
end

local held = false  -- while the two halves of a movement are done, so that it is told as one

local function between(place, account)
    local function once(act, from, to, amount, why, ...)
        if not from or not to then return false end
        held = true
        local ok, done = pcall(act, from, to, amount, why)
        held = false
        if not ok then print('the money was not moved: ' .. tostring(done)) end
        for _, player in ipairs({ ... }) do changed(place, player, why) end
        return ok and done == true
    end
    place.send = function(from, to, amount, why) return once(move, account(from, 'bank'), account(to, 'bank'), amount, why, from, to) end
    place.deposit = function(player, amount, why) return once(move, account(player, 'cash'), account(player, 'bank'), amount, why, player) end
    place.withdraw = function(player, amount, why) return once(move, account(player, 'bank'), account(player, 'cash'), amount, why, player) end

    -- What leaves, and what arrives, seen in the balance and not in what they answer.
    local function out(from, amount, why)
        local before = from.read()
        local ok, problem = pcall(from.take, amount, why)
        if not ok then print('the money could not be taken: ' .. tostring(problem)) end
        return (from.read() or before) <= before - amount
    end
    local function take(cash, bank, amount, why)
        local inHand, saved = math.max(0, cash.read() or 0), math.max(0, bank.read() or 0)
        if inHand + saved < amount then return false end
        local first = math.min(inHand, amount)
        if first > 0 and not out(cash, first, why) then return false end
        if first == amount or out(bank, amount - first, why) then return true end
        if first > 0 then pcall(cash.give, first, 'it could not be paid') end
        return false
    end
    place.take = function(player, amount, why) return once(take, account(player, 'cash'), account(player, 'bank'), amount, why, player) end
    place.give = function(player, amount, why, where)
        local to = account(player, where == 'bank' and 'bank' or 'cash')
        return once(function()
            local had = to.read() or 0
            local ok, problem = pcall(to.give, amount, why)
            if not ok then print('the money could not be given: ' .. tostring(problem)) end
            return (to.read() or had) >= had + amount
        end, to, to, amount, why, player)
    end
end

-- ---------------------------------------------------------------- ESX

do
    local esx = shared('es_extended', function() return exports['es_extended']:getSharedObject() end)
    local function person(player) local core = esx() return core and core.GetPlayerFromId(player) end
    local names = { cash = 'money', bank = 'bank' }
    local function account(player, which)
        local one = person(player)
        return one and {
            read = function() local at = one.getAccount(names[which]) return at and tonumber(at.money) end,
            take = function(amount, why) return one.removeAccountMoney(names[which], amount, why) end,
            give = function(amount, why) return one.addAccountMoney(names[which], amount, why) end,
        }
    end
    places.esx = {
        resource = 'es_extended', characters = true,
        owner = function(player) local one = person(player) return one and one.identifier and 'esx:' .. one.identifier end,
        name = function(player) local one = person(player) return one and one.getName() or GetPlayerName(player) end,
        money = function(player)
            local cash, bank = account(player, 'cash'), account(player, 'bank')
            if not cash then return nil end
            return math.floor(cash.read() or 0), math.floor(bank.read() or 0)
        end,
    }
    between(places.esx, account)
end

-- ---------------------------------------------------------------- QBCore

do
    local qb = shared('qb-core', function() return exports['qb-core']:GetCoreObject() end)
    local function person(player) local core = qb() return core and core.Functions.GetPlayer(player) end
    local function account(player, which)
        local one = person(player)
        return one and {
            read = function() local now = person(player) return now and tonumber(now.PlayerData.money[which]) end,
            take = function(amount, why) return one.Functions.RemoveMoney(which, amount, why) end,
            give = function(amount, why) return one.Functions.AddMoney(which, amount, why) end,
        }
    end
    places.qbcore = {
        resource = 'qb-core', characters = true,
        owner = function(player) local one = person(player) return one and one.PlayerData.citizenid and 'qb:' .. one.PlayerData.citizenid end,
        name = function(player)
            local one = person(player)
            local who = one and one.PlayerData.charinfo
            return who and who.firstname and (who.firstname .. ' ' .. (who.lastname or '')) or GetPlayerName(player)
        end,
        -- It gives a number to each character, and it is the one that its own resources write.
        number = function(player)
            local one = person(player)
            local digits = one and one.PlayerData.charinfo and tostring(one.PlayerData.charinfo.phone or ''):gsub('%D', '')
            return digits and #digits >= 3 and #digits <= 15 and digits or nil
        end,
        money = function(player)
            local one = person(player)
            if not one then return nil end
            local money = one.PlayerData.money
            return math.floor(tonumber(money.cash) or 0), math.floor(tonumber(money.bank) or 0)
        end,
    }
    between(places.qbcore, account)
end

-- ---------------------------------------------------------------- which one

local seen  -- the framework that was running. While it starts again nobody has a character, and the money is not the one of another place

function Framework()
    local wanted = GetConvar('scarlett_phone_money', 'auto')
    if places[wanted] then return places[wanted] end
    for _, name in ipairs({ 'esx', 'qbcore' }) do
        if GetResourceState(places[name].resource) == 'started' then seen = places[name] return seen end
    end
    return seen or places.scarlett
end

-- ---------------------------------------------------------------- what moved, whoever did it

function moved(player, cash, bank, why, resource)
    if cash ~= 0 or bank ~= 0 then TriggerEvent(MOVED, player, cash, bank, tostring(why or ''), tostring(resource or '')) end
end

AddEventHandler('scarlett:moneyMoved', function(player, cash, bank, why, resource)
    if Framework() == places.scarlett then moved(player, cash, bank, why, resource) end
end)

-- ESX and QBCore say how much went in or out, except when the balance is written anew. The last one that was seen says the difference.
local last = {}  -- player -> { cash, bank, whose }

function changed(place, player, why)
    player = tonumber(player)
    if held or not player or Framework() ~= place then return end
    local who = place.owner(player)
    local cash, bank = place.money(player)
    local before = last[player]
    last[player] = who and cash and { cash, bank, who } or nil
    if before and last[player] and before[3] == who then moved(player, cash - before[1], bank - before[2], why, place.resource) end
end

-- From here on the money of this player is followed. server.lua calls it, too, when it sees them for the first time.
function FollowMoney(player)
    local place = Framework()
    if place.resource and not last[player] then changed(place, player) end
end

for _, event in ipairs({ 'esx:addAccountMoney', 'esx:removeAccountMoney', 'esx:setAccountMoney' }) do
    AddEventHandler(event, function(player, _, _, why) changed(places.esx, player, why) end)
end
local function chosen(place, player)
    changed(place, player)
    if tonumber(player) and Framework() == place then TriggerEvent(CHARACTER, tonumber(player)) end
end
AddEventHandler('esx:playerLoaded', function(player) chosen(places.esx, player) end)
AddEventHandler('QBCore:Server:OnMoneyChange', function(player, _, _, _, why) changed(places.qbcore, player, why) end)
AddEventHandler('QBCore:Server:PlayerLoaded', function(one) chosen(places.qbcore, one and one.PlayerData and one.PlayerData.source) end)
AddEventHandler('playerDropped', function() last[tonumber(source)] = nil end)
