-- Scarlett Groups (Apache-2.0). The side of the player: the texts, where the others are and the list on the screen.
local places = {}  -- the others: { number, name, x, y, z, bucket }
local marks = {}
local WHITE, DARK = 0xFFFFFF, 0x10141C
-- What is said because something could not be done. The page writes it in another colour.
local NO = {}
for key in ('alone who yourself full only_leader has_group already_invited no_invitation not_member say slowly muted kicked_you over'):gmatch('%S+') do NO[key] = true end

local function text(key, ...)
    local language = Config.language == 'auto' and GetPlayerLanguage() or Config.language
    return ((Texts[language] or Texts.en)[key] or Texts.en[key] or key):format(...)
end

RegisterNetEvent('scarlett-groups:tell', function(key, ...)
    if key == 'invitation' then PhoneAppDot('group', 1) end
    -- With the page open it is said there: who is looking at it does not look at the chat.
    if PhoneAppSay('notice', { key = key, text = text(key, ...), good = not NO[key] }) then return end
    TriggerEvent('chat:addMessage', { args = { text('title'), text(key, ...) } })
end)

RegisterNetEvent('scarlett-groups:say', function(name, words)
    if PhoneAppSay('said') then return end  -- the page is open: it asks for the conversation again
    TriggerEvent('chat:addMessage', { color = { 110, 200, 255 }, args = { ('[%s] %s'):format(text('title'), name), words } })
end)

-- On the map with its name.
local function onMap(at, name, sprite, colour)
    local mark = AddBlipForCoord(at.x, at.y, at.z)
    if sprite then SetBlipSprite(mark, sprite) end
    SetBlipColour(mark, colour)
    BeginTextCommandSetBlipName('STRING')
    AddTextComponentSubstringPlayerName(name)
    EndTextCommandSetBlipName(mark)
    return mark
end

local function forget(player)
    if marks[player] then RemoveBlip(marks[player]) marks[player] = nil end
end

-- The ones that are near already have the mark of Scarlett. The ones that are too far to be in this game get theirs here.
RegisterNetEvent('scarlett-groups:places', function(all)
    local me, near, others, bucket, far = GetPlayerServerId(PlayerId()), {}, {}, 0, {}
    for _, player in ipairs(GetActivePlayers()) do near[GetPlayerServerId(player)] = true end
    for _, one in ipairs(all) do if one[1] == me then bucket = one[6] end end
    for _, one in ipairs(all) do
        local player = one[1]
        if player ~= me and one[6] == bucket then
            others[#others + 1] = one
            if not near[player] then
                far[player] = true
                if marks[player] then SetBlipCoords(marks[player], one[3], one[4], one[5])
                else marks[player] = onMap(vector3(one[3], one[4], one[5]), one[2], nil, 2) end
            end
        end
    end
    for player in pairs(marks) do if not far[player] then forget(player) end end
    places = others
end)

-- The list is only a help. If it fails once it is left alone, and the group goes on with the chat and the map.
local function draw()
    local here = GetEntityCoords(PlayerPedId())
    DrawVimpRect(24, 400, 330, 16 + #places * 34, DARK, 0.6)
    for i, one in ipairs(places) do
        local away, y = #(here - vector3(one[3], one[4], one[5])), 374 + i * 34
        DrawVimpText(one[2], 38, y, 24, 'plain', WHITE)
        DrawVimpText(away < 1000 and text('meters', math.floor(away)) or text('kilometers', away / 1000), 340, y, 22, 'plain', WHITE, 0.7, 2)
    end
end

if Config.panel then
    CreateThread(function()
        while true do
            if #places > 0 then
                local ok, why = pcall(draw)
                if not ok then return print('without the list: ' .. tostring(why)) end
                Wait(0)
            else
                Wait(500)
            end
        end
    end)
end

AddEventHandler('onClientResourceStop', function(name)
    if name == GetCurrentResourceName() then for player in pairs(marks) do forget(player) end end
end)

-- The page, in the phone. Everything that it does is one of the orders of the chat.
if Config.phone ~= false then
    local language = Config.language == 'auto' and GetPlayerLanguage() or Config.language
    if not Texts[language] then language = 'en' end
    local words = Texts[language].page or Texts.en.page
    PhoneApp({ id = 'group', label = words.app, icon = 'group', color = '#2E7BD6', bar = '#0B1F3F', order = 10, words = words, language = language, opened = function() PhoneAppDot('group', 0) end })
end
