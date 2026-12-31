-- Scarlett (Apache-2.0). The money that each player sees, and what they do with it in the places of the game itself: its shops, its workshops
-- and its cash machines. Their game says how much, and here it is charged to the money of the server, the one of Scarlett, ESX or QBCore.
--   setr scarlett_game_money off   the money of the game goes on apart, as before
--   set scarlett_loot 500          what they earn in the game counts, up to this much each minute. As it comes, 0: what the game gives goes away,
--                                  because each game decides it by itself and nobody could look at it
local MOST = 1000000000
local function amountOf(amount) amount = math.tointeger(tonumber(amount)) return amount and amount >= 1 and amount <= MOST and amount end
local function on() return GetConvar('scarlett_game_money', 'on') ~= 'off' end
local function why(en, es) return Scarlett.read(Scarlett.text(en, es)) end

function ShowMoney(player, inHand, saved, asks)
    local cash, bank = Framework().money(player)
    if cash then TriggerClientEvent('scarlett:money', player, cash, bank, inHand or 0, saved or 0, asks) end
end
AddEventHandler('scarlett:money', function(player, cash, bank) ShowMoney(tonumber(player), cash, bank) end)
AddEventHandler('scarlett:character', function(player) ShowMoney(tonumber(player)) end)
RegisterNetEvent('scarlett:here', function() ShowMoney(tonumber(source)) end)

Scarlett.command('cash', { help = Scarlett.text('What you have in your pocket and in the bank', 'Lo que llevas encima y lo que tienes en el banco') }, function(player) ShowMoney(player, 0, 0, true) end)

-- Whatever comes out of each one, their game is told what there is: it has already moved its own.
local function said(name, act)
    RegisterNetEvent(name, function(...)
        local player = tonumber(source)
        if on() then act(player, ...) end
        ShowMoney(player)
    end)
end

said('scarlett:game:spent', function(player, amount, driving)
    amount = amountOf(amount)
    local cash, bank = Framework().money(player)
    if not amount or not cash then return end
    amount = math.min(amount, math.max(0, cash) + math.max(0, bank))
    if amount > 0 then Framework().take(player, amount, driving == true and why('Workshop', 'Taller') or why('Shop', 'Tienda')) end
end)

-- More than zero goes into the bank, and less comes out of it.
said('scarlett:game:moved', function(player, saved)
    local amount = type(saved) == 'number' and amountOf(math.abs(saved))
    if amount then Framework()[saved > 0 and 'deposit' or 'withdraw'](player, amount, why('Cash machine', 'Cajero')) end
end)

local earned = {}  -- player -> { minute, amount }
said('scarlett:game:earned', function(player, amount)
    local most, minute = GetConvarInt('scarlett_loot', 0), GetGameTimer() // 60000
    amount = amountOf(amount)
    if not amount or most <= 0 then return end
    local mine = earned[player]
    if not mine or mine.minute ~= minute then mine = { minute = minute, amount = 0 } earned[player] = mine end
    amount = math.min(amount, most - mine.amount)
    if amount <= 0 then return end
    mine.amount = mine.amount + amount
    Framework().give(player, amount, why('Found in the street', 'Encontrado en la calle'))
end)
AddEventHandler('playerDropped', function() earned[tonumber(source)] = nil end)
