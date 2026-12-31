-- Says what ESX knows about a player, with its own functions, for FrameworkStory.cs.
local ESX = exports['es_extended']:getSharedObject()

local function tell(who)
    local player = ESX.GetPlayerFromId(who)
    if not player then print('STORY ' .. who .. ' {}') return end
    local items = {}
    for _, item in pairs(player.getInventory()) do if item.count > 0 then items[item.name] = item.count end end
    local at = GetEntityCoords(GetPlayerPed(who))
    print('STORY ' .. who .. ' ' .. json.encode({
        place = ('%.0f %.0f %.0f in %d'):format(at.x, at.y, at.z, GetPlayerRoutingBucket(who)),
        id = player.identifier, name = player.getName(), job = player.getJob().name, grade = player.getJob().grade,
        cash = player.getMoney(), bank = player.getAccount('bank').money, items = items, model = 0,
    }))
end

RegisterCommand('story', function(_, args) tell(tonumber(args[1])) end, true)
AddEventHandler('esx:onPlayerSpawn', function() print('SPAWNED ' .. source) end)
RegisterNetEvent('esx:onPlayerSpawn')

-- es_extended brings the items, and what happens on using one is written by each server.
ESX.RegisterUsableItem('bread', function(who)
    ESX.GetPlayerFromId(who).removeInventoryItem('bread', 1)
    print('EATEN ' .. who)
end)
