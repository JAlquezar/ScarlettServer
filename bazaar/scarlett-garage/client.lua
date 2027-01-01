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
    if mark then RemoveBlip(mark) mark = nil end
end

RegisterNetEvent('scarlett-garage:mark', function(x, y, z)
    unmark()
    local mine = AddBlipForCoord(x, y, z)
    mark = mine
    SetTimeout(60000, function() if mark == mine then unmark() end end)
end)

AddEventHandler('onClientResourceStop', function(name) if name == GetCurrentResourceName() then unmark() end end)
