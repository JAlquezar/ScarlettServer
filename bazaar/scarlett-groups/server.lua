-- Scarlett Groups (Apache-2.0). Who is with whom is only known by the server, and each group hears only of its own.
local TEAMS = 8          -- the ones that the PvP of Scarlett has
local groupOf = {}       -- player -> { leader, members = { player, ... }, team }
local invitations = {}   -- player -> { group, ends }
local lastWords = {}     -- player -> when they talked
local teams = {}         -- team -> group
local ruleBefore
local last = 0

-- With ESX or QBCore the phone knows the name of the character of each one. Without it, or without them, it is the one of the player.
local function nameOf(player)
    local known = GetPlayerName(player)
    if not known or GetResourceState('scarlett-phone') ~= 'started' then return known end
    local ok, name = pcall(function() return exports['scarlett-phone']:GetName(player) end)
    return ok and name or known
end

local function tell(player, key, ...) TriggerClientEvent('scarlett-groups:tell', player, key, ...) end
local function tellGroup(group, key, ...) for _, player in ipairs(group.members) do tell(player, key, ...) end end

local function place(list, wanted)
    for i, one in ipairs(list) do if one == wanted then return i end end
end

-- By number, by name, or by how the name begins if there is only one.
local function find(text)
    local number = math.tointeger(tonumber(text))
    if number and nameOf(number) then return number end
    local wanted, found = text:lower(), nil
    if wanted == '' then return nil end
    for _, player in ipairs(GetPlayers()) do
        local name = nameOf(player):lower()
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
    local name = nameOf(player) or '?'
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
        tellGroup(group, 'leads', nameOf(group.leader))
    end
    return true
end

