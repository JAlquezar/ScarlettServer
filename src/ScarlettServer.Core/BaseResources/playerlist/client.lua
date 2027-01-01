-- Scarlett (Apache-2.0). F2: held, the list is there until it is let go. Pressed once, until it is pressed again. It does not take the control:
-- one can go on driving with it open.
local HELD, FRESH = 400, 2000  -- milliseconds
local WORDS = ({
    es = { players = 'Jugadores', you = 'Tú', alone = 'Por ahora solo estás tú', key = 'Lista de jugadores' },
    pt = { players = 'Jogadores', you = 'Você', alone = 'Por enquanto só está você', key = 'Lista de jogadores' },
})[GetPlayerLanguage()] or { players = 'Players', you = 'You', alone = 'For now it is only you', key = 'List of players' }

local page, open, pressed = false, nil, 0

local function close()
    if not open then return end
    open = nil
    SendNUIMessage({ type = 'close' })
end

local function show()
    local mine = {}
    open, pressed = mine, GetGameTimer()
    CreateThread(function()
        while open == mine do
            TriggerServerEvent('playerlist:ask')
            if not page then open = nil return end  -- to the chat, once
            Wait(FRESH)
        end
    end)
end

RegisterNetEvent('playerlist:here', function(all, most, name)
    if page then
        if open then SendNUIMessage({ type = 'list', players = all, most = most, name = name, me = GetPlayerServerId(PlayerId()) }) end
        return
    end
    for _, one in ipairs(all) do TriggerEvent('chat:addMessage', { args = { tostring(one.id), ('%s  %d ms'):format(one.name, one.ping) } }) end
end)

RegisterCommand('+playerlist', function() if open then close() pressed = 0 else show() end end, false)
RegisterCommand('-playerlist', function() if open and pressed > 0 and GetGameTimer() - pressed > HELD then close() end end, false)
RegisterKeyMapping('+playerlist', WORDS.key, 'keyboard', 'F2')

RegisterNUICallback('ready', function(_, cb) page = true cb(WORDS) end)
