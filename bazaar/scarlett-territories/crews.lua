-- Scarlett Territories (Apache-2.0). Which gang is each one in: the one of scarlett-roleplay or of QBCore, or else the group of friends.
Crews = {}
local function on(name) return GetResourceState(name) == 'started' end

local function ofRoleplay(player)
    local gang = on('scarlett-roleplay') and exports['scarlett-roleplay']:GetGang(player)
    return gang and { key = 'gang:' .. gang.id, id = gang.id, label = gang.label, fund = true }
end

local qb
local function ofQBCore(player)
    if not on('qb-core') then qb = nil return end
    qb = qb or exports['qb-core']:GetCoreObject()
    local one = qb.Functions.GetPlayer(player)
    local gang = one and one.PlayerData.gang
    return gang and gang.name and gang.name ~= 'none' and { key = 'gang:' .. gang.name, id = gang.name, label = gang.label or gang.name }
end

local function ofFriends(player)
    local group = Config.groups and on('scarlett-groups') and exports['scarlett-groups']:GetGroup(player)
    if not group or not group.id then return end
    local leader = Scarlett.name(group.leader) or '?'
    return { key = 'group:' .. group.id, label = Scarlett.text('the group of %s', 'el grupo de %s', leader), friends = true }
end

-- { key, label, id, fund, friends }, or nothing. What another resource does wrong does not stop the territories.
function Crews.of(player)
    for _, ask in ipairs({ ofRoleplay, ofQBCore, ofFriends }) do
        local fine, crew = pcall(ask, player)
        if fine and crew then return crew end
    end
end

-- The ones of each gang who are playing now: key -> { player, ... }
function Crews.playing()
    local all = {}
    for _, id in ipairs(GetPlayers()) do
        local player = tonumber(id)
        local crew = Crews.of(player)
        if crew then
            all[crew.key] = all[crew.key] or { crew = crew }
            table.insert(all[crew.key], player)
        end
    end
    return all
end
