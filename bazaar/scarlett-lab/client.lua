-- Scarlett Lab (Apache-2.0). Puts in front of the player what has to be looked at, and takes it away afterwards.
local now  -- the test that is on: { id, tidy = { function, ... } }

local function text(key, ...)
    local language = Config.language == 'auto' and GetPlayerLanguage() or Config.language
    return ((Texts[language] or Texts.en)[key] or Texts.en[key] or key):format(...)
end

local function say(what) TriggerEvent('chat:addMessage', { args = { text('title'), what } }) end

RegisterNetEvent('scarlett-lab:tell', function(key, ...) say(text(key, ...)) end)

-- The chat says it, and the server writes it in the report.
local function note(test, key, words)
    if now ~= test then return end
    say(text('noted', text(key, words)))
    TriggerServerEvent('scarlett-lab:note', test.id, key, words)
end

-- Something to undo when the test ends. If it is already over, now.
local function later(test, undo) if now == test then test.tidy[#test.tidy + 1] = undo else undo() end end

local function stop()
    local test = now
    now = nil
    for _, undo in ipairs(test and test.tidy or {}) do
        local ok, why = pcall(undo)
        if not ok then print(('%s could not be tidied: %s'):format(test.id, tostring(why))) end
    end
end

local function ahead(meters)
    local at, side = GetEntityCoords(PlayerPedId()), math.rad(GetEntityHeading(PlayerPedId()))
    return at.x - math.sin(side) * meters, at.y + math.cos(side) * meters, at.z
end

local shows = {}

function shows.draw(test)
    while now == test do
        DrawVimpRect(660, 120, 600, 90, 0x10141C, 0.85)
        DrawVimpText('SCARLETT', 960, 140, 44, 'plain', 0xFFFFFF, 1, 1)
        Wait(0)
    end
end

function shows.map(test)
    local mark = AddBlipForCoord(ahead(60.0))
    later(test, function() RemoveBlip(mark) end)
end

local function page(open)
    SendNUIMessage({ open = open, title = text('title'), words = text('page'), button = text('yes') })
    SetNuiFocus(open, open)
end

function shows.page(test)
    page(true)
    later(test, function() page(false) end)
end

RegisterNUICallback('pressed', function(_, cb)
    cb(true)
    page(false)
    if now and now.id == 'page' then note(now, 'page_pressed') end
end)

AddEventHandler('scarlett:focusTaken', function(name)
    if name ~= GetCurrentResourceName() then return end
    page(false)
    if now and now.id == 'page' then note(now, 'page_taken') end
end)

RegisterCommand('lab-key', function() if now and now.id == 'key' then note(now, 'key_came') end end, false)
RegisterKeyMapping('lab-key', 'Scarlett Lab', 'keyboard', 'F7')

local function made(test, entity, failed)
    if entity == 0 then return note(test, failed) end
    later(test, function() if DoesEntityExist(entity) then DeleteEntity(entity) end end)
end

function shows.thing(test)
    local x, y, z = ahead(2.0)
    made(test, CreateObject(Config.thing, x, y, z, false, false, false), 'thing_failed')
end

function shows.person(test)
    local x, y, z = ahead(3.0)
    made(test, CreatePed(4, GetEntityModel(PlayerPedId()), x, y, z, GetEntityHeading(PlayerPedId()) + 180.0, false, false), 'person_failed')
end

function shows.clothes(test)
    local worn, all, some, styles = GetPlayerOutfit(), {}, {}, {}
    for i, piece in ipairs(worn) do
        all[i], styles[i] = piece.hash, piece.variant
        if i < #worn then some[i] = piece.hash end
    end
    if #worn < 2 then return note(test, 'no_clothes') end
    later(test, function() SetPlayerOutfit(all, styles) end)
    SetPlayerOutfit(some, { table.unpack(styles, 1, #some) })
    Wait(6000)
    if now == test then SetPlayerOutfit(all, styles) end
end

function shows.zone(test)
    local x, y, z = ahead(8.0)
    test.zone = CreateColshapeSphere(x, y, z, 4.0)
    later(test, function() DeleteColshape(test.zone) end)
end

-- The phone of the game, one step more in each test: if something fails, it is known where.
local function phone(test)
    local ok, why = Phone.open()
    later(test, Phone.close)
    if not ok then return note(test, 'phone_failed', why) end
    Wait(4000)
    Phone.raise()
    Wait(1500)
    return now == test
end

local function screen(test)
    local ok, words = Phone.screen()
    note(test, ok and 'phone_info' or 'phone_failed', words)
    return ok
end

function shows.phone(test) if phone(test) then note(test, 'phone_info', Phone.state()) end end

function shows.screen(test) if phone(test) then screen(test) end end

function shows.picture(test)
    if not phone(test) then return end
    local ok, why = Phone.paint(0)
    if not ok then return note(test, 'phone_failed', why) end
    Wait(500)
    if not screen(test) then return end
    local seconds = 0
    while now == test do
        seconds = seconds + 1
        Phone.paint(seconds)
        if seconds == 10 then
            local _, words = ScarlettScreenState()
            note(test, 'phone_info', words)
        end
        Wait(1000)
    end
end

AddEventHandler('onColshapeEnter', function(zone) if now and now.zone == zone then note(now, 'zone_in') end end)
AddEventHandler('onColshapeExit', function(zone) if now and now.zone == zone then note(now, 'zone_out') end end)

RegisterNetEvent('scarlett-lab:show', function(at, of, id)
    stop()
    if not id then return end
    local test = { id = id, tidy = {} }
    now = test
    say(text('test', at, of, text(id)))
    say(text('answer'))
    if not shows[id] then return end
    CreateThread(function()
        local ok, why = pcall(shows[id], test)
        if not ok then note(test, 'failed', tostring(why):sub(1, 200)) end
    end)
end)

AddEventHandler('onClientResourceStop', function(name) if name == GetCurrentResourceName() then stop() end end)

TriggerEvent('chat:addSuggestion', '/lab', text('help'))
