-- exports.chat:addMessage(player, message): player -1 for everybody. A message is a text or { args = { author, text } }.
exports('addMessage', function(player, message)
    if message == nil then player, message = -1, player end
    TriggerClientEvent('chat:addMessage', player, message)
end)
exports('addSuggestion', function(player, ...) TriggerClientEvent('chat:addSuggestion', player, ...) end)

-- What a player may write after "/", so that the chat can show it while they type.
local function tellCommands(player)
    local list = {}
    for _, command in ipairs(GetRegisteredCommands()) do
        if IsPlayerAceAllowed(player, 'command.' .. command.name) then list[#list + 1] = { name = '/' .. command.name, help = '' } end
    end
    TriggerClientEvent('chat:addSuggestions', player, list)
end

RegisterNetEvent('chat:init', function() tellCommands(source) end)

-- Many resources start at once: one answer for all of them.
local pending = false
AddEventHandler('onServerResourceStart', function()
    if pending then return end
    pending = true
    SetTimeout(1000, function()
        pending = false
        for _, player in ipairs(GetPlayers()) do tellCommands(player) end
    end)
end)
