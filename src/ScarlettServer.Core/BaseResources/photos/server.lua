-- Photos (Apache-2.0). requestClientScreenshot: a photo of the game of a player, that comes in pieces.
local MOST, PATIENCE = 240000, 30000   -- letters of a whole photo, and milliseconds that it is waited for
local waiting, last, told = {}, 0, {}  -- by its ticket: { player, callback, pieces, count, size }

local function finish(ticket, why, data)
    local one = waiting[ticket]
    if not one then return end
    waiting[ticket] = nil
    local ok, fault = pcall(one.callback, why or false, data)
    if not ok then print('requestClientScreenshot: ' .. tostring(fault)) end
end

-- (player, options, callback(err, data)). data is 'data:image/jpeg;base64,...'.
exports('requestClientScreenshot', function(player, options, callback)
    player = tonumber(player)
    options = type(options) == 'table' and options or {}
    if options.fileName and not told.file then
        told.file = true
        print('requestClientScreenshot: fileName is not used. The photo comes in the second value of the callback, and SaveResourceFile can keep it')
    end
    last = last + 1
    local ticket = last
    waiting[ticket] = { player = player, callback = callback, pieces = {}, count = 0, size = 0 }
    if not player or not GetPlayerName(player) then return finish(ticket, 'there is no player with that number') end
    for other, one in pairs(waiting) do
        if other ~= ticket and one.player == player then return finish(ticket, 'there is already one of that player on its way') end
    end
    local best = type(options.quality) == 'number' and math.max(0.1, math.min(1.0, options.quality)) or 0.7
    TriggerClientEvent('photos:ask', player, ticket, MOST, best)
    SetTimeout(PATIENCE, function() finish(ticket, 'it did not come') end)
end)

-- Only what was asked for, from who was asked, in order and up to its size.
RegisterNetEvent('photos:piece', function(ticket, index, count, data)
    local one = waiting[ticket]
    if not one or one.player ~= source or type(data) ~= 'string' then return end
    if index == 0 then return finish(ticket, 'the game of the player says: ' .. data:sub(1, 120):gsub('%c', ' ')) end
    one.size = one.size + #data
    if index ~= #one.pieces + 1 or type(count) ~= 'number' or count > 64 or (one.count ~= 0 and one.count ~= count) or one.size > MOST then return finish(ticket, 'it came broken') end
    one.count = count
    one.pieces[index] = data
    if index < count then return end
    local whole = table.concat(one.pieces)
    if not whole:find('^data:image/jpeg;base64,/9j/[%w+/]+=*$') then return finish(ticket, 'it is not a photo') end
    finish(ticket, nil, whole)
end)

AddEventHandler('playerDropped', function()
    for ticket, one in pairs(waiting) do if one.player == source then finish(ticket, 'the player left') end end
end)
