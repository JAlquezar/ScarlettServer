-- Says what QBCore knows about a player, with its own functions, for FrameworkStory.cs.
local QBCore = exports['qb-core']:GetCoreObject()

RegisterCommand('story', function(_, args)
    local who = tonumber(args[1])
    local player = QBCore.Functions.GetPlayer(who)
    if not player then print('STORY ' .. who .. ' {}') return end
    local data, items = player.PlayerData, {}
    for _, item in pairs(data.items) do items[item.name] = (items[item.name] or 0) + item.amount end
    local slot
    for at, item in pairs(data.items) do if item.name == 'sandwich' then slot = item.slot or at end end
    local at = GetEntityCoords(GetPlayerPed(who))
    print('STORY ' .. who .. ' ' .. json.encode({
        place = ('%.0f %.0f %.0f in %d'):format(at.x, at.y, at.z, GetPlayerRoutingBucket(who)),
        id = data.citizenid, name = data.charinfo.firstname .. ' ' .. data.charinfo.lastname, job = data.job.name, grade = data.job.grade.level,
        cash = data.money.cash, bank = data.money.bank, items = items, slot = slot,
    }))
end, true)
RegisterNetEvent('QBCore:Server:OnPlayerLoaded', function() print('SPAWNED ' .. source) end)
