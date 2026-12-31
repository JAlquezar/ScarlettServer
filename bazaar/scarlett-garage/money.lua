-- Scarlett (Apache-2.0). The money that is paid with. With the resource "scarlett" it is the one that this server uses: the one of Scarlett,
-- of ESX or of QBCore. Without it, as in a server from before, the one of Scarlett. scarlett-races has the same file.
local function core() return GetResourceState('scarlett') == 'started' and exports.scarlett or nil end

Money = {
    get = function(player) if core() then return core():GetMoney(player) end return GetPlayerMoney(player) end,
    take = function(player, amount, why) if core() then return core():TakeMoney(player, amount, why) end return TakePlayerMoney(player, amount, why) end,
    give = function(player, amount, why) if core() then return core():GiveMoney(player, amount, why) end return GivePlayerMoney(player, amount, why) end,
}
