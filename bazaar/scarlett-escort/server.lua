-- Scarlett Escort (Apache-2.0). Everything is here: the server keeps what each escort does, and the game that has it near does it. When you get in
-- the car of somebody else, or the one who moved it leaves, the next game goes on with the same.
local T, notify = Scarlett.text, Scarlett.notify
local escorts = {}  -- player -> { ped, waits = they told it to stay, tries }
local after = {}    -- player -> when another one may come

local function gone(player)
    local mine = escorts[player]
    escorts[player] = nil
    if mine and DoesEntityExist(mine.ped) then DeleteEntity(mine.ped) end
end

-- What it does from now on. In a car there may be no room for it: then it goes on foot until there is.
local function follow(player, car)
    local mine = escorts[player]
    local steps = { { protect = GetPlayerPed(player), near = Config.behind, ride = true } }
    if car then table.insert(steps, 1, { enter = car, warp = true }) end
    return ScarlettPedTasks(mine.ped, steps)
end

local function bring(player)
    local had = escorts[player]
    gone(player)
    local body = GetPlayerPed(player)
    local at, turn = GetEntityCoords(body), math.rad(GetEntityHeading(body))
    local ped = CreatePed(4, Config.models[math.random(#Config.models)], at.x + math.sin(turn) * Config.behind, at.y - math.cos(turn) * Config.behind, at.z, GetEntityHeading(body), true, true)
    if not ped or ped == 0 then return false end
    escorts[player] = { ped = ped, tries = had and had.tries or 0 }
    SetEntityRoutingBucket(ped, GetPlayerRoutingBucket(player))
    if Config.weapon then GiveWeaponToPed(ped, Config.weapon, Config.rounds, false, true) end
    local car = GetVehiclePedIsIn(body, false)
    return follow(player, car ~= 0 and car or nil)
end

AddEventHandler('scarlett:task', function(ped, what, step, word, why)
    for player, mine in pairs(escorts) do
        if mine.ped == ped then
            if what == 'dead' then
                escorts[player] = nil
                after[player] = os.time() + Config.wait
                notify(player, T('Your escort has died. In %d seconds you can call another one', 'Tu escolta ha muerto. En %d segundos puedes llamar a otro', Config.wait), 'bad')
                SetTimeout(20000, function() if DoesEntityExist(ped) then DeleteEntity(ped) end end)
            elseif what == 'failed' and word == 'enter' then
                follow(player)
            elseif what == 'failed' then
                print(('the escort of %s could not %s: %s'):format(GetPlayerName(player) or player, word, tostring(why)))
                gone(player)
            end
            return
        end
    end
end)

-- The ones that have been left behind, or are in another dimension. They have two looks to catch up.
CreateThread(function()
    while true do
        Wait(3000)
        local all = {}
        for player in pairs(escorts) do all[#all + 1] = player end
        for _, player in ipairs(all) do
            local mine = escorts[player]
            if not GetPlayerName(player) then gone(player)
            elseif not DoesEntityExist(mine.ped) then escorts[player] = nil
            elseif not mine.waits then
                local away = #(GetEntityCoords(mine.ped) - GetEntityCoords(GetPlayerPed(player)))
                local apart = GetEntityRoutingBucket(mine.ped) ~= GetPlayerRoutingBucket(player)
                mine.tries = (apart or away > Config.lost) and mine.tries + 1 or 0
                if mine.tries >= 2 then mine.tries = 0 bring(player) end
            end
        end
    end
end)
AddEventHandler('playerDropped', function() gone(tonumber(source)) after[tonumber(source)] = nil end)

Scarlett.command('escort', { help = T('Calls somebody who goes with you and protects you, or sends them away', 'Llama a alguien que va contigo y te protege, o lo despide'), admin = Config.admin, args = {
    { name = T('what', 'qué'), help = T('Nothing, stay or come', 'Nada, stay (quieto) o come (ven)'), type = 'choice', options = { 'stay', 'come' }, optional = true },
} }, function(player, what)
    local mine = escorts[player]
    if what and not mine then return notify(player, T('You have no escort: /escort', 'No tienes escolta: /escort'), 'bad') end
    if what == 'stay' then
        mine.waits = true
        ScarlettPedTasks(mine.ped, { stay = true })
        return notify(player, T('Your escort waits here', 'Tu escolta espera aquí'))
    elseif what == 'come' then
        mine.waits = false
        follow(player)
        return notify(player, T('Your escort comes with you', 'Tu escolta va contigo'))
    elseif mine then
        gone(player)
        return notify(player, T('Your escort goes away', 'Tu escolta se va'))
    end
    local left = (after[player] or 0) - os.time()
    if left > 0 then return notify(player, T('Another one comes in %d seconds', 'Otro llega en %d segundos', left), 'bad') end
    if bring(player) then notify(player, T('Your escort is here. /escort stay, /escort come, and /escort sends them away', 'Aquí está tu escolta. /escort stay, /escort come, y /escort lo despide'), 'good')
    else notify(player, T('Nobody can come now', 'Ahora no puede venir nadie'), 'bad') end
end)
