-- Scarlett Roleplay (Apache-2.0). Who is what: a job and a gang are the same thing here, a "crew" with ranks, people and a fund.
-- It is kept by who plays and not by the connection, so a boss may also fire somebody who is not here.
Crews = { job = {}, gang = {} }  -- kind -> id -> { label, ranks, does, bills, open, fund, from }

-- With ESX or QBCore the jobs are theirs: this one stays quiet.
local OTHERS = { 'es_extended', 'qb-core', 'qbx_core' }
local told
function Aside()
    for _, name in ipairs(OTHERS) do
        local state = GetResourceState(name)
        if state == 'started' or state == 'starting' then
            if told ~= name then told = name print(('the jobs, hunger and wounds are off: here they are of %s'):format(name)) end
            return true
        end
    end
    return false
end

-- ---------------------------------------------------------------- what is kept: who:<owner>, staff:<kind>:<id> and fund:<kind>:<id>

local files, here = {}, {}  -- owner -> file, player -> owner

local function read(key) local fine, all = pcall(json.decode, GetResourceKvpString(key) or '{}') return fine and type(all) == 'table' and all or {} end
function File(owner)
    if not files[owner] then files[owner] = read('who:' .. owner) end
    return files[owner]
end
function KeepFile(owner) SetResourceKvp('who:' .. owner, json.encode(File(owner))) end

-- Who plays that player, or nothing while it is not known.
function Owner(player)
    local owner = Scarlett.owner(player)
    here[player] = owner
    return owner
end
function Playing(owner)
    for _, id in ipairs(GetPlayers()) do if Owner(tonumber(id)) == owner then return tonumber(id) end end
end
AddEventHandler('playerDropped', function()
    local player = tonumber(source)
    if here[player] then files[here[player]] = nil end
    here[player] = nil
end)

local function staffKey(kind, id) return ('staff:%s:%s'):format(kind, id) end
function Staff(kind, id) return read(staffKey(kind, id)) end

-- ---------------------------------------------------------------- the fund

local function fundKey(kind, id) return ('fund:%s:%s'):format(kind, id) end
function Fund(kind, id)
    local kept = tonumber(GetResourceKvpString(fundKey(kind, id)) or nil)
    return math.floor(kept or Crews[kind][id] and Crews[kind][id].fund or 0)
end
-- All of it or nothing: it does not go under zero.
function MoveFund(kind, id, amount)
    local now = Fund(kind, id) + amount
    if not Crews[kind][id] or now < 0 then return false end
    SetResourceKvp(fundKey(kind, id), tostring(math.floor(now)))
    return true
end

-- ---------------------------------------------------------------- who is in which one

