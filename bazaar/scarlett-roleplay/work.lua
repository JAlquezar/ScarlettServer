-- Scarlett Roleplay (Apache-2.0). What the people of a job do to the ones that they have near. Each thing is looked at again when it is
-- chosen: that they still work there, and that the other one is still near.
local T, notify = Scarlett.text, Scarlett.notify
local NEAR = 5.0

local function license(player) return (GetPlayerIdentifierByType(player, 'license'):gsub('^license:', '')) end
local cuffed = {}  -- player -> until when
local function works(player, id) local _, _, mine = MyCrew(player, 'job') return OnDuty[player] and mine == id and not cuffed[player] end
-- The job of who is working as police, or nothing.
function PoliceAt(player)
    local crew, _, id = MyCrew(player, 'job')
    return crew and crew.does == 'police' and works(player, id) and id or nil
end
local function isNear(player, other)
    if player == other then return true end
    for _, one in ipairs(Scarlett.near(player, NEAR + 2.0)) do if one.player == other then return true end end
    return false
end

-- A menu with who is near. what: { title, me, fits, option(other) } where option is a line without its name.
local function people(player, id, what)
    return function()
        local options = {}
        local function add(other, label, value)
            if what.fits and not what.fits(other) then return end
            local line = what.option(other)
            local act = line.action
            line.label, line.value = label, line.value or value
            if act then line.action = function(_, given)
                if not works(player, id) then notify(player, T('You cannot do that now', 'Ahora no puedes hacer eso'), 'bad') return false end
                if not GetPlayerName(other) or not isNear(player, other) then return notify(player, T('They are too far away', 'Está demasiado lejos'), 'bad') end
                return act(given)
            end end
            options[#options + 1] = line
        end
        if what.me then add(player, T('Myself', 'Yo')) end
        for _, one in ipairs(Scarlett.near(player, NEAR)) do add(one.player, one.name, ('%d m'):format(math.floor(one.metres))) end
        return { title = what.title, note = what.note, empty = what.empty or T('There is nobody near', 'No hay nadie cerca'), options = options }
    end
end

-- ---------------------------------------------------------------- questions: the other one says yes or no

local asked = {}  -- player -> until when nobody asks them anything else

-- Whether that player may be asked now. Whoever says no is left alone for a while: answered(true) is the only thing that ends it before.
function MayAsk(player, other)
    if not GetPlayerName(other) or not isNear(player, other) then notify(player, T('They are too far away', 'Está demasiado lejos'), 'bad') return nil end
    if (asked[other] or 0) > GetGameTimer() then notify(player, T('They have just been asked something: wait a little', 'Acaban de preguntarle algo: espera un poco'), 'bad') return nil end
    local till = GetGameTimer() + 30000
    asked[other] = till
    return function(yes) if yes and asked[other] == till then asked[other] = nil end end
end

local function bill(player, other, id, amount)
    local crew, answered = Crews.job[id], MayAsk(player, other)
    if not answered then return end
    local name, done = Scarlett.name(player), false
    local function answers(paid)
        return function()
            if done then return false end
            done = true
            answered(paid)
            if not paid then notify(player, T('%s does not pay', '%s no paga', Scarlett.name(other)), 'bad') return false end
            if not Scarlett.money.take(other, amount, 'bill: ' .. id) then
                notify(other, T('You do not have that much', 'No tienes tanto'), 'bad')
                notify(player, T('%s cannot pay', '%s no puede pagar', Scarlett.name(other)), 'bad')
                return false
            end
            local own = GetPlayerName(player) and math.floor(amount * Config.share) or 0
            if own > 0 and not Scarlett.money.give(player, own, 'bill: ' .. id, 'bank') then own = 0 end
            MoveFund('job', id, amount - own)
            notify(other, T('Paid: %s', 'Pagado: %s', Scarlett.cash(amount)), 'good')
            notify(player, T('%s pays %s. %s is for you, in the bank', '%s paga %s. %s es para ti, en el banco', Scarlett.name(other), Scarlett.cash(amount), Scarlett.cash(own)), 'good')
            return false
        end
    end
    notify(player, T('Asked', 'Pedido'))
    Scarlett.menu(other, { title = crew.label, note = T('%s asks you for %s', '%s te pide %s', name, Scarlett.cash(amount)), options = {
        { label = T('Pay', 'Pagar'), value = Scarlett.cash(amount), action = answers(true) }, { label = T('Do not pay', 'No pagar'), action = answers(false) },
    } })
end

-- ---------------------------------------------------------------- the police

local whose, away = {}, {}  -- player -> who plays, and who left with them on -> until when
local function cuff(other, on, till)
    cuffed[other] = on and (till or GetGameTimer() + Config.cuffs * 60000) or nil
    whose[other] = on and Owner(other) or nil
    if not GetPlayerName(other) then return end
    EndCarrying(other, not on)
    Scarlett.hold(other, on or IsCarried(other))
    TriggerClientEvent('scarlett-roleplay:cuffs', other, on == true)
    notify(other, on and T('You are in handcuffs', 'Estás esposado') or T('You are free', 'Estás libre'), on and 'bad' or 'good')
end
function IsCuffed(player) return cuffed[player] ~= nil end
exports('IsCuffed', function(player) return IsCuffed(tonumber(player)) end)
function LooseCuffs()
    for other, till in pairs(cuffed) do if GetGameTimer() > till then cuff(other, false) end end
    for owner, till in pairs(away) do if GetGameTimer() > till then away[owner] = nil end end
end
AddEventHandler('playerDropped', function()
    local player = tonumber(source)
    if cuffed[player] and whose[player] then away[whose[player]] = cuffed[player] end  -- leaving does not take them off
    cuffed[player], whose[player], asked[player] = nil, nil, nil
end)
RegisterNetEvent('scarlett-roleplay:here', function()
    local player = tonumber(source)
    local owner = not Aside() and Owner(player)
    local till = owner and away[owner]
    if not till then return end
    away[owner] = nil
    if till > GetGameTimer() then cuff(player, true, till) end
end)
AddEventHandler('onResourceStop', function(name)
    if name == GetCurrentResourceName() then for other in pairs(cuffed) do Scarlett.hold(other, false) end end
end)

local function fine(player, other, id, why, amount)
    if not Scarlett.money.take(other, amount, 'fine: ' .. Scarlett.read(why, 'en')) then return notify(player, T('%s cannot pay', '%s no puede pagar', Scarlett.name(other)), 'bad') end
    MoveFund('job', id, amount)
    notify(other, T('You are fined %s: %s', 'Te multan con %s: %s', Scarlett.cash(amount), why), 'bad')
    notify(player, T('%s pays %s', '%s paga %s', Scarlett.name(other), Scarlett.cash(amount)), 'good')
end

-- The police of the game arrests somebody. What it costs is decided here, once: the game arrests them again while its agents are around, so they
-- are taken out of there, to the street of the nearest police station, and for a while nobody looks for them.
local LONGEST = 25  -- seconds that the way there may take
local arrested = {}  -- player -> { minutes }: they are on the way

local function station(player)
    local at, best, metres = GetEntityCoords(GetPlayerPed(player)), nil, nil
    for _, one in ipairs(Config.stations or {}) do
        local far = #(vector2(at.x, at.y) - vector2(one.x, one.y))
        if not metres or far < metres then best, metres = one, far end
    end
    return best
end

local function out(player, mine)
    if arrested[player] ~= mine then return end
    arrested[player] = nil
    LeaveAlone(player, Config.arrest_quiet or 30)
    if mine.minutes > 0 then cuff(player, true, GetGameTimer() + math.floor(mine.minutes * 60000)) end
end
RegisterNetEvent('scarlett-roleplay:out', function() local player = tonumber(source) out(player, arrested[player]) end)
AddEventHandler('playerDropped', function() arrested[tonumber(source)] = nil end)

AddEventHandler('scarlett:playerArrested', function(player, stars)
    if Aside() or arrested[player] then return end
    local id
    for name, crew in pairs(Crews.job) do if crew.does == 'police' and (not id or name < id) then id = name end end
    if not id then return end
    local amount, mine, to = math.floor(stars * Config.arrest_fine), { minutes = stars * (Config.arrest_cuffs or 0) }, station(player)
    arrested[player] = mine
    LeaveAlone(player, LONGEST + (Config.arrest_quiet or 30))
    if VimpAllowTeleport then VimpAllowTeleport(player, LONGEST * 1000) end  -- it is us who take them there
    TriggerClientEvent('scarlett-roleplay:arrested', player, to and { to.x, to.y } or {}, Config.arrest_quiet or 30)
    SetTimeout(LONGEST * 1000, function() out(player, mine) end)  -- their game did not answer
    local paid = amount > 0 and Scarlett.money.take(player, amount, 'fine: arrested')
    if paid then
        MoveFund('job', id, amount)
        notify(player, T('You are arrested. You pay %s', 'Te han detenido. Pagas %s', Scarlett.cash(amount)), 'bad')
    else notify(player, T('You are arrested', 'Te han detenido'), 'bad') end
    for _, one in ipairs(Working(id)) do notify(one, T('%s has been arrested, with %d stars', 'Han detenido a %s, con %d estrellas', Scarlett.name(player), stars)) end
end)

local function search(player, other, id)
    notify(other, T('%s is searching you', '%s te está registrando', Scarlett.name(player)))
    return function()
        if not GetPlayerName(other) then return nil end
        local options = {}
        for _, it in ipairs(Scarlett.bag.all(other)) do
            options[#options + 1] = { label = it.label, value = it.many, note = T('Choosing it takes one away', 'Al elegirlo le quitas una unidad'), action = function()
                if not works(player, id) or not cuffed[other] or not isNear(player, other) or not Scarlett.bag.take(other, it.id, 1) then return end
                if not Scarlett.bag.give(player, it.id, 1) then notify(player, T('Your bag is full: it is lost', 'Tu mochila está llena: se pierde')) end
                notify(other, T('They take away: %s', 'Te quitan: %s', it.label), 'bad')
            end }
        end
        return { title = Scarlett.name(other), note = T('In their pocket: %s', 'Lleva encima: %s', Scarlett.cash((Scarlett.money.get(other)) or 0)), empty = T('The bag is empty', 'La mochila está vacía'), options = options }
    end
end

local does = {}
function does.police(player, id)
    return {
        { label = T('Handcuffs', 'Esposas'), menu = people(player, id, { title = T('Handcuffs', 'Esposas'), option = function(other)
            return { value = cuffed[other] and T('On', 'Puestas') or nil, action = function() cuff(other, not cuffed[other]) end }
        end }) },
        { label = T('Lead by the arm', 'Llevar del brazo'), note = T('Only somebody in handcuffs', 'Solo a alguien esposado'), menu = people(player, id, { title = T('Lead by the arm', 'Llevar del brazo'),
            empty = T('There is nobody in handcuffs near', 'No hay nadie esposado cerca'), fits = function(other) return cuffed[other] ~= nil end,
            option = function(other) return { value = LedBy(player, other) and T('Yes', 'Sí') or nil, action = function() Lead(player, other) end } end }) },
        { label = T('Search', 'Registrar'), note = T('Only somebody in handcuffs', 'Solo a alguien esposado'), menu = people(player, id, { title = T('Search', 'Registrar'),
            empty = T('There is nobody in handcuffs near', 'No hay nadie esposado cerca'), fits = function(other) return cuffed[other] ~= nil end,
            option = function(other) return { action = function() return search(player, other, id) end } end }) },
        { label = T('Fine', 'Multar'), menu = people(player, id, { title = T('Fine', 'Multar'), option = function(other)
            return { action = function()
                local options = {}
                local function again(act) return function(_, given) if works(player, id) and GetPlayerName(other) and isNear(player, other) then act(given) end return false end end
                for i, one in ipairs(Config.fines) do options[i] = { label = one.label, value = Scarlett.cash(one.amount), action = again(function() fine(player, other, id, one.label, one.amount) end) } end
                options[#options + 1] = { label = T('Another amount', 'Otra cantidad'), ask = { type = 'number', max = Config.most }, action = again(function(amount) fine(player, other, id, T('a fine', 'una multa'), amount) end) }
                return { title = Scarlett.name(other), options = options }
            end }
        end }) },
    }
end

function does.doctor(player, id)
    return { { label = T('Heal', 'Curar'), menu = people(player, id, { title = T('Heal', 'Curar'), me = true, option = function(other)
        return { action = function()
            if not RunServerCommand('heal ' .. license(other)) then return notify(player, T('It could not be done', 'No se ha podido hacer'), 'bad') end
            TriggerEvent('scarlett:healed', other)
            notify(other, T('%s has healed you', '%s te ha curado', Scarlett.name(player)), 'good')
            if other ~= player then notify(player, T('Healed: %s', 'Curado: %s', Scarlett.name(other)), 'good') end
        end }
    end }) } }
end

function does.mechanic(player, id)
    return { { label = T('Repair', 'Reparar'), note = T('The vehicle where they are sitting', 'El vehículo donde están sentados'), menu = people(player, id, {
        title = T('Repair', 'Reparar'), me = true, empty = T('There is nobody in a vehicle near', 'No hay nadie en un vehículo cerca'), fits = function(other) return GetVehiclePedIsIn(GetPlayerPed(other), false) ~= 0 end,
        option = function(other) return { action = function()
            if not RunServerCommand('fix ' .. license(other)) then return notify(player, T('It could not be done', 'No se ha podido hacer'), 'bad') end
            notify(player, T('Repaired', 'Reparado'), 'good')
            if other ~= player then notify(other, T('%s has repaired your vehicle', '%s ha reparado tu vehículo', Scarlett.name(player)), 'good') end
        end } end }) } }
end

-- The lines of the menu of who is working.
function WorkOf(player, crew, id)
    local options = does[crew.does] and does[crew.does](player, id) or {}
    if crew.bills then
        options[#options + 1] = { label = T('Ask for money', 'Cobrar'), menu = people(player, id, { title = T('Ask for money', 'Cobrar'), option = function(other)
            return { ask = { type = 'number', max = Config.most, note = T('How much. They decide whether they pay', 'Cuánto. Esa persona decide si paga') }, action = function(amount) bill(player, other, id, amount) end }
        end }) }
    end
    return options
end
