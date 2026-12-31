-- It opens and closes the page, and carries what goes between the page and the server.
local open = false

local function show(yes)
    open = yes
    SetNuiFocus(yes, yes)  -- the keyboard and the mouse, for the page or for the game
    local language = GetPlayerLanguage()
    if not Texts[language] then language = 'en' end
    SendNUIMessage({ type = 'show', open = yes, language = language, words = Texts[language] })
    if yes then TriggerServerEvent('my-resource:look') end
end

RegisterCommand('my-resource', function() show(not open) end, false)
RegisterKeyMapping('my-resource', 'my-resource', 'keyboard', 'F9')

-- What the page asks for. Always answer, although there is nothing to say.
RegisterNUICallback('add', function(_, answer) TriggerServerEvent('my-resource:add') answer(true) end)
RegisterNUICallback('close', function(_, answer) show(false) answer(true) end)

RegisterNetEvent('my-resource:total', function(total, last) SendNUIMessage({ type = 'total', total = total, last = last }) end)

-- Shift+Escape takes the control from any page. Then this one closes.
AddEventHandler('scarlett:focusTaken', function(name) if name == GetCurrentResourceName() and open then show(false) end end)
