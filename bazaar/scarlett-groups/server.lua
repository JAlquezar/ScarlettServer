-- Scarlett Groups (Apache-2.0). Who is with whom is only known by the server, and each group hears only of its own.
local TEAMS = 8          -- the ones that the PvP of Scarlett has
local groupOf = {}       -- player -> { leader, members = { player, ... }, team }
local invitations = {}   -- player -> { group, ends }
local lastWords = {}     -- player -> when they talked
local teams = {}         -- team -> group
local ruleBefore

local function tell(player, key, ...) TriggerClientEvent('scarlett-groups:tell', player, key, ...) end
local function tellGroup(group, key, ...) for _, player in ipairs(group.members) do tell(player, key, ...) end end

local function place(list, wanted)
    for i, one in ipairs(list) do if one == wanted then return i end end
end

-- By number, by name, or by how the name begins if there is only one.
local function find(text)
    local number = math.tointeger(tonumber(text))
    if number and GetPlayerName(number) then return number end
    local wanted, found = text:lower(), nil
    if wanted == '' then return nil end
    for _, player in ipairs(GetPlayers()) do
        local name = GetPlayerName(player):lower()
        if name == wanted then return tonumber(player) end
        if name:sub(1, #wanted) == wanted then
            if found then return nil end
            found = tonumber(player)
        end
    end
    return found
end

-- ---------------------------------------------------------------- no damage between them

local function giveTeam(group)
    if Config.friendly_fire or group.team then return end
    for team = 1, TEAMS do
        if not teams[team] then
            teams[team], group.team = group, team
            for _, player in ipairs(group.members) do SetPlayerPvpTeam(player, team) end
            return
        end
    end
end

local function freeTeam(group)
    if not group.team then return end
    teams[group.team], group.team = nil, nil
    -- One that was left without a team gets this one.
    for _, other in pairs(groupOf) do if not other.team then return giveTeam(other) end end
end

-- Only 'on' becomes 'teams', that is the same but for the ones of a group. What the owner has closed stays closed.
if not Config.friendly_fire and GetConvar('scarlett_pvp', '') == 'on' then
    ruleBefore = 'on'
    SetConvar('scarlett_pvp', 'teams')
end

-- ---------------------------------------------------------------- the group

local function remove(player, key)
    local group = groupOf[player]
    if not group then return false end
    local name = GetPlayerName(player) or '?'
    table.remove(group.members, place(group.members, player))
    groupOf[player] = nil
    if group.team then SetPlayerPvpTeam(player, 0) end
    TriggerClientEvent('scarlett-groups:places', player, {})
    tellGroup(group, key, name)
    if #group.members < 2 then
        -- One alone is not a group.
        for _, last in ipairs(group.members) do
            groupOf[last] = nil
            if group.team then SetPlayerPvpTeam(last, 0) end
            TriggerClientEvent('scarlett-groups:places', last, {})
            tell(last, 'over')
        end
        group.members = {}
        freeTeam(group)
        for invited, one in pairs(invitations) do if one.group == group then invitations[invited] = nil end end
    elseif group.leader == player then
        group.leader = group.members[1]
        tellGroup(group, 'leads', GetPlayerName(group.leader))
    end
    return true
end

local function leads(player)
    local group = groupOf[player]
    if not group then return tell(player, 'alone') end
    if group.leader ~= player then return tell(player, 'only_leader', GetPlayerName(group.leader)) end
    return group
end

local function another(player, text)
    local other = find(text)
    if not other then return tell(player, 'who', text:sub(1, 32)) end
    if other == player then return tell(player, 'yourself') end
    return other
end

local orders = {}

function orders.help(player) tell(player, 'help') end

function orders.list(player)
    local group, names = groupOf[player], {}
    if not group then return tell(player, 'alone') end
    for i, one in ipairs(group.members) do names[i] = GetPlayerName(one) .. (one == group.leader and ' *' or '') end
    tell(player, 'members', #names, Config.most, table.concat(names, ', '))
end

function orders.invite(player, text)
    local other = another(player, text)
    if not other then return end
    local group = groupOf[player]
    if group and not leads(player) then return end
    if group and #group.members >= Config.most then return tell(player, 'full', Config.most) end
    if groupOf[other] then return tell(player, 'has_group', GetPlayerName(other)) end
    local waiting = invitations[other]
    if waiting and waiting.ends > GetGameTimer() then return tell(player, 'already_invited', GetPlayerName(other)) end
    invitations[other] = { by = player, group = group, ends = GetGameTimer() + Config.invitation * 1000 }
    tell(player, 'invited', GetPlayerName(other), Config.invitation)
    tell(other, 'invitation', GetPlayerName(player))
end

function orders.accept(player)
    local invitation = invitations[player]
    invitations[player] = nil
    if groupOf[player] then return tell(player, 'has_group', GetPlayerName(player)) end
    -- Who invited may have left, or be in another group by now.
    local group = invitation and groupOf[invitation.by]
    if not invitation or invitation.ends < GetGameTimer() or not GetPlayerName(invitation.by) or (group and invitation.group and group ~= invitation.group)
        or (group and group.leader ~= invitation.by) or (invitation.group and not group) then return tell(player, 'no_invitation') end
    if not group then
        group = { leader = invitation.by, members = { invitation.by } }
        groupOf[invitation.by] = group
        invitations[invitation.by] = nil
        giveTeam(group)
    end
    if #group.members >= Config.most then return tell(player, 'full', Config.most) end
    group.members[#group.members + 1] = player
    groupOf[player] = group
    if group.team then SetPlayerPvpTeam(player, group.team) end
    tellGroup(group, 'joined', GetPlayerName(player))
end

function orders.leave(player)
    local name = GetPlayerName(player)
    if not remove(player, 'left') then return tell(player, 'alone') end
    tell(player, 'left', name)
end

function orders.kick(player, text)
    local group, other = leads(player), nil
    if group then other = another(player, text) end
    if not other then return end
    if groupOf[other] ~= group then return tell(player, 'not_member', GetPlayerName(other)) end
    remove(other, 'kicked')
    tell(other, 'kicked_you')
end

function orders.leader(player, text)
    local group, other = leads(player), nil
    if group then other = another(player, text) end
    if not other then return end
    if groupOf[other] ~= group then return tell(player, 'not_member', GetPlayerName(other)) end
    group.leader = other
    tellGroup(group, 'leads', GetPlayerName(other))
end

RegisterCommand('group', function(player, args)
    if player == 0 then return print('/group is for the players') end
    local order = args[1] == nil and orders.list or orders[args[1]:lower()] or orders.help
    order(player, table.concat(args, ' ', 2))
end, false)

RegisterCommand('g', function(player, args)
    if player == 0 then return print('/g is for the players') end
    local group, text = groupOf[player], table.concat(args, ' '):sub(1, 200)
    if not group then return tell(player, 'alone') end
    if text == '' then return tell(player, 'say') end
    if IsPlayerChatMuted(player) then return tell(player, 'muted') end
    if GetGameTimer() - (lastWords[player] or -1000) < 700 then return tell(player, 'slowly') end
    lastWords[player] = GetGameTimer()
    print(('[group of %s] %s: %s'):format(GetPlayerName(group.leader), GetPlayerName(player), text))
    for _, one in ipairs(group.members) do TriggerClientEvent('scarlett-groups:say', one, GetPlayerName(player), text) end
end, false)

exports('AreTogether', function(one, other)
    local group = groupOf[tonumber(one)]
    return group ~= nil and group == groupOf[tonumber(other)]
end)

exports('GetGroup', function(player)
    local group = groupOf[tonumber(player)]
    return group and { leader = group.leader, members = { table.unpack(group.members) } } or nil
end)

-- Once each second, where the others are. Nobody else hears of it.
CreateThread(function()
    while true do
        Wait(1000)
        local done = {}
        for _, group in pairs(groupOf) do
            if not done[group] then
                done[group] = true
                local places = {}
                for i, player in ipairs(group.members) do
                    local at = GetEntityCoords(GetPlayerPed(player))
                    places[i] = { player, GetPlayerName(player), at.x, at.y, at.z, GetPlayerRoutingBucket(player) }
                end
                for _, player in ipairs(group.members) do TriggerClientEvent('scarlett-groups:places', player, places) end
            end
        end
    end
end)

AddEventHandler('playerDropped', function()
    local player = tonumber(source)
    remove(player, 'left')
    invitations[player], lastWords[player] = nil, nil
    for invited, one in pairs(invitations) do if one.by == player then invitations[invited] = nil end end
end)

AddEventHandler('onResourceStop', function(name)
    if name ~= GetCurrentResourceName() then return end
    for player, group in pairs(groupOf) do if group.team then SetPlayerPvpTeam(player, 0) end end
    if ruleBefore and GetConvar('scarlett_pvp', '') == 'teams' then SetConvar('scarlett_pvp', ruleBefore) end
end)
