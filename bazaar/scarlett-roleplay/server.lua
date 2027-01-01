-- Scarlett Roleplay (Apache-2.0). The orders: /job, /duty, /call and /gang for the players, /setjob and /setgang for the owner. And the pay.
local T, notify = Scarlett.text, Scarlett.notify
-- set scarlett_roleplay_minute 1000: a minute lasts a second. To try the pay, the hunger and the handcuffs without waiting.
MINUTE = math.max(20, GetConvarInt('scarlett_roleplay_minute', 60000))

local waiting = {}  -- the orders that are not there yet: with ESX or QBCore, /job and the others are theirs
local function command(name, about, act)
    waiting[#waiting + 1] = function()
        Scarlett.command(name, about, function(player, ...)
            if Aside() then return notify(player, T('Here this is decided by the framework of the server', 'Aquí esto lo decide el framework del servidor'), 'bad') end
            return act(player, ...)
        end)
    end
end
local function openOrders()
    if Aside() then return end
    local all = waiting
    waiting = {}
    for _, open in ipairs(all) do open() end
end
AddEventHandler('onResourceStop', function(name) if name ~= GetCurrentResourceName() then SetTimeout(1000, openOrders) end end)

-- ---------------------------------------------------------------- working or not

local function duty(player)
    local crew, _, id = MyCrew(player, 'job')
    if not crew then return notify(player, T('You have no job: /job', 'No tienes trabajo: /job'), 'bad') end
    SetDuty(player, not OnDuty[player])
    TriggerEvent('scarlett:job', player, GetCrew(player, 'job'))
    notify(player, OnDuty[player] and T('You are working: %s', 'Estás trabajando: %s', crew.label) or T('You are no longer working', 'Ya no estás trabajando'), OnDuty[player] and 'good' or nil)
end
command('duty', { help = T('Begins to work, or stops', 'Empieza a trabajar, o termina') }, duty)

-- ---------------------------------------------------------------- calls: from anybody to the ones who are working

local calls, last = {}, {}  -- job -> the last ones, player -> when they called

local function jobs()
    local all = {}
    for id, job in pairs(Crews.job) do all[#all + 1] = { value = id, label = job.label } end
    table.sort(all, function(a, b) return a.value < b.value end)
    return all
end

-- The postal code of a place, if this server has them.
local function postal(at)
    if GetResourceState('scarlett-postals') ~= 'started' then return nil end
    local near = exports['scarlett-postals']:NearestPostal(at)
    return near and near.code
end

local function tell(id, name, text, at, working)
    local list, code = calls[id] or {}, postal(at)
    calls[id] = list
    table.insert(list, 1, { name = name, text = text, at = at, code = code, when = os.time() })
    list[11] = nil
    for _, other in ipairs(working) do
        local far = math.floor(#((Scarlett.where(other) or at) - at))
        notify(other, code and T('%s, postal %s, at %d m: %s. It is in /job', '%s, postal %s, a %d m: %s. Está en /job', name, code, far, text) or T('%s, at %d m: %s. It is in /job', '%s, a %d m: %s. Está en /job', name, far, text))
    end
end

-- For other resources: who is working as police, and something that they should know, with where it is. CallPolice gives how many were told.
local function police()
    local all = {}
    for id, job in pairs(Crews.job) do if job.does == 'police' then for _, player in ipairs(Working(id)) do all[#all + 1] = { player = player, job = id } end end end
    return all
end
exports('IsPolice', function(player) for _, one in ipairs(police()) do if one.player == tonumber(player) then return true end end return false end)
exports('CountPolice', function() return #police() end)
exports('CallPolice', function(text, at)
    local told = 0
    for id, job in pairs(Crews.job) do
        local working = job.does == 'police' and Working(id) or {}
        if #working > 0 then tell(id, T('Alarm', 'Alarma'), text, at, working) told = told + #working end
    end
    return told
end)

command('call', { help = T('Asks for the police, an ambulance, a taxi...', 'Pide a la policía, una ambulancia, un taxi...'), args = {
    { name = T('who', 'a quién'), type = 'choice', options = jobs }, { name = T('what happens', 'qué pasa'), type = 'text' },
} }, function(player, id, text)
    local crew, at, working = Crews.job[id], Scarlett.where(player), Working(id)
    if #working == 0 or not at then return notify(player, T('%s: nobody is working now', '%s: ahora no hay nadie trabajando', crew.label), 'bad') end
    if (last[player] or 0) > GetGameTimer() then return notify(player, T('You have just called', 'Acabas de llamar'), 'bad') end
    last[player] = GetGameTimer() + 15000
    text = text:gsub('%c', ' ')
    if #text > 200 then text = text:sub(1, utf8.offset(text, 0, 200) - 1) end
    tell(id, Scarlett.name(player), text, at, working)
    notify(player, T('They know: %s', 'Avisado: %s', crew.label), 'good')
end)
AddEventHandler('playerDropped', function() last[tonumber(source)] = nil end)

local function callsMenu(player, id)
    return function()
        local options, me = {}, Scarlett.where(player)
        for _, call in ipairs(calls[id] or {}) do
            local ago = (os.time() - call.when) // 60
            options[#options + 1] = { label = call.name, note = call.text, value = call.code and T('%s, %d min ago', '%s, hace %d min', call.code, ago) or T('%d min ago', 'hace %d min', ago), action = function()
                TriggerClientEvent('scarlett-roleplay:mark', player, call.at.x, call.at.y, call.at.z, call.name, call.code)
                notify(player, T('It is on your map, at %d m', 'Está en tu mapa, a %d m', math.floor(#((Scarlett.where(player) or call.at) - call.at))), 'good')
                return false
            end }
        end
        return { title = T('Calls', 'Avisos'), empty = T('Nobody has called', 'Nadie ha llamado'), options = options }
    end
end

-- ---------------------------------------------------------------- the people of the street: street.lua

command('pullover', { help = T('Police: stops the car of the street in front, and says what its driver has to do', 'Policía: para el coche de la calle que tienes delante, y dice qué tiene que hacer quien lo lleva') }, function(player) StopAhead(player) end)
command('search', { help = T('Searches somebody of the street who is dead or gave up', 'Registra a alguien de la calle que está muerto o se ha rendido') }, function(player) SearchNear(player) end)

-- ---------------------------------------------------------------- /job and /gang

local function with(options, more) for _, option in ipairs(more) do options[#options + 1] = option end return options end

local function noJob(player)
    local options = {}
    for _, one in ipairs(jobs()) do
        local job = Crews.job[one.value]
        if job.open then options[#options + 1] = { label = job.label, value = T('%s every %d min', '%s cada %d min', Scarlett.cash(job.ranks[1].pay or 0), Config.pay_every), action = function()
            local owner = Owner(player)
            if not owner or MyCrew(player, 'job') then return end
            SetCrew(owner, 'job', one.value, 1, Scarlett.name(player))
            TellRank(owner, job, 1)
        end } end
    end
    return { title = T('You have no job', 'No tienes trabajo'), note = T('These take anybody. In the others, one of their bosses has to bring you in.', 'En estos entra cualquiera. En los demás te tiene que meter un jefe.'), options = options }
end

command('job', { help = T('Your job: what you can do in it, or the ones that you can take', 'Tu trabajo: lo que puedes hacer en él, o los que puedes coger') }, function(player)
    Scarlett.menu(player, function()
        local crew, rank, id = MyCrew(player, 'job')
        if not crew then return noJob(player) end
        local options = { { label = T('Working', 'Trabajando'), value = OnDuty[player] and T('Yes', 'Sí') or 'No', action = function() duty(player) end } }
        if OnDuty[player] then
            with(options, WorkOf(player, crew, id))
            options[#options + 1] = { label = T('Calls', 'Avisos'), value = #(calls[id] or {}), menu = callsMenu(player, id) }
        end
        return { title = crew.label, note = T('%s. %s every %d min', '%s. %s cada %d min', crew.ranks[rank].label, Scarlett.cash(crew.ranks[rank].pay or 0), Config.pay_every), options = with(options, CrewLines(player, 'job', id)) }
    end)
end)

command('gang', { help = T('Your gang', 'Tu banda') }, function(player)
    Scarlett.menu(player, function()
        local crew, rank, id = MyCrew(player, 'gang')
        if not crew then return { title = T('You are in no gang', 'No estás en ninguna banda'), empty = T('One of their leaders has to bring you in', 'Te tiene que meter uno de sus líderes'), options = {} } end
        return { title = crew.label, note = crew.ranks[rank].label, options = CrewLines(player, 'gang', id) }
    end)
end)

for kind, about in pairs({ job = { T('Gives a player a job', 'Da un trabajo a un jugador'), T('job', 'trabajo') }, gang = { T('Puts a player in a gang', 'Mete a un jugador en una banda'), T('gang', 'banda') } }) do
    command('set' .. kind, { admin = true, console = true, help = about[1], args = {
        { name = T('player', 'jugador'), type = 'player' },
        { name = about[2], type = 'choice', options = function()
            local all = { { value = 'none', label = T('None', 'Ninguno') } }
            for id, crew in pairs(Crews[kind]) do all[#all + 1] = { value = id, label = crew.label } end
            table.sort(all, function(a, b) return a.value < b.value end)
            return all
        end },
        { name = T('rank', 'grado'), help = T('1 is the lowest. Without it, the highest', '1 es el más bajo. Sin él, el más alto'), type = 'number', min = 1, max = 50, optional = true },
    } }, function(player, other, id, rank)
        local owner = Owner(other)
        if not owner then return notify(player, T('It is not known yet who that player is', 'Todavía no se sabe quién es ese jugador'), 'bad') end
        local crew = Crews[kind][id]
        if rank and not math.tointeger(rank) then return notify(player, T('The rank is a number like 1, 2 or 3', 'El grado es un número como 1, 2 o 3'), 'bad') end
        print(('%s: /set%s %s %s %s'):format(player == 0 and 'console' or GetPlayerName(player), kind, GetPlayerName(other), id, rank or ''))
        if not crew then SetCrew(owner, kind, nil) return notify(player, T('%s: none', '%s: ninguno', Scarlett.name(other)), 'good') end
        rank = math.min(math.tointeger(rank) or #crew.ranks, #crew.ranks)
        SetCrew(owner, kind, id, rank, Scarlett.name(other))
        TellRank(owner, crew, rank)
        if other ~= player then notify(player, ('%s: %s, %s'):format(Scarlett.name(other), id, Scarlett.read(crew.ranks[rank].label)), 'good') end
    end)
end

-- ---------------------------------------------------------------- the pay: by the minutes that each one is here

local minutes = {}
AddEventHandler('playerDropped', function() minutes[tonumber(source)] = nil end)

local function pay(player)
    local crew, rank, id = MyCrew(player, 'job')
    local working = crew and OnDuty[player]
    local amount = math.floor(working and crew.ranks[rank].pay or Config.help or 0)
    if amount < 1 or not Scarlett.money.give(player, amount, working and 'pay: ' .. id or 'help', 'bank') then return end
    notify(player, working and T('Your pay as %s: %s, in the bank', 'Tu nómina de %s: %s, en el banco', crew.label, Scarlett.cash(amount)) or T('Help for who is not working: %s, in the bank', 'Ayuda por no estar trabajando: %s, en el banco', Scarlett.cash(amount)), 'good')
end

CreateThread(function()
    while true do
        Wait(MINUTE)
        if not Aside() then
            -- What fails for one, or while another resource starts again, does not stop the clock of the others.
            local function safely(act, ...) local fine, why = pcall(act, ...) if not fine then print('^1' .. tostring(why) .. '^7') end end
            safely(LooseCuffs)
            for _, id in ipairs(GetPlayers()) do
                local player = tonumber(id)
                minutes[player] = (minutes[player] or 0) + 1
                if minutes[player] >= Config.pay_every then minutes[player] = 0 safely(pay, player) end
                safely(Hunger, player)
            end
        end
    end
end)

openOrders()
TriggerEvent('scarlett-roleplay:ready')
