-- Scarlett Lab (Apache-2.0). Keeps the answers and writes the report.
local sessions = {}  -- player -> { name, list, at, answers = { id -> { result, words, notes } }, car, tidy, functions = true when they are looking at functions }
local SAME = { ['sí'] = 'yes', si = 'yes', saltar = 'skip', atras = 'back', ['atrás'] = 'back', fin = 'stop', empezar = 'start', funciones = 'functions', ropa = 'clothes', roupas = 'clothes',
    sim = 'yes', ['não'] = 'no', nao = 'no', pular = 'skip', voltar = 'back', fim = 'stop', ['começar'] = 'start', comecar = 'start', ['funções'] = 'functions', funcoes = 'functions' }

local function tell(player, key, ...) TriggerClientEvent('scarlett-lab:tell', player, key, ...) end

local function word(key, ...)
    return ((Texts[GetConvar('scarlett_language', 'en')] or Texts.en)[key] or Texts.en[key]):format(...)
end

-- Why a test cannot be done now, or nil.
local function missing(test)
    if test.needs and GetResourceState(test.needs) ~= 'started' then return word('needs', test.needs) end
    if test.two and #GetPlayers() < 2 then return word('needs_two') end
end

local function clean(session)
    if session.car and DoesEntityExist(session.car) then DeleteEntity(session.car) end
    session.car = nil
    local tidy = session.tidy or {}
    session.tidy = nil
    for _, undo in ipairs(tidy) do undo() end
end

local function cell(text) return (text:gsub('[%c|]', ' ')) end

