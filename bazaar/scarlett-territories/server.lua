-- Scarlett Territories (Apache-2.0). Who takes each one, and what it pays. Everything is decided here: where the players are is what the server knows.
local T, notify = Scarlett.text, Scarlett.notify
local COLOURS = { 1, 3, 5, 7, 8, 15 }
local taking = {}  -- zone -> { crew, seconds }
local zones

local function colourOf(key)
    local sum = 0
    for i = 1, #key do sum = (sum * 31 + key:byte(i)) % 65536 end
    return COLOURS[sum % #COLOURS + 1]
end

local function progress(player, share, label) TriggerClientEvent('scarlett-territories:progress', player, share, label) end

zones = Scarlett.zones('territory', {
    help = T('The territories of the gangs', 'Los territorios de las bandas'), reach = Config.metres, least = 20,
    look = function(zone) return T('%s: %s', '%s: %s', zone.name, zone.label or T('nobody\'s', 'de nadie')), zone.owner and colourOf(zone.owner) or 0 end,
    enter = function(player, zone) notify(player, T('%s, territory of %s', '%s, territorio de %s', zone.name, zone.label or T('nobody', 'nadie'))) end,
    leave = function(player) if GetPlayerName(player) then progress(player) end end,
    removed = function(zone) taking[zone] = nil end,
})

local function tell(people, text, tone) for _, player in ipairs(people or {}) do notify(player, text, tone) end end

local function take(zone, crew, playing)
    local before = zone.owner
    taking[zone] = nil
    zone.owner, zone.label, zone.friends = crew.key, crew.label, crew.friends
    zones.save()
    tell(playing[before], T('You have lost %s: now it is of %s', 'Habéis perdido %s: ahora es de %s', zone.name, crew.label), 'bad')
    tell(playing[crew.key], T('%s is yours', '%s es vuestro', zone.name), 'good')
    local there = {}
    for _, player in ipairs(zones.inside(zone)) do
        progress(player)
        local one = Crews.of(player)
        if one and one.key == crew.key then there[#there + 1] = player end
    end
    TriggerEvent('scarlett-territories:taken', zone.name, crew.key, there)
end

local function step(zone, playing)
    local here, crews = {}, 0
    for _, player in ipairs(zones.inside(zone)) do
        local crew = GetEntityHealth(GetPlayerPed(player)) > 0 and Crews.of(player)
        if crew then
            if not here[crew.key] then here[crew.key] = { crew = crew, many = 0 } crews = crews + 1 end
            here[crew.key].many = here[crew.key].many + 1
        end
    end
    local now = taking[zone]
    local _, only = next(here)
    if crews == 1 and only.crew.key == zone.owner then
        if now then
            tell(playing[zone.owner], T('%s is still yours', '%s sigue siendo vuestro', zone.name), 'good')
            now = nil
        end
    elseif crews == 1 and only.many >= Config.people then
        if not now or now.crew.key ~= only.crew.key then
            now = { crew = only.crew, seconds = 0 }
            tell(playing[zone.owner], T('%s are taking %s from you', '%s os están quitando %s', only.crew.label, zone.name), 'bad')
            tell(playing[only.crew.key], T('You are taking %s: hold it for %d seconds', 'Estáis tomando %s: aguantad %d segundos', zone.name, Config.hold))
        end
        now.seconds = now.seconds + 1
    elseif crews == 0 and now then
        now.seconds = now.seconds - 1
        if now.seconds <= 0 then now = nil end
    end  -- with two gangs nobody wins anything until one of them goes
    taking[zone] = now
    if now and now.seconds >= Config.hold then return take(zone, now.crew, playing) end
    for _, player in ipairs(zones.inside(zone)) do progress(player, now and now.seconds / Config.hold, now and now.crew.label) end
end

-- A group of friends that no longer exists has no streets.
local function free(playing)
    for _, zone in ipairs(zones.all) do
        if zone.friends and not playing[zone.owner] then
            zone.owner, zone.label, zone.friends = nil, nil, nil
            zones.save()
        end
    end
end

local function pay(playing)
    for _, zone in ipairs(zones.all) do
        local people = zone.owner and playing[zone.owner]
        if people then
            local paid = people.crew.fund and exports['scarlett-roleplay']:MoveFund('gang', people.crew.id, Config.pay)
            local each = paid and Config.pay or Config.pay // #people
            if not paid and each > 0 then for _, player in ipairs(people) do Scarlett.money.give(player, each, 'territory: ' .. zone.name) end end
            if paid then tell(people, T('%s pays %s to your fund', '%s da %s a vuestro fondo', zone.name, Scarlett.cash(each)), 'good')
            elseif each > 0 then tell(people, T('%s pays you %s', '%s te da %s', zone.name, Scarlett.cash(each)), 'good') end
        end
    end
end

CreateThread(function()
    local seconds = 0
    while true do
        Wait(1000)
        if #zones.all > 0 then
            local playing = Crews.playing()
            free(playing)
            for _, zone in ipairs(zones.all) do step(zone, playing) end
            seconds = seconds + 1
            if Config.pay > 0 and seconds >= Config.pay_every * 60 then seconds = 0 pay(playing) end
        end
    end
end)

Scarlett.command('territories', { help = T('Who has each territory', 'De quién es cada territorio') }, function(player)
    local options = {}
    for i, zone in ipairs(zones.all) do options[i] = { label = zone.name, value = zone.label or T('Nobody', 'Nadie') } end
    Scarlett.menu(player, { title = T('Territories', 'Territorios'), empty = T('This server has none', 'Este servidor no tiene ninguno'), options = options })
end)

exports('GetTerritories', function()
    local all = {}
    for i, zone in ipairs(zones.all) do all[i] = { name = zone.name, owner = zone.owner, x = zone.x, y = zone.y, z = zone.z, metres = zone.reach } end
    return all
end)
