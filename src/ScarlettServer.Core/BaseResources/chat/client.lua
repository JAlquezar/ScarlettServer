exports('addMessage', function(message) TriggerEvent('chat:addMessage', message) end)
exports('addSuggestion', function(...) TriggerEvent('chat:addSuggestion', ...) end)

-- The way of the old resources: author, colour and text.
RegisterNetEvent('chatMessage', function(author, colour, text)
    local args = { text }
    if author and author ~= '' then args = { author, text } end
    TriggerEvent('chat:addMessage', { color = colour, args = args })
end)

TriggerServerEvent('chat:init')

-- What the page does not write, when it is the one of Scarlett that draws: see mask().
local hide = function(text) return text end

-- A line for this player alone, or why theirs did not go.
RegisterNetEvent('chat:private', function(what, name, text)
    local all = Texts[GetPlayerLanguage()] or Texts.en
    if not all[what] then return end
    local args = text and { (all[what]:gsub('{0}', function() return tostring(name) end)), hide(tostring(text)) } or { 'chat', all[what] }
    TriggerEvent('chat:addMessage', { color = { 214, 160, 255 }, args = args })
end)

-- A launcher from before draws the chat by itself, and knows nothing of what follows.
if not ScarlettChatTake then
    RegisterNUICallback('ready', function(_, cb) cb({ on = false, never = true }) end)
    return
end

local language = GetPlayerLanguage()
local words = Texts[language] or Texts.en
local function tr(key, ...)
    local values = { ... }
    return (words[key]:gsub('{(%d)}', function(n) return tostring(values[n + 1]) end))
end

local has = false  -- the page draws the chat, and not the plugin
local opened       -- a new table each time that it opens

-- ---------------------------------------------------------------- how this player wants to see it

local CHOICES = { style = { 'transparent', 'window' }, size = { 'small', 'normal', 'large' }, show = { 'auto', 'always', 'never' } }
local SHORTEST, LONGEST = 5, 60

local function allowed(key, value)
    if key == 'time' then return math.type(value) == 'integer' and value >= SHORTEST and value <= LONGEST end
    for _, choice in ipairs(CHOICES[key] or {}) do if choice == value then return true end end
    return false
end

-- The words that this player does not want to read, in what others write.
local MOST_HIDDEN = 50
local function hiddenOf(list)
    local all = {}
    for _, word in ipairs(type(list) == 'table' and list or {}) do
        if type(word) == 'string' and #word > 1 and #word <= 40 and #all < MOST_HIDDEN then all[#all + 1] = word:lower() end
    end
    return all
end

local function atFirst() return { style = 'transparent', time = 15, size = 'normal', show = 'auto' } end
local settings = atFirst()
local fine, kept = pcall(json.decode, GetResourceKvpString('settings') or '{}')
for key in pairs(settings) do
    if fine and type(kept) == 'table' and allowed(key, kept[key]) then settings[key] = kept[key] end
end
settings.hidden = hiddenOf(fine and type(kept) == 'table' and kept.hidden)

