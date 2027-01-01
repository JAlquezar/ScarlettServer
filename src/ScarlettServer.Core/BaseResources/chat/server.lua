-- exports.chat:addMessage(player, message): player -1 for everybody. A message is a text or { args = { author, text } }.
exports('addMessage', function(player, message)
    if message == nil then player, message = -1, player end
    TriggerClientEvent('chat:addMessage', player, message)
end)
exports('addSuggestion', function(player, ...) TriggerClientEvent('chat:addSuggestion', player, ...) end)

-- ---------------------------------------------------------------- a line for one person

local with, lately = {}, {}  -- by player: the last one they spoke with, and when they wrote
local MOST_LETTERS, EACH_SECOND = 180, 3

-- A number, a name, or how a name begins when nobody else's begins like that.
local function find(text)
    local number = tonumber(text)
    if number and GetPlayerName(number) then return math.tointeger(number) end
    local wanted, begins = tostring(text):lower(), {}
    if wanted == '' then return nil end
    for _, player in ipairs(GetPlayers()) do
        local name = GetPlayerName(player):lower()
        if name == wanted then return math.tointeger(tonumber(player)) end
        if name:sub(1, #wanted) == wanted then begins[#begins + 1] = math.tointeger(tonumber(player)) end
    end
    return #begins == 1 and begins[1] or nil
end

local function whisper(player, to, text)
    local function no(why) TriggerClientEvent('chat:private', player, why) end
    text = text:gsub('%c', ' '):match('^%s*(.-)%s*$')
    if text == '' then return no('private_how') end
    if IsPlayerChatMuted(player) then return no('private_muted') end
    if not to or not GetPlayerName(to) then return no('private_nobody') end
    if to == player then return no('private_self') end
    local now = GetGameTimer()
    local mine = lately[player]
    if not mine or now - mine.at > 1000 then mine = { at = now, count = 0 } lately[player] = mine end
    mine.count = mine.count + 1
    if mine.count > EACH_SECOND then return end
    if #text > MOST_LETTERS then text = text:sub(1, MOST_LETTERS):gsub('[\xC0-\xFF]?[\x80-\xBF]*$', '') end
    with[player], with[to] = to, player
    TriggerClientEvent('chat:private', player, 'private_to', GetPlayerName(to), text)
    TriggerClientEvent('chat:private', to, 'private_from', GetPlayerName(player), text)
end

-- It is not written in the log of the server. The console has nobody who reads the answer.
RegisterCommand('w', function(player, args)
    if player == 0 then return print('/w is for the players. To say something to all of them: /say') end
    local who = table.remove(args, 1)
    whisper(player, who and find(who), table.concat(args, ' '))
end, false)
RegisterCommand('r', function(player, args)
    if player ~= 0 then whisper(player, with[player], table.concat(args, ' ')) end
end, false)
AddEventHandler('playerDropped', function()
    local gone = tonumber(source)
    with[gone], lately[gone] = nil, nil
    for player, other in pairs(with) do if other == gone then with[player] = nil end end
end)

-- What a player may write after "/", so that the chat can show it while they type.
local explained = {}  -- by order, its forms
local told = {}       -- by player, what they know

local function tellCommands(player)
    player = tonumber(player)
    local list, before, now = {}, told[player] or {}, {}
    for _, command in ipairs(GetRegisteredCommands()) do
        if IsPlayerAceAllowed(player, 'command.' .. command.name) then
            local forms = explained[command.name:lower()] or { { name = '/' .. command.name, help = '' } }
            for _, form in ipairs(forms) do
                if not form.ace or IsPlayerAceAllowed(player, form.ace) then list[#list + 1] = { name = form.name, help = form.help, params = form.params } end
            end
        end
    end
    for _, form in ipairs(list) do now[form.name] = true end
    for name in pairs(before) do if not now[name] then TriggerClientEvent('chat:removeSuggestion', player, name) end end
    told[player] = now
    TriggerClientEvent('chat:addSuggestions', player, list)
end

-- A player who asks many times has one answer.
local asked = {}
RegisterNetEvent('chat:init', function()
    local player = tonumber(source)
    if asked[player] then return end
    asked[player] = true
    SetTimeout(300, function()
        asked[player] = nil
        if GetPlayerName(player) then tellCommands(player) end
    end)
end)
AddEventHandler('playerDropped', function() told[tonumber(source)] = nil end)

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
-- Its orders are still there when this is heard. If it starts again, it says what they do now.
AddEventHandler('onResourceStop', function(name)
    if name == GetCurrentResourceName() then return end
    for _, command in ipairs(GetRegisteredCommands()) do if command.resource == name then explained[command.name:lower()] = nil end end
    tellAll()
end)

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

describe('/w', { en = 'Writes to one person. Nobody else reads it', es = 'Escribe a una sola persona. Nadie más lo lee', pt = 'Escreve para uma só pessoa. Ninguém mais lê' },
    { { name = { en = 'player', es = 'jugador', pt = 'jogador' }, type = 'player' }, { name = { en = 'message', es = 'mensaje', pt = 'mensagem' } } })
describe('/r', { en = 'Answers the last person who wrote only to you', es = 'Contesta a la última persona que te escribió solo a ti', pt = 'Responde à última pessoa que escreveu só para você' },
    { { name = { en = 'message', es = 'mensaje', pt = 'mensagem' } } })

-- The same without asking whether this resource is on. Whoever hears chat:ready says it again: this one may start later.
AddEventHandler('chat:describe', describe)
TriggerEvent('chat:ready')
