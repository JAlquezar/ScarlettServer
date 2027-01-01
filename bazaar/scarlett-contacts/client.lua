-- Scarlett Contacts (Apache-2.0). The side of the player: the two icons, the line in the chat when a message arrives and the mark on the map.
local language = Config.language == 'auto' and GetPlayerLanguage() or Config.language
if not Texts[language] then language = 'en' end
local words = Texts[language]
local ORDER = GetCurrentResourceName() .. ':page:order'
local mark

local function left() TriggerServerEvent(ORDER, 'closed') end

if Config.messages ~= false then PhoneApp({ id = 'messages', label = words.messages, icon = 'chat', color = '#E0527F', bar = '#1A1533', order = 1, replaces = 'messages', words = words, language = language, closed = left }) end
if Config.contacts ~= false then PhoneApp({ id = 'contacts', label = words.contacts, icon = 'people', color = '#6A5BD0', bar = '#F1F2F7', order = 2, replaces = 'contacts', words = words, language = language, closed = left }) end

RegisterNetEvent('scarlett-contacts:count', function(many) PhoneAppDot('messages', many) end)

local function pretty(number) return #number == 7 and number:sub(1, 3) .. '-' .. number:sub(4) or number end

RegisterNetEvent('scarlett-contacts:arrived', function(name, number, kind, text)
    if kind == 'place' then text = words.a_place elseif kind == 'missed' then text = words.missed elseif kind == 'card' then text = words.gives_number end
    TriggerEvent('chat:addMessage', { color = { 255, 156, 122 }, args = { words.messages, ('%s: %s'):format(name or pretty(number), text) } })
end)

-- While it rings they are told again: the phone may be in the pocket.
local ringing = 0
RegisterNetEvent('scarlett-contacts:call', function(what, number, name)
    ringing = ringing + 1
    local mine, text = ringing, words['call_' .. what]
    local who = (name or pretty(number)):gsub('%%', '%%%%')
    text = text:gsub('{0}', who)
    local function say()
        if GetResourceState('scarlett') == 'started' then exports.scarlett:notify(text, what == 'asks' and 'good' or nil)
        else TriggerEvent('chat:addMessage', { color = { 255, 156, 122 }, args = { words.contacts, text } }) end
    end
    say()
    if what ~= 'asks' then return end
    for _ = 1, 5 do
        Wait(6000)
        if ringing ~= mine then return end
        say()
    end
end)

-- On the map with its name, and the way there if it is somewhere to go.
local function onMap(at, name, sprite, colour, go)
    local mark = AddBlipForCoord(at.x, at.y, at.z)
    if sprite then SetBlipSprite(mark, sprite) end
    SetBlipColour(mark, colour)
    BeginTextCommandSetBlipName('STRING')
    AddTextComponentSubstringPlayerName(name)
    EndTextCommandSetBlipName(mark)
    if go then SetBlipRoute(mark, true) end
    return mark
end

local function unmark() if mark then RemoveBlip(mark) mark = nil end end
RegisterNetEvent('scarlett-contacts:mark', function(x, y, z, name)
    unmark()
    local mine = onMap(vector3(x + 0.0, y + 0.0, z + 0.0), name or words.contacts, nil, 2, true)
    mark = mine
    SetTimeout(300000, function() if mark == mine then unmark() end end)
end)

AddEventHandler('onClientResourceStop', function(name) if name == GetCurrentResourceName() then unmark() end end)

TriggerServerEvent(ORDER, 'count')