-- All the tests, also the ones that were not reached. There are many more functions: of those, only the answered ones.
local function listed(session)
    if not session.functions then return Tests end
    local list = {}
    for _, look in ipairs(session.list) do
        if session.answers[look.id] and session.answers[look.id].result then list[#list + 1] = look end
    end
    return list
end

-- One report for each time. True and its name when it could be written, and how many answers of each there are.
local function report(session, part)
    local count = { yes = 0, no = 0, skip = 0 }
    local lines = { '# ' .. word('report'), '', '- ' .. word('report_when', os.date('%Y-%m-%d %H:%M')),
        '- ' .. word('report_server', GetConvar('sv_hostname', '?'), GetConvar('scarlett_version', '?')), '- ' .. word('report_who', session.name), '' }
    if part then lines[#lines + 1] = word('report_part') .. '\n' end
    lines[#lines + 1] = word('report_head')
    lines[#lines + 1] = '|---|---|---|---|'
    for _, test in ipairs(listed(session)) do
        local answer = session.answers[test.id] or { notes = {} }
        local why = not answer.result and missing(test)
        if answer.result then count[answer.result] = count[answer.result] + 1 end
        lines[#lines + 1] = ('| %s | %s | %s | %s |'):format(test.id, word(answer.result or (why and 'impossible') or 'later'), cell(answer.words or why or ''), cell(table.concat(answer.notes, '; ')))
    end
    if count.yes + count.no + count.skip == 0 then return nil, nil, count end
    local file = ('reports/%s_%s.md'):format(os.date('%Y-%m-%d_%H%M%S'), session.number)
    local ok = SaveResourceFile(GetCurrentResourceName(), file, table.concat(lines, '\n') .. '\n', -1)
    if ok then print(('%s: %d yes, %d no, %d skipped. %s'):format(session.name, count.yes, count.no, count.skip, file)) end
    return ok, file, count
end

local function finish(player)
    local session = sessions[player]
    sessions[player] = nil
    clean(session)
    TriggerClientEvent('scarlett-lab:show', player, nil)
    local ok, file, count = report(session, session.at <= #session.list)
    if ok == nil then tell(player, 'nothing')
    elseif ok then tell(player, 'saved', count.yes, count.no, count.skip, file)
    else tell(player, 'not_saved') end
    if session.functions then tell(player, 'progress', Progress()) end
end

local function note(player, key, ...)
    local session = sessions[player]
    local test = session.list[session.at]
    local answer = session.answers[test.id] or { notes = {} }
    session.answers[test.id] = answer
    if #answer.notes < 6 then answer.notes[#answer.notes + 1] = word(key, ...) end
end

-- What a test needs from the server.
local prepare = {}

function prepare.car(player, session)
    local ped = GetPlayerPed(player)
    local at, side = GetEntityCoords(ped), math.rad(GetEntityHeading(ped))
    local car = CreateVehicle(Config.car, at.x + math.cos(side) * 4.0, at.y + math.sin(side) * 4.0, at.z + 0.5, GetEntityHeading(ped), true, true)
    if car == 0 then note(player, 'car_failed') return tell(player, 'car_failed') end
    SetVehicleNumberPlateText(car, 'LAB')
    session.car = car
end

local function show(player)
    local session = sessions[player]
    clean(session)
    local test = session.list[session.at]
    if not test then return finish(player) end
    TriggerClientEvent('scarlett-lab:show', player, session.at, #session.list, test.id)
    if prepare[test.id] then prepare[test.id](player, session) end
    if not LookServer[test.id] then return end
    session.tidy = {}
    local failed = LookServer[test.id](player, function(undo) table.insert(session.tidy, undo) end)
    if failed then note(player, failed) tell(player, failed) end
end

local orders = {}

function orders.start(player, id)
    if sessions[player] then return tell(player, 'already') end
    local list, names, from = {}, {}, 1
    for i, test in ipairs(Tests) do
        names[i] = test.id
        if not missing(test) then
            list[#list + 1] = test
            if test.id == id then from = #list end
        end
    end
    if id ~= '' and list[from].id ~= id then return tell(player, 'no_test', id:sub(1, 24), table.concat(names, ', ')) end
    sessions[player] = { name = GetPlayerName(player), number = player, list = list, at = from, answers = {} }
    show(player)
end

-- Without anything more, the ones that nobody has seen yet. With a group, all of it. With a function, from that one on.
function orders.functions(player, which)
    if sessions[player] then return tell(player, 'already') end
    local list, from, wanted = {}, nil, which:lower()
    for _, look in ipairs(AllLooks) do
        if Looks[wanted] then
            if look.group == wanted then list[#list + 1] = look end
        elseif wanted ~= '' then
            list[#list + 1] = look
            for _, name in ipairs(look.functions) do if name:lower() == wanted then from = from or #list end end
        elseif not IsSeen(look) then list[#list + 1] = look end
    end
    if wanted ~= '' and not Looks[wanted] and not from then return tell(player, 'no_look', which:sub(1, 40), table.concat(Groups, ', ')) end
    if #list == 0 then return tell(player, 'all_seen') end
    sessions[player] = { name = GetPlayerName(player), number = player, list = list, at = from or 1, answers = {}, functions = true }
    tell(player, 'progress', Progress())
    show(player)
end

-- What they wear, or the pieces of a category, or one of them put on. It is not a test, and it does not change the one that is on.
function orders.clothes(player, rest)
    local which, number = rest:match('^(%S*)%s*(%d*)')
    TriggerClientEvent('scarlett-lab:clothes', player, which:lower():sub(1, 40), number:sub(1, 6))
end

local function answer(result)
    return function(player, words)
        local session = sessions[player]
        local id = session.list[session.at].id
        local one = session.answers[id] or { notes = {} }
        one.result, one.words = result, words:sub(1, 300)
        session.answers[id] = one
        Learn(session.list[session.at], result, one.words)
        TriggerClientEvent('scarlett-lab:answered', player, id, result, one.words)
        session.at = session.at + 1
        show(player)
    end
end

orders.yes, orders.no, orders.skip = answer('yes'), answer('no'), answer('skip')

function orders.back(player)
    sessions[player].at = math.max(1, sessions[player].at - 1)
    show(player)
end

orders.stop = finish

RegisterCommand('lab', function(player, args)
    if player == 0 then return print('/lab is for the players') end
    local name = (args[1] or ''):lower()
    local order = orders[SAME[name] or name]
    if not order then return tell(player, 'help') end
    if order ~= orders.start and order ~= orders.functions and order ~= orders.clothes and not sessions[player] then return tell(player, 'not_started') end
    order(player, table.concat(args, ' ', 2))
end, true)

-- What the game of the player noticed by itself: only the known words, and only of the test that is on.
local NOTES = { motion_no = true, motion_came = true, key_came = true, page_pressed = true, page_taken = true, zone_in = true, zone_out = true, thing_failed = true, person_failed = true, no_clothes = true, failed = true, phone_info = true, apps_touched = true, apps_info = true, apps_gone = true, apps_locked = true, apps_failed = true, ground_point = true, notice_old = true, notice_came = true, button_old = true, rows_no = true, rows_took = true, rows_back = true, button_came = true, button_pressed = true, gesture_came = true, phone_failed = true, places_info = true, places_failed = true, model_info = true, model_failed = true, piece_info = true, piece_none = true, piece_big = true, sound_info = true, sound_failed = true, drawing_info = true, postals_info = true, photo_info = true, photo_failed = true, board_info = true, board_failed = true }

RegisterNetEvent('scarlett-lab:note', function(id, key, words)
    local player = tonumber(source)
    local session = sessions[player]
    local test = session and session.list[session.at]
    if test and test.id == id and NOTES[key] then note(player, key, type(words) == 'string' and words:sub(1, 400) or '') end
end)

AddEventHandler('playerDropped', function()
    local player = tonumber(source)
    local session = sessions[player]
    if not session then return end
    sessions[player] = nil
    clean(session)
    report(session, true)
end)

AddEventHandler('onResourceStop', function(name)
    if name ~= GetCurrentResourceName() then return end
    for _, session in pairs(sessions) do
        clean(session)
        report(session, true)
    end
end)