local function leads(player)
    local group = groupOf[player]
    if not group then return tell(player, 'alone') end
    if group.leader ~= player then return tell(player, 'only_leader', nameOf(group.leader)) end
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
    for i, one in ipairs(group.members) do names[i] = nameOf(one) .. (one == group.leader and ' *' or '') end
    tell(player, 'members', #names, Config.most, table.concat(names, ', '))
end

function orders.invite(player, text)
    local other = another(player, text)
    if not other then return end
    local group = groupOf[player]
    if group and not leads(player) then return end
    if group and #group.members >= Config.most then return tell(player, 'full', Config.most) end
    if groupOf[other] then return tell(player, 'has_group', nameOf(other)) end
    local waiting = invitations[other]
    if waiting and waiting.ends > GetGameTimer() then return tell(player, 'already_invited', nameOf(other)) end
    invitations[other] = { by = player, group = group, ends = GetGameTimer() + Config.invitation * 1000 }
    tell(player, 'invited', nameOf(other), Config.invitation)
    tell(other, 'invitation', nameOf(player))
end

function orders.accept(player)
    local invitation = invitations[player]
    invitations[player] = nil
    if groupOf[player] then return tell(player, 'has_group', nameOf(player)) end
    -- Who invited may have left, or be in another group by now.
    local group = invitation and groupOf[invitation.by]
    if not invitation or invitation.ends < GetGameTimer() or not nameOf(invitation.by) or (group and invitation.group and group ~= invitation.group)
        or (group and group.leader ~= invitation.by) or (invitation.group and not group) then return tell(player, 'no_invitation') end
    if not group then
        last = last + 1
        group = { id = ('%d-%d'):format(os.time(), last), leader = invitation.by, members = { invitation.by } }
        groupOf[invitation.by] = group
        invitations[invitation.by] = nil
        giveTeam(group)
    end
    if #group.members >= Config.most then return tell(player, 'full', Config.most) end
    group.members[#group.members + 1] = player
    groupOf[player] = group
    if group.team then SetPlayerPvpTeam(player, group.team) end
    tellGroup(group, 'joined', nameOf(player))
end

function orders.decline(player)
    local invitation = invitations[player]
    if not invitation or invitation.ends < GetGameTimer() then return tell(player, 'no_invitation') end
    invitations[player] = nil
    if nameOf(invitation.by) then tell(invitation.by, 'declined', nameOf(player)) end
end

function orders.leave(player)
    local name = nameOf(player)
    if not remove(player, 'left') then return tell(player, 'alone') end
    tell(player, 'left', name)
end

function orders.kick(player, text)
    local group, other = leads(player), nil
    if group then other = another(player, text) end
    if not other then return end
    if groupOf[other] ~= group then return tell(player, 'not_member', nameOf(other)) end
    remove(other, 'kicked')
    tell(other, 'kicked_you')
end

function orders.leader(player, text)
    local group, other = leads(player), nil
    if group then other = another(player, text) end
    if not other then return end
    if groupOf[other] ~= group then return tell(player, 'not_member', nameOf(other)) end
    group.leader = other
    tellGroup(group, 'leads', nameOf(other))
end

RegisterCommand('group', function(player, args)
    if player == 0 then return print('/group is for the players') end
    local order = args[1] == nil and orders.list or orders[args[1]:lower()] or orders.help
    order(player, table.concat(args, ' ', 2))
end, false)

-- What was said last, for who opens the page later. It goes with the group.
local function talk(player, text)
    local group = groupOf[player]
    if not group then return tell(player, 'alone') end
    if text == '' then return tell(player, 'say') end
    if IsPlayerChatMuted(player) then return tell(player, 'muted') end
    if GetGameTimer() - (lastWords[player] or -1000) < 700 then return tell(player, 'slowly') end
    lastWords[player] = GetGameTimer()
    print(('[group of %s] %s: %s'):format(nameOf(group.leader), nameOf(player), text))
    group.said = group.said or {}
    group.said[#group.said + 1] = { by = player, name = nameOf(player), x = text, t = os.time() }
    if #group.said > 40 then table.remove(group.said, 1) end
    for _, one in ipairs(group.members) do TriggerClientEvent('scarlett-groups:say', one, nameOf(player), text) end
    return true
end

RegisterCommand('g', function(player, args)
    if player == 0 then return print('/g is for the players') end
    talk(player, table.concat(args, ' '):sub(1, 200))
end, false)

exports('AreTogether', function(one, other)
    local group = groupOf[tonumber(one)]
    return group ~= nil and group == groupOf[tonumber(other)]
end)

exports('GetGroup', function(player)
    local group = groupOf[tonumber(player)]
    return group and { id = group.id, leader = group.leader, members = { table.unpack(group.members) } } or nil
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
                    places[i] = { player, nameOf(player), at.x, at.y, at.z, GetPlayerRoutingBucket(player) }
                end
                for _, player in ipairs(group.members) do TriggerClientEvent('scarlett-groups:places', player, places) end
            end
        end
    end
end)

-- ---------------------------------------------------------------- the page: the same orders, with buttons

-- Who may be invited is who the phone shows them: with characters, only the ones that are near.
local function others(player)
    local list, group = {}, groupOf[player]
    if GetResourceState('scarlett-phone') ~= 'started' then return list end
    local ok, people = pcall(function() return exports['scarlett-phone']:GetPeople(player) end)
    for _, one in ipairs(ok and people or {}) do
        local other = exports['scarlett-phone']:GetPlayerByNumber(one.number)
        if other and not (group and groupOf[other] == group) then
            local waiting = invitations[other]
            list[#list + 1] = { player = other, name = one.name, near = one.near, taken = groupOf[other] ~= nil, waiting = waiting ~= nil and waiting.ends > GetGameTimer() }
        end
    end
    return list
end

local function state(player)
    local group, invitation = groupOf[player], invitations[player]
    local now = { me = player, most = Config.most, people = others(player), members = {}, talk = {}, safe = group ~= nil and group.team ~= nil }
    if invitation and invitation.ends > GetGameTimer() and nameOf(invitation.by) then now.invitation = nameOf(invitation.by) end
    if not group then return now end
    now.leader, now.talk = group.leader, group.said or {}
    local bucket, writes = GetPlayerRoutingBucket(player), GetResourceState('scarlett-contacts') == 'started'
    for i, one in ipairs(group.members) do
        local at = GetEntityCoords(GetPlayerPed(one))
        now.members[i] = { player = one, name = nameOf(one), x = math.floor(at.x), y = math.floor(at.y), here = GetPlayerRoutingBucket(one) == bucket, number = writes and exports['scarlett-phone']:GetNumber(one) or nil }
    end
    return now
end

-- The page says a number of player. The orders take it as they take the one that is written in the chat, with the same rules.
local function with(order) return function(player, about) order(player, tostring(math.tointeger(tonumber(about.player)) or '')) return true end end
PhoneOrders({
    look = function() end,
    invite = with(orders.invite), kick = with(orders.kick), leader = with(orders.leader),
    accept = function(player) orders.accept(player) return true end,
    decline = function(player) orders.decline(player) return true end,
    leave = function(player) orders.leave(player) return true end,
    say = function(player, about) return talk(player, PhoneClean(about.text, 200)) end,
}, { state = state, pause = 300, free = { look = true } })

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
