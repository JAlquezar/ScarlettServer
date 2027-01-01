-- Scarlett Postals (Apache-2.0). /postal, and which codes this server has: the ones of the file of its owner, or the ones of where there are
-- streets. Only the game knows that, so the players say it, and the one that most of them say is kept.
local T, notify = Scarlett.text, Scarlett.notify
local ME, KEPT = GetCurrentResourceName(), 'streets'

-- ---------------------------------------------------------------- the file of the owner

local own  -- the resource that has it

local function read(name)
    local file = GetResourceMetadata(name, 'postal_file', 0)
    if not file then return end
    local fine, list = pcall(json.decode, LoadResourceFile(name, file) or '')
    local many, out = Postals.fromList(fine and list)
    if out > 0 then print(('%s/%s: %d entries are not a code. Each one is { "x": 120.5, "y": -340.0, "code": "512" }, with up to 5 letters or digits'):format(name, file, out)) end
    if many == 0 then return print(('%s/%s has no codes'):format(name, file)) end
    print(('%d postal codes of %s/%s'):format(many, name, file))
    return true
end

local streets, votes, said = GetResourceKvpString(KEPT), {}, {}  -- the map that is used, how many players said each one, and who did
if not Postals.good(streets) then streets = nil end
if streets then votes[streets] = 1 end

local function tell(player) TriggerClientEvent('scarlett-postals:codes', player, own and Postals.all() or false, streets or false) end
-- without: one that is going away.
local function choose(without)
    own = nil
    for i = 0, GetNumResources() - 1 do
        local name = GetResourceByFindIndex(i)
        if name and name ~= ME and name ~= without and GetResourceState(name) == 'started' and read(name) then own = name break end
    end
    if not own then if streets then Postals.fromStreets(streets) else Postals.fromList(nil) end end
end
choose()
AddEventHandler('onResourceStart', function(name) if name ~= ME and name ~= own and GetResourceMetadata(name, 'postal_file', 0) then choose() tell(-1) end end)
AddEventHandler('onResourceStop', function(name) if name == own then choose(name) tell(-1) end end)

-- ---------------------------------------------------------------- where there are streets

local told = {}  -- the list of an owner may be long: nobody gets it more than four times in a minute
AddEventHandler('playerDropped', function() told[source] = nil end)

RegisterNetEvent('scarlett-postals:here', function(theirs)
    local player = source
    local who = GetPlayerIdentifierByType(player, 'license') or player
    if Postals.good(theirs) and not said[who] then
        said[who] = true
        votes[theirs] = (votes[theirs] or 0) + 1
        if theirs ~= streets and votes[theirs] > (votes[streets or ''] or 0) then
            streets = theirs
            SetResourceKvp(KEPT, streets)
            if not own then Postals.fromStreets(streets) end
        end
    end
    local asked = told[player]
    if not asked or GetGameTimer() - asked.since > 60000 then asked = { since = GetGameTimer(), times = 0 } told[player] = asked end
    asked.times = asked.times + 1
    if asked.times <= 4 then tell(player) end
end)

-- ---------------------------------------------------------------- /postal

Scarlett.command('postal', {
    help = T('The postal code where you are. With a code, the way there; /postal off takes the way away, and /postal hide the one of the screen', 'El código postal donde estás. Con un código, la ruta hasta él; /postal off quita la ruta, y /postal hide el de la pantalla'),
    args = { { name = T('code', 'código'), type = 'word', optional = true } },
}, function(player, word)
    if not Postals.on() then return notify(player, T('The postal codes are off in this server', 'Los códigos postales están apagados en este servidor'), 'bad') end
    local at, asked = Scarlett.where(player), (word or ''):lower()
    if asked == 'off' then return TriggerClientEvent('scarlett-postals:way', player) end
    if asked == 'hide' or asked == 'show' then return TriggerClientEvent('scarlett-postals:screen', player, asked == 'show') end
    if #Postals.all() == 0 then return notify(player, T('The postal codes are not known yet. Try again in a moment', 'Todavía no se saben los códigos postales. Prueba dentro de un momento'), 'bad') end
    if asked == '' then
        local one = at and Postals.near(at)
        if not one then return notify(player, T('It is not known yet where you are', 'Todavía no se sabe dónde estás'), 'bad') end
        return notify(player, one.metres < 200 and T('You are at %s', 'Estás en el %s', one.code) or T('The nearest postal code is %s, at %d m', 'El código postal más cercano es el %s, a %d m', one.code, math.floor(one.metres)))
    end
    local one = Postals.find(asked)
    if not one then return notify(player, T('There is no postal code %s', 'No hay ningún código postal %s', asked:sub(1, 20):upper()), 'bad') end
    TriggerClientEvent('scarlett-postals:way', player, one[3], one[1], one[2])
    local far = at and math.floor(math.sqrt((at.x - one[1]) ^ 2 + (at.y - one[2]) ^ 2))
    notify(player, far and T('The way to %s is on your map: %d m', 'La ruta al %s está en tu mapa: %d m', one[3], far) or T('The way to %s is on your map', 'La ruta al %s está en tu mapa', one[3]), 'good')
end)

-- ---------------------------------------------------------------- for the other resources

exports('NearestPostal', Postals.near)
-- As the scripts of nearest-postal ask for it.
exports('getPostalServer', function(at)
    local one = Postals.near(at)
    return one and { code = one.code, dist = one.metres } or nil
end)
