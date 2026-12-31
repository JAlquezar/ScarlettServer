-- Scarlett, the core (Apache-2.0). The other resources use it through lib.lua, that explains each thing. Here everything that a player
-- sends is looked at again: their game only says which line of which menu.
local function caller() return GetInvokingResource() or GetCurrentResourceName() end

exports('notify', function(player, text, tone) TriggerClientEvent('scarlett:notify', player, text, tone) end)

-- ---------------------------------------------------------------- menus. Their owner keeps what each line does; here is only what may be answered

local menus, last = {}, 0  -- player -> { token, resource, options, at, reach }
local LETTERS, MOST = 100, 1000000000

local function tellClosed(player)
    local was = menus[player]
    menus[player] = nil
    if was then TriggerEvent('scarlett:picked', was.resource, player, was.token, -1) end
end

exports('openMenu', function(player, menu)
    player = tonumber(player)
    if not player or not GetPlayerName(player) then return nil end
    if menus[player] and menus[player].resource ~= caller() then tellClosed(player) end
    last = last + 1
    menus[player] = { token = last, resource = caller(), options = menu.options, at = menu.at, reach = menu.reach or 6.0 }
    TriggerClientEvent('scarlett:menu', player, last, menu)
    return last
end)

exports('closeMenu', function(player)
    player = tonumber(player)
    if not menus[player] or menus[player].resource ~= caller() then return end
    menus[player] = nil
    TriggerClientEvent('scarlett:menu', player)
end)

-- What was chosen or written, or nothing if that line cannot be answered like that.
local function answer(option, value)
    if option.off then return false end
    if option.choices then return math.type(value) == 'integer' and option.choices[value] ~= nil, value end
    local ask = option.ask
    if not ask then return true end
    if ask.type == 'number' then
        value = type(value) ~= 'table' and math.tointeger(tonumber(value)) or nil
        return value ~= nil and value >= (ask.min or 1) and value <= (ask.max or MOST), value
    end
    if type(value) ~= 'string' then return false end
    value = value:gsub('%c', ' '):gsub('^%s+', ''):gsub('%s+$', '')
    return value ~= '' and utf8.len(value) ~= nil and utf8.len(value) <= (ask.length or LETTERS), value
end

RegisterNetEvent('scarlett:menu:pick', function(token, index, value)
    local player = tonumber(source)
    local mine = menus[player]
    if not mine or math.type(token) ~= 'integer' or mine.token ~= token or math.type(index) ~= 'integer' then return end
    if index == -1 then return tellClosed(player) end
    if index ~= 0 then
        local option = mine.options[index]
        local fine, clean
        if option then fine, clean = answer(option, value) end
        if not fine then return end
        value = clean
        if mine.at and #(GetEntityCoords(GetPlayerPed(player)) - mine.at) > mine.reach then
            tellClosed(player)
            TriggerClientEvent('scarlett:menu', player)
            return TriggerClientEvent('scarlett:notify', player, Scarlett.text('You are too far away', 'Estás demasiado lejos'), 'bad')
        end
    end
    mine.token = nil  -- only once
    TriggerEvent('scarlett:picked', mine.resource, player, token, index, value)
end)

-- ---------------------------------------------------------------- who is held: their game keeps them still, and here they do nothing with their hands

local held = {}  -- player -> the resource that holds them
function IsHeld(player)
    if not held[player] then return false end
    TriggerClientEvent('scarlett:notify', player, Scarlett.text('You cannot do that now', 'Ahora no puedes hacer eso'), 'bad')
    return true
end
exports('HoldPlayer', function(player, on)
    player = tonumber(player)
    if not player or not GetPlayerName(player) then return false end
    held[player] = on and caller() or nil
    TriggerClientEvent('scarlett:hold', player, on == true)
    return true
end)

-- ---------------------------------------------------------------- the money, and who plays

local function amountOf(amount) amount = math.tointeger(tonumber(amount)) return amount and amount >= 1 and amount <= MOST and amount end
local function moving(what)
    return function(player, amount, why, ...)
        player, amount = tonumber(player), amountOf(amount)
        if not player or not amount then return false end
        return Framework()[what](player, amount, tostring(why or caller()), ...) == true
    end
end
exports('TakeMoney', moving('take'))
exports('GiveMoney', moving('give'))
exports('DepositMoney', moving('deposit'))
exports('WithdrawMoney', moving('withdraw'))
exports('GetMoney', function(player) return Framework().money(tonumber(player)) end)
exports('GetOwner', function(player) return Framework().owner(tonumber(player)) end)
exports('GetName', function(player) return Framework().name(tonumber(player)) end)

local function showMoney(player, inHand, saved)
    local cash, bank = Framework().money(player)
    if cash then TriggerClientEvent('scarlett:money', player, cash, bank, inHand or 0, saved or 0) end
end
AddEventHandler('scarlett:money', function(player, cash, bank) showMoney(tonumber(player), cash, bank) end)

Scarlett.command('cash', { help = Scarlett.text('What you have in your pocket and in the bank', 'Lo que llevas encima y lo que tienes en el banco') }, function(player) showMoney(player) end)

-- ---------------------------------------------------------------- what is kept of each player

local kept, whose = {}, {}  -- owner -> what is kept, player -> the last owner

function Kept(player)
    local owner = Framework().owner(player)
    if not owner then return nil end
    if whose[player] and whose[player] ~= owner then kept[whose[player]] = nil end
    whose[player] = owner
    if not kept[owner] then
        local fine, before = pcall(json.decode, GetResourceKvpString('data:' .. owner) or '{}')
        kept[owner] = fine and type(before) == 'table' and before or {}
    end
    return kept[owner], owner
end

function Keep(player, key, value)
    local all, owner = Kept(player)
    if not all then return false end
    all[key] = value
    SetResourceKvp('data:' .. owner, json.encode(all))
    return true
end

exports('GetData', function(player, key) local all = Kept(tonumber(player)) return all and all[tostring(key)] end)
exports('SetData', function(player, key, value) return Keep(tonumber(player), tostring(key), value) end)

-- ---------------------------------------------------------------- the ones who come and go

local function follow(player) if FollowMoney then FollowMoney(tonumber(player)) end end
AddEventHandler('playerJoining', function() follow(source) end)
for _, player in ipairs(GetPlayers()) do follow(player) end

AddEventHandler('playerDropped', function()
    local player = tonumber(source)
    menus[player], held[player] = nil, nil
    if whose[player] then kept[whose[player]] = nil end
    whose[player] = nil
end)

AddEventHandler('onResourceStop', function(name)
    for player, resource in pairs(held) do if resource == name then held[player] = nil TriggerClientEvent('scarlett:hold', player, false) end end
    for player, menu in pairs(menus) do
        if menu.resource == name and name ~= GetCurrentResourceName() then
            menus[player] = nil
            TriggerClientEvent('scarlett:menu', player)
        end
    end
end)
