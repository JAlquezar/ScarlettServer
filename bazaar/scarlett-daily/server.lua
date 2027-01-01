-- Scarlett Daily (Apache-2.0). Which ones there are today, how much of each one is done, and the prizes. Nothing of it is asked to the games.
local T, notify = Scarlett.text, Scarlett.notify
local KEY = 'scarlett-daily'
local EVERY = 2000                        -- ms between two looks at where everybody is
local ON_FOOT, IN_VEHICLE = 12.0, 110.0   -- metres per second. More than that is not moving: it is a jump, and does not count
local NEEDS = { race = 'scarlett-races', podium = 'scarlett-races', event = 'scarlett-events', territory = 'scarlett-territories', eat = 'scarlett-city' }

-- ---------------------------------------------------------------- the ones of today

-- The same number for everybody in the same day, and in any order that the resources start.
local function dice(day, id)
    local sum = 17
    for c in (day .. id):gmatch('.') do sum = (sum * 131 + c:byte()) % 2147483647 end
    return sum
end

local today = { day = '', tasks = {} }
local function tasks()
    local day = os.date('%Y-%m-%d')
    if today.day == day then return today end
    local all = {}
    for _, task in ipairs(Config.tasks) do
        local needs = NEEDS[task.kind]
        if not needs or GetResourceState(needs) == 'started' then all[#all + 1] = task end
    end
    table.sort(all, function(a, b) return dice(day, a.id) < dice(day, b.id) end)
    today = { day = day, tasks = {} }
    local used = {}
    for _, task in ipairs(all) do  -- two of the same kind would be one
        if not used[task.kind] and #today.tasks < Config.each_day then
            used[task.kind] = true
            today.tasks[#today.tasks + 1] = task
        end
    end
    return today
end

-- ---------------------------------------------------------------- what each one has done: { day, done = { id -> how much }, paid = { id -> true } }

local files, dirty = {}, {}  -- player -> what they have done, with who it is of
local function file(player)
    local owner = Scarlett.owner(player)
    if not owner then return nil end
    local day = tasks().day
    local mine = files[player]
    if not mine or mine.owner ~= owner then
        local kept = Scarlett.data.get(player, KEY)
        mine = { owner = owner, now = type(kept) == 'table' and kept or {} }
        files[player] = mine
    end
    if mine.now.day ~= day then mine.now = { day = day, done = {}, paid = {} } end
    return mine.now
end
local function keep(player)
    if dirty[player] and files[player] and Scarlett.owner(player) == files[player].owner then Scarlett.data.set(player, KEY, files[player].now) end
    dirty[player] = nil
end

local function pay(player, amount, text)
    if amount > 0 then Scarlett.money.give(player, amount, 'daily', 'bank') end
    notify(player, text, 'good')
end

local function add(player, kind, much)
    player = tonumber(player)
    local now = player and file(player)
    if not now then return end
    for _, task in ipairs(tasks().tasks) do
        if task.kind == kind and not now.paid[task.id] then
            now.done[task.id] = math.min(task.amount, (now.done[task.id] or 0) + much)
            dirty[player] = true
            if now.done[task.id] >= task.amount then
                now.paid[task.id] = true
                keep(player)  -- first it is written that it was paid
                pay(player, task.prize, T('Done: %s. %s in the bank', 'Hecho: %s. %s en el banco', task.label, Scarlett.cash(task.prize)))
                local left = 0
                for _, one in ipairs(tasks().tasks) do if not now.paid[one.id] then left = left + 1 end end
                if left == 0 then pay(player, Config.all, T('All of today done: %s more in the bank', 'Todo lo de hoy, hecho: %s más en el banco', Scarlett.cash(Config.all))) end
            end
        end
    end
end

-- ---------------------------------------------------------------- what is counted

local last = {}  -- player -> { at, world, moved }
local function look(player, now)
    local at, world = Scarlett.where(player), GetPlayerRoutingBucket(player)
    local was = last[player]
    if not at then return end
    last[player] = { at = at, world = world, time = now, moved = was and was.moved or now }
    if not was or was.world ~= world then return end
    local metres, seconds = #(at - was.at), math.max(0.5, (now - was.time) / 1000)
    local driving = GetVehiclePedIsIn(GetPlayerPed(player), false) ~= 0
    if metres < 0.5 or metres > seconds * (driving and IN_VEHICLE or ON_FOOT) then return end
    last[player].moved = now
    add(player, driving and 'drive' or 'walk', metres)
end

CreateThread(function()
    local minute = GetGameTimer()
    while true do
        Wait(EVERY)
        local now = GetGameTimer()
        for _, id in ipairs(GetPlayers()) do look(tonumber(id), now) end
        if now - minute >= 60000 then
            minute = now
            for player, one in pairs(last) do
                if now - one.moved < 180000 then
                    add(player, 'play', 1)
                    if #Scarlett.near(player, 60.0) > 0 then add(player, 'together', 1) end
                end
                keep(player)
            end
        end
    end
end)

AddEventHandler('scarlett-races:finished', function(player, _, place)
    add(player, 'race', 1)
    if place <= 3 then add(player, 'podium', 1) end
end)
AddEventHandler('scarlett-events:won', function(player) add(player, 'event', 1) end)
AddEventHandler('scarlett-territories:taken', function(_, _, players) for _, player in ipairs(players) do add(player, 'territory', 1) end end)
AddEventHandler('scarlett:consumed', function(player) add(player, 'eat', 1) end)

AddEventHandler('playerDropped', function()
    local player = tonumber(source)
    keep(player)
    files[player], last[player] = nil, nil
end)
AddEventHandler('onResourceStop', function(name) if name == GetCurrentResourceName() then for player in pairs(files) do keep(player) end end end)

-- ---------------------------------------------------------------- /daily

local function shown(task, done)
    if task.kind == 'drive' or task.kind == 'walk' then return ('%.1f / %.1f km'):format(done / 1000, task.amount / 1000) end
    return ('%d / %d'):format(math.floor(done), task.amount)
end

Scarlett.command('daily', { help = T('What there is to do today, and how much of it you have done', 'Lo que hay para hacer hoy, y cuánto llevas') }, function(player)
    Scarlett.menu(player, function()
        local now, options = file(player), {}
        if not now then return nil end
        for i, task in ipairs(tasks().tasks) do
            options[i] = { label = task.label, note = T('Prize: %s', 'Premio: %s', Scarlett.cash(task.prize)), value = now.paid[task.id] and T('Done', 'Hecho') or shown(task, now.done[task.id] or 0) }
        end
        return { title = T('Today', 'Hoy'), note = T('All of them: %s more. Tomorrow there are others', 'Todas: %s más. Mañana hay otras', Scarlett.cash(Config.all)), options = options }
    end)
end)
