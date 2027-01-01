-- Scarlett Garage (Apache-2.0). The side of the player: the texts and the mark on the map. The page is in page.lua.
local mark

Language = Config.language == 'auto' and GetPlayerLanguage() or Config.language

local function text(key, ...)
    local words = {}
    for i, value in ipairs({ ... }) do words[i] = type(value) == 'table' and text(value.key) or value end
    return ((Texts[Language] or Texts.en)[key] or Texts.en[key] or key):format(table.unpack(words))
end

-- What the server answers goes to the page if it is open. If not, to the chat.
RegisterNetEvent('scarlett-garage:tell', function(key, ...)
    local words = text(key, ...)
    if not PageTells(key, words) then TriggerEvent('chat:addMessage', { args = { text('title'), words } }) end
end)

local function unmark()
    if not mark then return end
    SetBlipRoute(mark, false)
    RemoveBlip(mark)
    mark = nil
end

-- The car that the player has outside is on the map with its name, all the time. The server says where it is, because it knows it also when the
-- car is too far away to be seen here. Without a name there is nothing to mark: it is in the garage, or the player is in it.
RegisterNetEvent('scarlett-garage:where', function(name, x, y, z)
    if not name then return unmark() end
    if mark then return SetBlipCoords(mark, x, y, z) end
    mark = AddBlipForCoord(x, y, z)
    SetBlipSprite(mark, 225)
    SetBlipColour(mark, 3)
    BeginTextCommandSetBlipName('STRING')
    AddTextComponentSubstringPlayerName(name)
    EndTextCommandSetBlipName(mark)
end)

-- The way to it, for a minute.
local asked = 0
RegisterNetEvent('scarlett-garage:way', function()
    if not mark then return end
    asked = asked + 1
    local this = asked
    SetBlipRoute(mark, true)
    SetTimeout(60000, function() if mark and asked == this then SetBlipRoute(mark, false) end end)
end)

AddEventHandler('onClientResourceStop', function(name) if name == GetCurrentResourceName() then unmark() end end)