function hide(text)
    for _, word in ipairs(settings.hidden) do
        local low, at, parts = text:lower(), 1, {}
        while true do
            local from, to = low:find(word, at, true)
            if not from then break end
            parts[#parts + 1] = text:sub(at, from - 1) .. ('*'):rep(utf8.len(word) or #word)
            at = to + 1
        end
        if at > 1 then text = table.concat(parts) .. text:sub(at) end
    end
    return text
end

-- ---------------------------------------------------------------- the lines: they stay here, because the page may start again

local MOST_LINES, MOST_LETTERS = 200, 1000
local EACH_SECOND = { resource = 30, player = 60 }  -- apart: a resource that does not stop writing does not hide the players
local lines, second, count = {}, 0, {}

local function cut(text, most)
    text = tostring(text)
    return #text > most and text:sub(1, most):gsub('[\xC0-\xFF]?[\x80-\xBF]*$', '') .. '...' or text
end

local function keep(line)
    local at = #lines
    while at > 0 and lines[at].at > line.at do at = at - 1 end
    table.insert(lines, at + 1, line)
    if #lines > MOST_LINES then table.remove(lines, 1) end
end

local function add(from, author, text, colour)
    local now = GetGameTimer()
    if now // 1000 ~= second then second, count = now // 1000, {} end
    count[from] = (count[from] or 0) + 1
    if count[from] > EACH_SECOND[from] or text == '' then return end
    local line = { at = now, author = author, text = text, colour = colour }
    keep(line)
    if has then SendNUIMessage({ type = 'line', line = line, now = now }) end
end

-- Without the page, the plugin draws it.
local function say(text)
    if has then add('player', 'chat', text) else TriggerEvent('chat:addMessage', { args = { 'chat', text } }) end
end

RegisterNetEvent('chat:addMessage', function(message)
    if type(message) ~= 'table' then message = { args = { message } } end
    local parts = {}
    for i, part in ipairs(type(message.args) == 'table' and message.args or {}) do parts[i] = cut(part, MOST_LETTERS) end
    local author = #parts > 1 and table.remove(parts, 1) or nil
    if author == '' then author = nil end
    local c = message.color or message.colour
    local colour = type(c) == 'table' and tonumber(c[1]) and tonumber(c[2]) and tonumber(c[3]) and { tonumber(c[1]), tonumber(c[2]), tonumber(c[3]) } or nil
    add('resource', author, cut(table.concat(parts, ' '), MOST_LETTERS), colour)
end)

-- What the players write, and what the plugin says by itself.
AddEventHandler('scarlett:chatLine', function(author, text) add('player', author ~= '' and author or nil, hide(cut(text, MOST_LETTERS))) end)

RegisterNetEvent('chat:clear', function()
    lines = {}
    if has then SendNUIMessage({ type = 'clear' }) end
end)

-- ---------------------------------------------------------------- the orders

-- A text, or one for each language.
local function pick(value)
    if type(value) == 'table' then value = value[language] or value.en end
    return value ~= nil and tostring(value) or ''
end

local function options(list)
    if type(list) ~= 'table' then return nil end
    local all = {}
    for _, option in ipairs(list) do
        if type(option) ~= 'table' then option = { value = option } end
        local value = tostring(option.value)
        if not value:find('%s') then all[#all + 1] = { value = value, help = pick(option.help) } end  -- the orders are cut by the spaces
    end
    return all
end

local function hints()
    local all = {}
    for i, hint in ipairs(ScarlettChatHints()) do
        local params = {}
        for _, p in ipairs(type(hint.params) == 'table' and hint.params or {}) do
            if type(p) == 'table' then
                params[#params + 1] = { name = pick(p.name), help = pick(p.help), type = p.type, options = options(p.options), min = tonumber(p.min), max = tonumber(p.max), optional = p.optional == true }
            end
        end
        all[i] = { name = hint.name, help = pick(hint.help), params = params }
    end
    return all
end

-- Many come at once.
local telling = false
local function hintsChanged()
    if telling or not has then return end
    telling = true
    SetTimeout(300, function()
        telling = false
        if has then SendNUIMessage({ type = 'hints', hints = hints() }) end
    end)
end
for _, name in ipairs({ 'chat:addSuggestion', 'chat:addSuggestions', 'chat:removeSuggestion' }) do RegisterNetEvent(name, hintsChanged) end
AddEventHandler('onClientResourceStart', hintsChanged)  -- it may have orders that it does not explain

local function players()
    local near, all = {}, ScarlettPlayers()
    local me = GetEntityCoords(PlayerPedId())
    for _, id in ipairs(GetActivePlayers()) do near[id] = math.floor(#(GetEntityCoords(GetPlayerPed(id)) - me) + 0.5) end
    for _, player in ipairs(all) do if player.id ~= PlayerId() then player.far = near[player.id] end end
    return all
end
local function everybody()
    local fine, all = pcall(players)
    return fine and all or ScarlettPlayers()  -- without how far away they are, if the server turned those functions off
end

-- ---------------------------------------------------------------- the page

local function shut()
    if not opened then return end
    opened = nil
    SetNuiFocus(false, false)
end

-- The page asks each second until it has the chat: that way it also comes back after /nui off, or when its process starts again.
RegisterNUICallback('ready', function(_, cb)
    local _, missed
    has, _, missed = ScarlettChatTake(true)
    if not has then return cb({ on = false }) end
    shut()
    local now, fine, orders = GetGameTimer(), pcall(hints)
    -- What the plugin drew until now. The lines of the resources were heard here.
    for _, line in ipairs(missed) do keep({ at = now - line.ago, author = line.author ~= '' and line.author or nil, text = cut(line.text, MOST_LETTERS) }) end
    cb({ on = true, now = now, lines = lines, hints = fine and orders or {}, words = words, settings = settings })
end)

AddEventHandler('scarlett:chatLost', function()
    has = false
    shut()
    SendNUIMessage({ type = 'off' })
end)

AddEventHandler('scarlett:chatOpen', function()
    if opened or not has then return end
    SetNuiFocus(true, true)
    if not IsNuiFocused() then return end  -- the player just took the control back
    local mine = {}
    opened = mine
    SendNUIMessage({ type = 'open', players = everybody() })
    while true do
        Wait(2000)
        if opened ~= mine then return end
        SendNUIMessage({ type = 'players', players = everybody() })
    end
end)

RegisterNUICallback('close', function(_, cb) shut() cb(true) end)
RegisterNUICallback('send', function(data, cb)
    shut()
    cb(ScarlettChatSend(tostring(data.line)))
end)

-- A menu goes over these lines: they wait under it.
AddEventHandler('scarlett:panel', function(on) SendNUIMessage({ type = 'quiet', on = on == true }) end)

AddEventHandler('scarlett:focusTaken', function(name)
    if name ~= GetCurrentResourceName() or not opened then return end
    opened = nil
    SendNUIMessage({ type = 'close' })
end)

-- ---------------------------------------------------------------- /chat

local function set(key, value)
    settings[key] = value
    SetResourceKvp('settings', json.encode(settings))
    if has then SendNUIMessage({ type = 'settings', settings = settings }) end
    say(('%s: %s'):format(key, value))
end

-- "/chat style window" and "/chat window" are the same: no word is in two lists.
RegisterCommand('chat', function(_, args)
    if (args[1] or ''):lower() == 'settings' then table.remove(args, 1) end
    local key, value = (args[1] or ''):lower(), (args[2] or ''):lower()
    if key == '' then return say(tr('now', settings.style, settings.time, settings.size, settings.show)) end
    if key == 'reset' then
        local hidden = settings.hidden
        settings = atFirst()
        settings.hidden = hidden
        return set('style', settings.style)
    end
    if key == 'hide' or key == 'unhide' then
        if value ~= '' then
            local left = {}
            for _, word in ipairs(settings.hidden) do if word ~= value then left[#left + 1] = word end end
            if key == 'hide' then table.insert(left, 1, value) end
            settings.hidden = hiddenOf(left)
            SetResourceKvp('settings', json.encode(settings))
        end
        return say(#settings.hidden > 0 and tr('hidden', table.concat(settings.hidden, ', ')) or words.hidden_none)
    end
    if value == '' then
        for name in pairs(CHOICES) do if allowed(name, key) then return set(name, key) end end
    end
    if key == 'time' then value = math.tointeger(tonumber(value)) end
    if allowed(key, value) then return set(key, value) end
    if key == 'time' then return say(tr('between', SHORTEST, LONGEST)) end
    say(tr('cannot', CHOICES[key] and table.concat(CHOICES[key], ', ') or 'style, time, size, show, hide, unhide, reset'))
end, false)

local function explain(name, help, params) TriggerEvent('chat:addSuggestion', name, words[help], params) end
explain('/chat', 'chat')
for key, list in pairs(CHOICES) do explain('/chat ' .. key, key, { { name = key, type = 'choice', options = list } }) end
explain('/chat time', 'time', { { name = words.seconds, type = 'number', min = SHORTEST, max = LONGEST } })
explain('/chat reset', 'reset')
explain('/chat hide', 'hide', { { name = words.word } })
explain('/chat unhide', 'unhide', { { name = words.word } })
-- The ones of the plugin.
explain('/keys', 'keys')
explain('/bind', 'bind', { { name = words.order }, { name = words.key, optional = true } })
explain('/disconnect', 'disconnect')
explain('/discord', 'discord', { { name = 'on / off', type = 'choice', options = { 'on', 'off' } } })
