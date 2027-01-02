-- Scarlett, the core (Apache-2.0). The menus, the notices and the bars of this player. One page draws all of it, for every resource.
local language = GetPlayerLanguage()
local read = function(text) if text == nil then return nil end return Scarlett.read(text, language) end
local ME = GetCurrentResourceName()

local has = false  -- there is a page
function HasPage() return has end
local menu         -- the one that is open: { token, here, resource, data }
local bars = {}    -- "resource/id" -> { label, full, colour, line }

local WORDS = {
    pick = Scarlett.text('Choose', 'Elegir'), back = Scarlett.text('Back', 'Atrás'), close = Scarlett.text('Close', 'Cerrar'), change = Scarlett.text('Change', 'Cambiar'),
    sure = Scarlett.text('Press it again to do it', 'Púlsalo otra vez para hacerlo'), send = Scarlett.text('Accept', 'Aceptar'), empty = Scarlett.text('There is nothing here', 'Aquí no hay nada'),
    number = Scarlett.text('A number from %s to %s', 'Un número de %s a %s', '{0}', '{1}'), write = Scarlett.text('Write something', 'Escribe algo'),
    cash = Scarlett.text('In your pocket', 'Encima'), bank = Scarlett.text('In the bank', 'En el banco'), use = Scarlett.text('Use', 'Usar'),
}

-- ---------------------------------------------------------------- notices

local function notify(text, tone)
    text = read(text)
    if not text or text == '' then return end
    if has then return SendNUIMessage({ type = 'notice', text = text, tone = tone }) end
    TriggerEvent('chat:addMessage', { args = { 'Scarlett', text } })
end
RegisterNetEvent('scarlett:notify', notify)
exports('notify', notify)

-- ---------------------------------------------------------------- being held still

local held
local STEPS = { 21, 22, 23, 24, 25, 30, 31, 32, 33, 34, 35, 44, 140, 141, 142 }  -- to walk, run, jump, get in, hit and shoot
RegisterNetEvent('scarlett:hold', function(on)
    local mine = on == true and {} or nil
    held = mine
    if not mine then return FreezeEntityPosition(PlayerPedId(), false) end
    local looked = -1000
    while held == mine do  -- also in the body that they have after dying
        local now = GetGameTimer()
        if now - looked >= 250 then
            looked = now
            local me = PlayerPedId()
            mine.hangs = IsEntityAttached(me)  -- somebody carries them: a body that is nailed to its place would not go along
            FreezeEntityPosition(me, not mine.hangs)
        end
        for _, control in ipairs(STEPS) do DisableControlAction(0, control, true) end  -- nailed to its place, a body that is told to walk walks on the spot
        Wait(0)
    end
end)
-- Also when they leave the server: nobody else would let them go.
AddEventHandler('onClientResourceStop', function(name) if name == ME and held then held = nil FreezeEntityPosition(PlayerPedId(), false) end end)

-- ---------------------------------------------------------------- the menu

local function answer(index, value)
    local was = menu
    if not was then return end
    if was.here then TriggerEvent('scarlett:picked', was.resource, 0, was.token, index, value) else TriggerServerEvent('scarlett:menu:pick', was.token, index, value) end
end

local function hide()
    if not menu then return end
    menu = nil
    SetNuiFocus(false, false)
    SendNUIMessage({ type = 'close' })
    TriggerEvent('scarlett:panel', false)
end

local function close()
    if not menu then return end
    answer(-1)
    hide()
end

local function readOption(option)
    local one = { label = read(option.label), note = read(option.note), value = read(option.value), danger = option.danger, more = option.more, off = option.off, chosen = option.chosen }
    if option.choices then
        one.choices = {}
        for i, choice in ipairs(option.choices) do one.choices[i] = read(choice) end
    end
    local ask = option.ask
    if ask then one.ask = { type = ask.type, min = ask.min or 1, max = ask.max or 1000000000, length = ask.length or 100, value = read(ask.value), note = read(ask.note) } end
    return one
end

local function show(token, data, here, resource)
    if not has then
        menu = { token = token, here = here, resource = resource }
        answer(-1)
        menu = nil
        return notify(Scarlett.text('The menus need the pages, and here they are off', 'Los menús necesitan las páginas, y aquí están apagadas'), 'bad')
    end
    local first, mine = menu == nil, { token = token, here = here, resource = resource }
    menu = mine
    local options = {}
    for i, option in ipairs(data.options or {}) do options[i] = readOption(option) end
    if first then
        SetNuiFocus(true, true)
        if not IsNuiFocused() then return close() end  -- the player has just taken the control back
        TriggerEvent('scarlett:panel', true)
    end
    SendNUIMessage({ type = 'menu', token = token, title = read(data.title), note = read(data.note), empty = read(data.empty), asks = data.asks, depth = data.depth or 1, options = options })
    SetTimeout(2500, function()  -- a page that nobody sees does not keep the keyboard
        if menu == mine and not mine.seen then has = false close() end
    end)
end

RegisterNetEvent('scarlett:menu', function(token, data)
    if token then return show(token, data, false) end
    if menu and not menu.here then hide() end
end)

local tokens = 0
exports('openMenu', function(data)
    local resource = GetInvokingResource() or ME
    if menu and (not menu.here or menu.resource ~= resource) then answer(-1) end
    tokens = tokens + 1
    local token = tokens
    CreateThread(function() show(token, data, true, resource) end)  -- who opens it has to know its number first
    return token
end)
exports('closeMenu', function() if menu and menu.here and menu.resource == (GetInvokingResource() or ME) then hide() end end)
exports('isOpen', function() return menu ~= nil end)

RegisterNUICallback('seen', function(data, cb) cb(true) if menu and menu.token == data.token then menu.seen = true end end)
RegisterNUICallback('pick', function(data, cb)
    cb(true)
    if menu and menu.token == data.token then answer(math.tointeger(data.index) or 0, data.value) end
end)
RegisterNUICallback('close', function(_, cb) cb(true) close() end)
AddEventHandler('scarlett:focusTaken', function(name) if name == ME then close() end end)

-- ---------------------------------------------------------------- the bars

local function tellBars()
    local all = {}
    for id, bar in pairs(bars) do all[#all + 1] = { id = id, label = read(bar.label), full = bar.full, colour = bar.colour, line = bar.line } end
    table.sort(all, function(a, b) return a.id < b.id end)
    if has then SendNUIMessage({ type = 'bars', bars = all }) end
end
exports('bar', function(id, bar)
    local line = type(bar) == 'table' and bar.line == true
    local full = line and 1 or type(bar) == 'table' and tonumber(bar.full)
    bars[(GetInvokingResource() or ME) .. '/' .. tostring(id)] = full and { label = bar.label, colour = bar.colour, full = math.max(0, math.min(1, full)), line = line or nil } or nil
    tellBars()
end)

AddEventHandler('onClientResourceStop', function(name)
    if menu and menu.here and menu.resource == name then hide() end
    for id in pairs(bars) do if id:sub(1, #name + 1) == name .. '/' then bars[id] = nil end end
    if name ~= ME then tellBars() end
end)

-- ---------------------------------------------------------------- the page

-- It asks until somebody answers, so it also comes back after /nui off, or when its process starts again.
RegisterNUICallback('ready', function(_, cb)
    has = true
    local words = {}
    for key, text in pairs(WORDS) do words[key] = read(text) end
    if menu then close() end
    cb({ words = words, language = language })
    tellBars()
    TriggerEvent('scarlett:pageReady')
end)

TriggerServerEvent('scarlett:here')
TriggerEvent('scarlett:ready')
