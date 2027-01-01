-- Says what the inventory and the voice know about a player, with their own functions, for FrameworkStory.Ox.cs.
local ESX = exports['es_extended']:getSharedObject()

local function tell(who)
    local player = ESX.GetPlayerFromId(who)
    if not player then print('STORY ' .. who .. ' {}') return end
    local items, slots = {}, {}
    for at, item in pairs(exports.ox_inventory:GetInventoryItems(who) or {}) do
        items[item.name] = (items[item.name] or 0) + item.count
        slots[#slots + 1] = ('%s=%s'):format(at, item.name)
    end
    table.sort(slots)
    print('STORY ' .. who .. ' ' .. json.encode({
        id = player.identifier, name = player.getName(), job = player.getJob().name, grade = player.getJob().grade,
        cash = player.getMoney(), bank = player.getAccount('bank').money, items = items, place = table.concat(slots, ' '),
    }))
end

RegisterCommand('story', function(_, args) tell(tonumber(args[1])) end, true)
RegisterCommand('ox', function(_, args)
    local what, who = args[1], tonumber(args[2])
    if what == 'give' then print('OX give', exports.ox_inventory:AddItem(who, args[3], tonumber(args[4])))
    elseif what == 'count' then print('OX count', exports.ox_inventory:Search('stash:story', 'count', args[2]) or exports.ox_inventory:GetItemCount('story', args[2]))
    elseif what == 'ask' then CreateThread(function() print('OX ask', lib.callback.await('story:ask', who, 20)) end)
    elseif what == 'notify' then lib.notify(who, { title = 'Story', description = 'From the server' })
    elseif what == 'voice' then
        local list = {}
        for id in pairs(exports['pma-voice']:getPlayersInRadioChannel(tonumber(args[3]))) do list[#list + 1] = id end
        table.sort(list)
        print('OX voice', Player(who).state.radioChannel, Player(who).state.callChannel, table.concat(list, '+'))
    end
end, true)

lib.callback.register('story:double', function(source, n) return n * 2, source end)
exports.ox_inventory:RegisterStash('story', 'Story', 20, 50000, false)
AddEventHandler('esx:onPlayerSpawn', function() print('SPAWNED ' .. source) end)
RegisterNetEvent('esx:onPlayerSpawn')
