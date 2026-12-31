-- Scarlett Garage (Apache-2.0). The page: when it opens, what it is told and what it asks for. It is the same on the screen and in the phone.
local PHONE = 'scarlett-phone'
local open     -- the page that is open: { phone = whether it is inside of the phone, seen = whether the page said that it is there }
local words = PageTexts[Language] or PageTexts.en

-- ---- opening and closing ----

local function close()
    if not open then return end
    open = nil
    SendNUIMessage({ type = 'close' })
    SetNuiFocus(false, false)
end

-- The place is the one that the phone gives, or nil for the middle of the screen. The state may come later.
local function show(view, state, place)
    local this = { phone = place ~= nil }
    open = this
    SetNuiZindex(place and 10 or 0)  -- over the page of the phone, that draws the frame
    SendNUIMessage({ type = 'open', view = view, state = state, place = place, shop = Config.shop, words = words, language = Language })
    SetNuiFocus(true, true)          -- the keyboard, and the mouse with its cursor
    -- The player may have the pages off, or no browser to draw them. Then the keyboard goes back, and the chat does the work.
    SetTimeout(3000, function()
        if open ~= this or this.seen then return end
        close()
        if this.phone then exports[PHONE]:Close() end
        TriggerServerEvent('scarlett-garage:order', view == 'shop' and 'prices' or 'list')
    end)
end

-- ---- what the page asks: fetch('https://scarlett-garage/<name>') in app.js ----
-- Every callback answers, even with nothing: a page that waits for an answer keeps its call open.

RegisterNUICallback('opened', function(_, cb)
    cb(true)
    if open then open.seen = true end
end)

RegisterNUICallback('order', function(data, cb)
    cb(true)
    TriggerServerEvent('scarlett-garage:order', data.order, data.about)  -- the server says whether it can be done
end)

RegisterNUICallback('close', function(_, cb)
    cb(true)
    local phone = open and open.phone
    close()
    if phone then exports[PHONE]:Back() end
end)

-- ---- what the server says ----

RegisterNetEvent('scarlett-garage:open', function(view, state) if not open then show(view, state) end end)
RegisterNetEvent('scarlett-garage:state', function(state) if open then SendNUIMessage({ type = 'state', state = state }) end end)

local good = { bought = true, stored = true, locked = true, unlocked = true, sold = true, found = true }

-- Called by client.lua. Returns whether the page says it, so that the chat does not repeat it.
function PageTells(key, text)
    if not open then return false end
    if key == 'is_out' then  -- the car is there: the player wants to see it, not the page
        local phone = open.phone
        close()
        if phone then exports[PHONE]:Close() end
        return false
    end
    SendNUIMessage({ type = 'notice', text = text, good = good[key] or false })
    return true
end

-- ---- the icon in the phone ----
-- The garage works the same without scarlett-phone, so it is not a dependency: it adds its icon if the phone is there, or when it comes.

local function addIcon()
    if Config.phone == false or GetResourceState(PHONE) ~= 'started' then return end
    exports[PHONE]:AddApp({ id = 'garage', label = words.app, icon = 'car', color = '#C93A4B', bar = '#5B3A86', keys = true, event = 'scarlett-garage:phone' })
end
AddEventHandler('scarlett-phone:ready', addIcon)
addIcon()

-- Somebody touched the icon. The phone says where to draw.
AddEventHandler('scarlett-garage:phone', function(place)
    show('cars', nil, place)
    TriggerServerEvent('scarlett-garage:order', 'look')
end)
AddEventHandler('scarlett-phone:closed', function(id) if id == 'garage' then close() end end)

-- Shift+Escape gives the control back from any page: the page has to go with it.
AddEventHandler('scarlett:focusTaken', function(name) if name == GetCurrentResourceName() then close() end end)
