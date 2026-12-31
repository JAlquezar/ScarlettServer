-- exports.chat:addMessage(player, message): player -1 for everybody. A message is a text or { args = { author, text } }.
exports('addMessage', function(player, message)
    if message == nil then player, message = -1, player end
    TriggerClientEvent('chat:addMessage', player, message)
end)
exports('addSuggestion', function(player, ...) TriggerClientEvent('chat:addSuggestion', player, ...) end)

-- What a player may write after "/", so that the chat can show it while they type.
local explained = {}  -- by order, its forms

local function tellCommands(player)
    local list = {}
    for _, command in ipairs(GetRegisteredCommands()) do
        if IsPlayerAceAllowed(player, 'command.' .. command.name) then
            local forms = explained[command.name:lower()] or { { name = '/' .. command.name, help = '' } }
            for _, form in ipairs(forms) do
                if not form.ace or IsPlayerAceAllowed(player, form.ace) then list[#list + 1] = { name = form.name, help = form.help, params = form.params } end
            end
        end
    end
    TriggerClientEvent('chat:addSuggestions', player, list)
end

RegisterNetEvent('chat:init', function() tellCommands(source) end)

-- Many resources start at once: one answer for all of them.
local pending = false
local function tellAll()
    if pending then return end
    pending = true
    SetTimeout(1000, function()
        pending = false
        for _, player in ipairs(GetPlayers()) do tellCommands(player) end
    end)
end
AddEventHandler('onServerResourceStart', tellAll)

-- exports.chat:describe('/group invite', 'Asks somebody in', { { name = 'player', type = 'player' } })
-- Only who may use the order sees it. help, and the name and the help of what goes after it, are a text or one for each language:
-- { en = '...', es = '...' }. An order with several forms is described once for each one. ace: a permission that this form needs besides
-- the one of the order.
local function describe(name, help, params, ace)
    name = '/' .. tostring(name):gsub('^/', '')
    local command = (name:match('^/(%S+)') or ''):lower()
    if command == '' then return end
    local forms = explained[command] or {}
    explained[command] = forms
    local at = #forms + 1
    for i, form in ipairs(forms) do if form.name == name then at = i end end
    forms[at] = { name = name, help = help or '', params = params, ace = ace }
    tellAll()
end
exports('describe', describe)

-- The same without asking whether this resource is on. Whoever hears chat:ready says it again: this one may start later.
AddEventHandler('chat:describe', describe)
TriggerEvent('chat:ready')
