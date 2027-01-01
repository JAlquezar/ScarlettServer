-- Scarlett Bank (Apache-2.0). The side of the player: the icon, and what the page needs to know when it opens. The rest is in kit.lua.
local language = Config.language == 'auto' and GetPlayerLanguage() or Config.language
if not Texts[language] then language = 'en' end
local words = Texts[language]

PhoneApp({ id = 'bank', label = words.app, icon = 'money', color = '#1E8A63', bar = '#0B3B2E', order = 3, replaces = 'bank', words = words, language = language })

-- ---------------------------------------------------------------- the cash machines: the same page, without the phone

-- They are pieces of the map: the game says whether one is near by its model.
local MODELS = { 'prop_am_atm_bankofliberty_01a', 'prop_am_atm_conv_01a', 'prop_am_atm_generic_01a' }
local AROUND, REACH = 12.0, 1.2
local using, found = false, false

RegisterNetEvent('scarlett-bank:machine', function()
    if not PhoneAppAlone('bank', { width = 78, height = 62 }) then return end
    using = true
    while using and PhoneAppOpen() and not IsEntityDead(PlayerPedId()) do Wait(200) end
    if using and PhoneAppOpen() then PhoneAppClose() end
    using = false
    TriggerServerEvent('scarlett-bank:left')
end)

if Config.machines ~= false and ScarlettFindMapModel then CreateThread(function()
    while true do
        local pause, me = 1500, PlayerPedId()
        if not using and not PhoneAppOpen() and not IsPedInAnyVehicle(me, false) and not IsEntityDead(me) and ScarlettFindMapModel(MODELS, AROUND) then
            pause = 250
            if not found then
                found = true
                TriggerServerEvent('scarlett-bank:found')
            end
            local till = ScarlettFindMapModel(MODELS, REACH) and GetGameTimer() + 400 or 0
            while GetGameTimer() < till and not using do
                pause = 0
                BeginTextCommandDisplayHelp('STRING')
                AddTextComponentSubstringPlayerName('~INPUT_CONTEXT~ ' .. words.machine)
                EndTextCommandDisplayHelp(0, false, false, -1)
                if IsControlJustPressed(0, 38) then
                    TriggerServerEvent('scarlett-bank:machine')
                    Wait(1000)
                end
                Wait(0)
            end
        end
        Wait(pause)
    end
end) end
