-- The kit of the applications of Scarlett Phone (Apache-2.0). Copy kit.lua, kit_server.lua, html/kit.js, html/kit.css and html/kit.woff2 to your resource: they need nothing else.
-- This is the side of the player: the icon, when the page opens and closes, and what goes between the page and the server.
--
--   PhoneApp({ id, label, icon, color, bar, order, mouse, replaces, words, language, data, opened, closed })
--       bar                 what is behind the clock: the same colour as --tint in your style.css
--       mouse               true if your page needs a cursor. Without it, it is used with the arrows while the player walks
--       replaces            the icon of the game that yours takes the place of, as 'bank': it is not there while yours is. See config.lua of scarlett-phone
--       words, language      what the page writes with say('...')
--       data()               something more for the page each time that it opens. It can be missing
--       opened(), closed()   if you want to know. They can be missing
--   PhoneAppSay(type, more)  a message to the page, if it is open. Returns whether it was
--   PhoneAppOpen()           the id of the application that is open, or nil
--   PhoneAppClose()          closes the page
--   PhoneAppAlone(id, size)  the page in the middle of the screen, without the phone: a machine, a counter. size = { width = 80, height = 60 }, in
--                            hundredths of the height of the screen. #app has the class "alone", and it is used with the mouse
--   PhoneAppDot(id, many)    the number that its icon has
--
-- With the server it is always the same, <r> being the name of the resource:
--   the page asks       order('buy', { model = 'bmx' })     TriggerServerEvent('<r>:page:order', 'buy', { model = 'bmx' }, mark)
--   the page opens      it asks 'look', with what the other application said
--   the server says     '<r>:page:state' (state)            how everything is now. The page is drawn again
--                       '<r>:page:tell' (key, good, ...)    what happened: words[key], in the page if it is open and in the chat if not.
--                                                           Money is { money = 250 }, and each language writes it in its way
local PHONE, ME = 'scarlett-phone', GetCurrentResourceName()
local ORDER = ME .. ':page:order'
local apps, open = {}, nil  -- open = { app, seen = whether the page said that it is there }

local function close()
    if not open then return end
    local app = open.app
    open = nil
    SendNUIMessage({ type = 'close' })
    SetNuiFocus(false, false)
    if app.closed then app.closed() end
end

local function phone(name, ...)
    if GetResourceState(PHONE) ~= 'started' then return end
    local ok, answer = pcall(function(...) return exports[PHONE][name](exports[PHONE], ...) end, ...)
    if ok then return answer end
    print(('scarlett-phone cannot do %s: %s'):format(name, answer))
end

local function show(app, place, about, alone)
    close()
    local this = { app = app, alone = alone }
    open = this
    SetNuiZindex(10)  -- over the page of the phone, that draws the frame
    SendNUIMessage({ type = 'open', app = app.id, place = place, keys = place.keys, about = about, alone = alone, words = app.words, language = app.language, data = app.data and app.data() or nil })
    SetNuiFocus(true, true)
    TriggerServerEvent(ORDER, 'look', about)
    if app.opened then app.opened() end
    -- The player may have no browser to draw the pages. Then the keyboard goes back to them.
    SetTimeout(3000, function()
        if open ~= this or this.seen then return end
        close()
        if not alone then phone('Close') end
        print('the page did not come')
    end)
end

local function addIcon(app)
    phone('AddApp', { id = app.id, label = app.label, icon = app.icon, color = app.color, bar = app.bar, picture = app.picture, order = app.order, replaces = app.replaces, keys = not app.mouse, event = ME .. ':phone:' .. app.id })
    if app.dot then phone('Dot', app.id, app.dot) end
end

function PhoneApp(app)
    apps[app.id] = app
    AddEventHandler(ME .. ':phone:' .. app.id, function(place, about) show(app, place, about) end)
    addIcon(app)
end

function PhoneAppSay(type, more)
    if not open then return false end
    more = more or {}
    more.type = type
    SendNUIMessage(more)
    return true
end

function PhoneAppOpen() return open and open.app.id end

function PhoneAppClose() close() end

function PhoneAppAlone(id, size)
    if not apps[id] then return false end
    phone('Close')
    show(apps[id], size, nil, true)
    return true
end

function PhoneAppDot(id, many)
    if not apps[id] or apps[id].dot == many then return end
    apps[id].dot = many
    phone('Dot', id, many)
end

AddEventHandler('scarlett-phone:ready', function() for _, app in pairs(apps) do addIcon(app) end end)
AddEventHandler('scarlett-phone:closed', function(id) if open and open.app.id == id and not open.alone then close() end end)
-- Shift+Escape gives the control back from any page: the page has to go with it.
AddEventHandler('scarlett:focusTaken', function(name) if name == ME then close() end end)

RegisterNUICallback('opened', function(_, cb) cb(true) if open then open.seen = true end end)
RegisterNUICallback('close', function(_, cb) cb(true) if open then local alone = open.alone close() if not alone then phone('Back') end end end)
RegisterNUICallback('order', function(data, cb) cb(true) TriggerServerEvent(ORDER, data.order, data.about, data.mark) end)
RegisterNUICallback('go', function(data, cb) cb(phone('Open', data.app, data.about) == true) end)

RegisterNetEvent(ME .. ':page:state', function(state) PhoneAppSay('state', { state = state }) end)
local function written(value, language)
    if type(value) ~= 'table' then return tostring(value) end
    local text = tostring(value.money):reverse():gsub('(%d%d%d)', language == 'en' and '%1,' or '%1.'):reverse():gsub('^[.,]', '')
    return language == 'es' and text .. ' $' or language == 'pt' and '$ ' .. text or '$' .. text
end

RegisterNetEvent(ME .. ':page:tell', function(key, good, ...)
    local _, app = next(apps)
    if not app then return end
    if open then app = open.app end
    local words = app.words[key] or key
    for i, value in ipairs({ ... }) do words = words:gsub('{' .. (i - 1) .. '}', (written(value, app.language):gsub('%%', '%%%%'))) end
    if not PhoneAppSay('notice', { text = words, good = good, key = key }) then TriggerEvent('chat:addMessage', { args = { app.label, words } }) end
end)
