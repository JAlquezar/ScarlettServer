-- Scarlett shows chat:addMessage, chat:addSuggestion(s), chat:removeSuggestion and chat:clear by itself. This is the rest.
exports('addMessage', function(message) TriggerEvent('chat:addMessage', message) end)
exports('addSuggestion', function(...) TriggerEvent('chat:addSuggestion', ...) end)

-- The way of the old resources: author, colour and text.
RegisterNetEvent('chatMessage', function(author, colour, text)
    local args = { text }
    if author and author ~= '' then args = { author, text } end
    TriggerEvent('chat:addMessage', { color = colour, args = args })
end)

TriggerServerEvent('chat:init')
