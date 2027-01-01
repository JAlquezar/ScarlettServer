-- Voice (Apache-2.0). The microphone, the sound and the indicator are the ones of the game of Scarlett. Here is what the players do with it: how far
-- they speak, how loud they hear each one, and what the server answers about their radio.
local language = GetPlayerLanguage()
local function T(en, es, pt, ...) return (language == 'es' and es or language == 'pt' and pt or en):format(...) end

local function tell(text)
    if GetResourceState('scarlett') == 'started' then return exports.scarlett:notify(text) end
    TriggerEvent('chat:addMessage', { args = { T('Voice', 'Voz', 'Voz'), text } })
end

-- ---------------------------------------------------------------- how far: a whisper, a voice, a shout

local WAYS = {
    { times = 0.25, name = T('You whisper', 'Susurras', 'Você sussurra') },
    { times = 1.0, name = T('You speak as usual', 'Hablas normal', 'Você fala normal') },
    { times = 2.0, name = T('You shout', 'Gritas', 'Você grita') },
}
local way, before = 2, nil

-- The metres of a normal voice: the ones of server.cfg, or the ones of the server.
local function usual()
    local asked = tonumber(GetConvar('voice_range', ''))
    if asked and asked > 0 then return asked + 0.0, true end
    NetworkSetTalkerProximity(0.0)
    return NetworkGetTalkerProximity(), false
end

local function speak()
    local metres, asked = usual()
    if way ~= 2 or asked then NetworkSetTalkerProximity(metres * WAYS[way].times) end
    return metres * WAYS[way].times
end

RegisterCommand('voicerange', function()
    way = way % #WAYS + 1
    tell(T('%s: you are heard up to %d m', '%s: se te oye hasta %d m', '%s: ouvem você até %d m', WAYS[way].name, math.floor(speak() + 0.5)))
end, false)
RegisterKeyMapping('voicerange', T('Whisper, speak or shout', 'Susurrar, hablar o gritar', 'Sussurrar, falar ou gritar'), 'keyboard', 'F9')

CreateThread(function()
    while true do
        local asked = GetConvar('voice_range', '')
        if asked ~= before then
            before = asked
            speak()
        end
        Wait(2000)
    end
end)

-- For the other resources: exports.voice:GetWay() is 1, 2 or 3, and SetWay(way) changes it without a notice.
exports('GetWay', function() return way end)
exports('SetWay', function(to)
    if not WAYS[to] then return false end
    way = to
    speak()
    return true
end)

-- ---------------------------------------------------------------- how loud each one is, in this computer

-- The server finds who it is: by the radio one also talks to people who are far away. The volume itself is only known here.
RegisterNetEvent('voice:volume', function(what, name, id, loud)
    if what == 'how' then return tell(T('/volume and a name, and how loud you hear them: from 0 to 200', '/volume y un nombre, y cómo de alto le oyes: de 0 a 200', '/volume e um nome, e com que volume você o ouve: de 0 a 200')) end
    if what == 'nobody' then return tell(T('There is nobody with that name: %s', 'No hay nadie con ese nombre: %s', 'Não há ninguém com esse nome: %s', name)) end
    if what == 'several' then return tell(T('There is more than one: %s', 'Hay más de uno: %s', 'Há mais de um: %s', name)) end
    local now = ScarlettVoiceVolume(id, loud and math.max(0, math.min(200, loud)) / 100 or nil)
    if now then tell(T('%s: %d %%', '%s: %d %%', '%s: %d %%', name, math.floor(now * 100 + 0.5))) end
end)

-- ---------------------------------------------------------------- the radio

RegisterNetEvent('voice:radio', function(what, channel)
    if what == 'in' then tell(T('Radio: channel %d', 'Radio: canal %d', 'Rádio: canal %d', channel))
    elseif what == 'work' then tell(T('Radio: the one of your work. /radio and a number, for another', 'Radio: la de tu trabajo. /radio y un número, para otra', 'Rádio: o do seu emprego. /radio e um número, para outro'))
    elseif what == 'off' then tell(T('Radio off', 'Radio apagada', 'Rádio desligado'))
    else tell(T('/radio and a channel from 1 to %d, or /radio off', '/radio y un canal del 1 al %d, o /radio off', '/radio e um canal de 1 a %d, ou /radio off', channel)) end
end)
