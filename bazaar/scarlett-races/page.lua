-- Scarlett Races (Apache-2.0). What the page draws, and its buttons, that are the orders of /race with the same rules.
local looking = {}  -- player -> { track, laps, all }: what their page shows

-- The shape of a track, seen from above. The page needs no more than this to draw it.
local function shape(points, most)
    local list, step = {}, math.max(1, #points / most)
    local i = 1.0
    while i <= #points do
        local point = points[math.floor(i)]
        list[#list + 1], i = { math.floor(point[1]), math.floor(point[2]) }, i + step
    end
    return list
end

local function tracks()
    local list = {}
    for i, name in ipairs(Races.names()) do
        if i > 60 then break end
        local track = Races.load(name)
        list[i] = { name = name, points = #track.points, km = Races.long(track) / 1000, loop = track.loop == true, kind = Races.kindOf(track), shape = shape(track.points, 40), author = track.author }
        local first = Races.best(name, 1)[1]
        if first then list[i].record = { name = first.name, time = Races.clock(first.time) } end
    end
    return list
end

local function state(player)
    local look, now = looking[player] or {}, { me = player, may = Races.records(player), laps = Config.laps, wait = Config.wait, fewest = Config.fewest, races = {} }
    local all, mine = Races.all(), Races.of(player)
    for i, one in ipairs(all) do
        now.races[i] = { id = one.id, track = one.track, laps = one.laps, by = one.by, open = one.state == 'ready', starts = math.max(0, (one.starts - GetGameTimer()) // 1000), racers = #Races.standings(one), mine = one == mine or nil }
    end
    local race = Races.get(look.race) or mine or all[1]  -- the one that they look at, or theirs
    if look.all then now.tracks, look.all = tracks(), nil end
    if look.track and Races.load(look.track) then
        now.best = { track = look.track, laps = look.laps, list = {} }
        local who, first = GetPlayerIdentifierByType(player, 'license') or GetPlayerIdentifier(player, 0), nil
        for i, one in ipairs(Races.best(look.track, look.laps)) do
            first = first or one.time
            now.best.list[i] = { name = one.name, time = Races.clock(one.time), gap = i > 1 and ('+%.3f'):format((one.time - first) / 1000) or nil, mine = one.who == who or nil }
        end
    end
    local making = Races.recording(player)
    if making then
        now.recording = { name = making.name, points = #making.points, km = Races.long({ points = making.points }) / 1000, shape = shape(making.points, 80) }
        local at = GetEntityCoords(GetPlayerPed(player))
        now.recording.at = { math.floor(at.x), math.floor(at.y) }
    end
    local sprint = Races.sprinting(player) or Races.sprintNear(player)
    if sprint then
        now.sprint = { by = sprint.by, km = sprint.metres / 1000, open = sprint.state == 'ready', starts = math.max(0, (sprint.starts - GetGameTimer()) // 1000), mine = Races.sprinting(player) ~= nil or nil, racers = {} }
        for i, one in ipairs(Races.sprintStandings(sprint)) do now.sprint.racers[i] = { player = one.player, name = one.racer.name, left = math.floor(one.left) } end
    end
    now.sprints, now.dashWait = not Sprint.off or nil, Sprint.wait
    if race then
        now.race = { id = race.id, track = race.track, laps = race.laps, by = race.by, open = race.state == 'ready', starts = math.max(0, (race.starts - GetGameTimer()) // 1000), total = race.total, racers = {}, clock = race.began and GetGameTimer() - race.began or nil }
        for i, one in ipairs(Races.standings(race)) do
            local at = GetEntityCoords(GetPlayerPed(one.player))
            now.race.racers[i] = { player = one.player, name = one.racer.name, passed = one.racer.passed, place = one.racer.place, time = one.racer.place and Races.clock(one.racer.when - race.began) or nil, at = { math.floor(at.x), math.floor(at.y) } }
        end
    end
    return now
end

local function name(about) return type(about.track) == 'string' and about.track or '' end
local function changes(order) return function(player, about)
    order(player, name(about), about.laps)
    looking[player] = looking[player] or {}
    looking[player].all = true
    return true
end end

PhoneOrders({
    -- all: also the tracks. The page asks for them when it opens, and later only for what moves
    look = function(player, about)
        looking[player] = { all = about.all == true, track = name(about) ~= '' and name(about) or nil, race = math.tointeger(tonumber(about.race)), laps = math.max(1, math.min(Config.laps, math.tointeger(tonumber(about.laps)) or 1)) }
    end,
    start = changes(Races.orders.start), join = changes(Races.orders.join), leave = changes(Races.orders.leave), back = changes(Races.orders.back),
    record = changes(Races.orders.record), save = changes(Races.orders.save), cancel = changes(Races.orders.cancel), delete = changes(Races.orders.delete),
    sprint = changes(Races.orders.sprint),
}, { state = state, pause = 300, free = { look = true } })

AddEventHandler('playerDropped', function() looking[source] = nil end)
