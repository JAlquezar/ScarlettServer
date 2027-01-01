-- What a script of a server does with ox_lib, ox_inventory, ox_target and pma-voice in the game, for FrameworkStory.Ox.cs.
lib.callback.register('story:ask', function(n) return n + 1, cache.serverId end)

RegisterNetEvent('ox_inventory:createDrop', function(id) print('TRY drop', id) end)

RegisterCommand('oxtry', function(_, args)
    local what = args[1]
    if what == 'callback' then print('TRY callback', lib.callback.await('story:double', false, 21))
    elseif what == 'dialog' then
        local answer = lib.inputDialog('Story', { { type = 'input', label = 'Name' }, { type = 'number', label = 'Age' } })
        print('TRY dialog', answer and answer[1], answer and answer[2])
    elseif what == 'menu' then
        lib.registerContext({ id = 'story', title = 'Story', options = { { title = 'One', onSelect = function() print('TRY menu', 'one') end } } })
        lib.showContext('story')
    elseif what == 'progress' then print('TRY progress', lib.progressBar({ duration = 300, label = 'Story' }))
    elseif what == 'stash' then print('TRY stash', exports.ox_inventory:openInventory('stash', 'story'))
    elseif what == 'open' then print('TRY open', exports.ox_inventory:openInventory('drop', args[2]))
    elseif what == 'search' then print('TRY search', exports.ox_inventory:Search('count', args[2]))
    elseif what == 'radio' then exports['pma-voice']:setRadioChannel(tonumber(args[2])) exports['pma-voice']:setCallChannel(tonumber(args[3]))
    elseif what == 'zone' then
        local at = GetEntityCoords(cache.ped)
        lib.zones.box({ coords = at + vec3(30, 0, 0), size = vec3(4, 4, 4), rotation = 45, onEnter = function() print('TRY zone', 'in') end, onExit = function() print('TRY zone', 'out') end })
        lib.zones.poly({ points = { vec3(at.x + 28, at.y - 2, at.z), vec3(at.x + 32, at.y - 2, at.z), vec3(at.x + 30, at.y + 3, at.z) }, thickness = 4, onEnter = function() print('TRY poly', 'in') end })
        print('TRY zone', 'made', ('%.1f %.1f %.1f'):format(at.x, at.y, at.z))
    elseif what == 'target' then
        exports.ox_target:addGlobalVehicle({ { name = 'story', label = 'Story', onSelect = function() print('TRY target', 'chosen') end } })
        print('TRY target', exports.ox_target:zoneExists(exports.ox_target:addBoxZone({ coords = GetEntityCoords(cache.ped), size = vec3(1, 1, 1), options = { { label = 'Here' } } })))
    end
end)