-- The crew, the rank and the id. Nothing for who is in none, or in one that this server no longer has.
function CrewOf(owner, kind)
    local mine = owner and File(owner)[kind]
    local crew = mine and Crews[kind][mine.id]
    if crew then return crew, math.min(mine.rank, #crew.ranks), mine.id end
end
function MyCrew(player, kind) return CrewOf(Owner(player), kind) end
function IsBoss(player, kind, id)
    local crew, rank, mine = MyCrew(player, kind)
    return crew ~= nil and mine == id and crew.ranks[rank].boss == true
end

OnDuty = {}  -- player -> true

-- The radio of the work, while they work. After it, the channel that they had.
local before = {}
local function tune(player)
    if not SetPlayerRadio or GetResourceState('pma-voice') == 'started' then return end
    local crew = MyCrew(player, 'job')
    local channel = OnDuty[player] and crew and tonumber(crew.radio)
    if channel then
        before[player] = before[player] or GetPlayerRadio(player)
        SetPlayerRadio(player, channel)
    elseif before[player] then
        SetPlayerRadio(player, before[player])
        before[player] = nil
    end
end
-- The police of the game does not look for one of its own, nor for who has just been arrested.
local quiet = {}  -- player -> until when
local function spare(player)
    if not ScarlettSetMaxStars or not GetPlayerName(player) then return end
    local crew = MyCrew(player, 'job')
    local own = Config.police_safe and OnDuty[player] and crew and crew.does == 'police'
    if own or (quiet[player] or 0) > GetGameTimer() then ScarlettSetMaxStars(player, 0) else ScarlettSetMaxStars(player) end
end
function LeaveAlone(player, seconds)
    local till = GetGameTimer() + math.floor(seconds * 1000)
    quiet[player] = till
    spare(player)
    SetTimeout(math.floor(seconds * 1000) + 50, function() if quiet[player] == till then quiet[player] = nil spare(player) end end)
end
function SetDuty(player, on)
    OnDuty[player] = on or nil
    tune(player)
    spare(player)
end
function SetCrew(owner, kind, id, rank, name)
    local file = File(owner)
    local was = file[kind]
    if was and was.id ~= id then
        local all = Staff(kind, was.id)
        all[owner] = nil
        SetResourceKvp(staffKey(kind, was.id), json.encode(all))
    end
    file.name = name or file.name
    file[kind] = id and { id = id, rank = rank } or nil
    KeepFile(owner)
    if id then
        local all = Staff(kind, id)
        all[owner] = true
        SetResourceKvp(staffKey(kind, id), json.encode(all))
    end
    local player = Playing(owner)
    if not player then return end
    if kind == 'job' and (not was or was.id ~= id) then SetDuty(player, false) end
    TriggerEvent('scarlett:' .. kind, player, GetCrew(player, kind))
end

function Working(id)
    local all = {}
    for player in pairs(OnDuty) do local _, _, mine = MyCrew(player, 'job') if mine == id then all[#all + 1] = player end end
    return all
end
AddEventHandler('playerDropped', function() local player = tonumber(source) OnDuty[player], before[player], quiet[player] = nil, nil, nil end)
AddEventHandler('onResourceStop', function(name) if name == GetCurrentResourceName() then for player in pairs(before) do SetDuty(player, false) end end end)

-- ---------------------------------------------------------------- for other resources

-- { id, label, rank, rankLabel, boss, duty }, or nothing.
function GetCrew(player, kind)
    local crew, rank, id = MyCrew(tonumber(player), kind)
    if not crew then return nil end
    local duty
    if kind == 'job' then duty = OnDuty[tonumber(player)] == true end
    return { id = id, label = crew.label, rank = rank, rankLabel = crew.ranks[rank].label, boss = crew.ranks[rank].boss == true, duty = duty }
end

local function add(kind, id, crew, from)
    id = tostring(id):lower()
    if not id:match('^[%w_%-]+$') or type(crew) ~= 'table' or type(crew.ranks) ~= 'table' or #crew.ranks == 0 then
        print(('^1%s "%s" is not added: it needs a name without spaces, and at least one rank^7'):format(kind, id))
        return false
    end
    Crews[kind][id] = { label = crew.label or id, ranks = crew.ranks, does = crew.does, bills = crew.bills, open = crew.open, fund = crew.fund, from = from }
    Scarlett.explain()  -- the chat offers the ones that there are now
    return true
end
for id, job in pairs(Config.jobs or {}) do add('job', id, job) end
for id, gang in pairs(Config.gangs or {}) do add('gang', id, gang) end

exports('AddJob', function(id, job) return add('job', id, job, GetInvokingResource()) end)
exports('AddGang', function(id, gang) return add('gang', id, gang, GetInvokingResource()) end)
exports('GetJob', function(player) return GetCrew(player, 'job') end)
exports('GetGang', function(player) return GetCrew(player, 'gang') end)
exports('GetFund', function(kind, id) return Crews[kind] and Fund(kind, id) end)
exports('MoveFund', function(kind, id, amount) amount = math.tointeger(tonumber(amount)) return amount ~= nil and Crews[kind] ~= nil and MoveFund(kind, id, amount) end)
exports('GetWorking', function(id) return Working(id) end)

AddEventHandler('onResourceStop', function(name)
    for _, all in pairs(Crews) do for id, crew in pairs(all) do if crew.from == name then all[id] = nil end end end
end)
