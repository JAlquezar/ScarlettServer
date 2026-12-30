-- Scarlett Phone (Apache-2.0). Where the name and the money of a player come from. By itself it is the server of Scarlett, the same money
-- of the panel and of the garage. If ESX or QBCore are running, it is the character that the player has chosen in them.
-- One of these for each place: owner, name, money (cash, bank), send and deposit. "number" only if it gives its own to each one, and
-- "characters" if the name of the player is not the name of who they play.
local places = {}

places.scarlett = {
    owner = function(player) return GetPlayerIdentifierByType(player, 'license') or GetPlayerIdentifier(player, 0) end,
    name = GetPlayerName,
    money = GetPlayerMoney,
    send = SendPlayerMoney,
    deposit = DepositPlayerMoney,
}

function Framework() return places.scarlett end
