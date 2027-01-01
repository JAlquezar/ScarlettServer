-- Scarlett City (Apache-2.0). The shops. Where they are is decided by the owner with /place; what they sell, in config.lua.
local T, notify = Scarlett.text, Scarlett.notify

local function license(player) return (GetPlayerIdentifierByType(player, 'license'):gsub('^license:', '')) end

-- What is paid and cannot be given goes back.
local function buy(player, price, why, give)
    if not Scarlett.money.take(player, price, 'city: ' .. why) then return notify(player, T('It costs %s, and you do not have it', 'Cuesta %s, y no los tienes', Scarlett.cash(price)), 'bad') end
    if give() then return true end
    Scarlett.money.give(player, price, 'city: ' .. why .. ' back')
    notify(player, T('It could not be given to you. You have your money back', 'No se te ha podido dar. Tienes tu dinero de vuelta'), 'bad')
end

-- ---------------------------------------------------------------- what is used

for id, thing in pairs(Config.things) do
    Scarlett.item(id, { label = thing.label, note = thing.note, most = thing.most, use = function(player)
        if thing.health and thing.health >= 1 then
            if not RunServerCommand('heal ' .. license(player)) then  -- they keep it
                Scarlett.bag.give(player, id, 1)
                return notify(player, T('It does not work now', 'Ahora no funciona'), 'bad')
            end
        elseif thing.health then TriggerClientEvent('scarlett-city:health', player, thing.health) end
        -- scarlett-roleplay hears it: hunger, thirst and wounds are its business.
        TriggerEvent('scarlett:consumed', player, { id = id, food = thing.food or 0, drink = thing.drink or 0, stops = thing.stops == true })
        notify(player, thing.label, 'good')
    end })
end

-- ---------------------------------------------------------------- the shops

local function shop(id, about)
    return function(player)
        return function()
            local options = {}
            for _, one in ipairs(about.sells) do
                local thing = one.thing and Config.things[one.thing]
                local label = one.label or thing and thing.label
                if label and (thing or one.give) then
                    options[#options + 1] = { label = label, note = thing and thing.note, value = Scarlett.cash(one.price), action = function()
                        if thing then
                            if Scarlett.bag.count(player, one.thing) >= (thing.most or 10) then return notify(player, T('No more of these fit in your bag', 'No te caben más en la mochila'), 'bad') end
                            if buy(player, one.price, one.thing, function() return Scarlett.bag.give(player, one.thing, 1) end) then notify(player, T('%s, in your bag', '%s, en tu mochila', label), 'good') end
                        elseif buy(player, one.price, one.give, function() return RunServerCommand(('give %s %s %d'):format(license(player), one.give, one.many or 1)) end) then
                            notify(player, T('Bought: %s', 'Comprado: %s', label), 'good')
                        end
                    end }
                end
            end
            local cash, bank = Scarlett.money.get(player)
            return { title = about.label, note = T('You have %s, and %s in the bank', 'Llevas %s, y %s en el banco', Scarlett.cash(cash or 0), Scarlett.cash(bank or 0)), options = options }
        end
    end
end
for id, about in pairs(Config.shops or {}) do Scarlett.place(id, { label = about.label, colour = about.colour, icon = about.icon, use = shop(id, about) }) end

-- ---------------------------------------------------------------- the cash machine

if Config.atm then
    Scarlett.place('atm', { label = Config.atm.label, colour = Config.atm.colour, icon = Config.atm.icon, use = function(player)
        local function moves(what, done, no)
            return function(_, amount)
                if exports.scarlett[what](exports.scarlett, player, amount, 'cash machine') then return notify(player, T(done.en, done.es, Scarlett.cash(amount)), 'good') end
                notify(player, no, 'bad')
            end
        end
        -- The page of scarlett-bank, and without it a menu.
        if GetResourceState('scarlett-bank') == 'started' then
            local fine, opened = pcall(function() return exports['scarlett-bank']:OpenMachine(player) end)
            if fine and opened then return end
        end
        return function()
            local cash, bank = Scarlett.money.get(player)
            cash, bank = cash or 0, bank or 0
            return { title = Config.atm.label, note = T('You have %s, and %s in the bank', 'Llevas %s, y %s en el banco', Scarlett.cash(cash), Scarlett.cash(bank)), options = {
                { label = T('Take out', 'Sacar'), off = bank < 1, ask = { type = 'number', max = math.max(1, bank) }, action = moves('WithdrawMoney', { en = 'You take out %s', es = 'Sacas %s' }, T('There is not that much in the bank', 'No hay tanto en el banco')) },
                { label = T('Put in', 'Ingresar'), off = cash < 1, ask = { type = 'number', max = math.max(1, cash) }, action = moves('DepositMoney', { en = 'You put in %s', es = 'Ingresas %s' }, T('You do not have that much', 'No llevas tanto')) },
            } }
        end
    end })
end

-- ---------------------------------------------------------------- cars: the page of scarlett-garage

for kind, view in pairs({ dealer = 'shop', garage = 'cars' }) do
    if Config[kind] then
        Scarlett.place(kind, { label = Config[kind].label, colour = Config[kind].colour, icon = Config[kind].icon, reach = 5.0, use = function(player)
            if GetResourceState('scarlett-garage') ~= 'started' then return notify(player, T('It is closed: scarlett-garage is off', 'Está cerrado: scarlett-garage está apagado'), 'bad') end
            if not pcall(function() exports['scarlett-garage']:Open(player, view) end) then notify(player, T('Your scarlett-garage is an old one: update it', 'Tu scarlett-garage es antiguo: actualízalo'), 'bad') end
        end })
    end
end

-- ---------------------------------------------------------------- clothes. The server keeps which ones are theirs, and their game puts them on

local pieces = {}  -- number -> { label, price, kind }
for _, kind in ipairs(Clothes or {}) do for _, piece in ipairs(kind.pieces) do pieces[piece[1]] = { label = piece[3], price = kind.price, kind = kind } end end
local MOST = 60
local trying = {}  -- player -> { piece, price }: what they have just bought, while their game can still say that it does not fit them

local function mine(player) local all = Scarlett.data.get(player, 'city:clothes') return type(all) == 'table' and all or {} end
local function has(all, piece) for i, one in ipairs(all) do if one == piece then return i end end end

local function wear(player, piece)
    local all = mine(player)
    if has(all, piece) then return TriggerClientEvent('scarlett-city:wear', player, piece) end
    local about = pieces[piece]
    if trying[player] or not about then return end
    if #all >= MOST then return notify(player, T('Your wardrobe is full: throw something away with /clothes', 'Tu armario está lleno: tira algo con /clothes'), 'bad') end
    -- It is theirs from now on: they may leave, or this may stop, before their game answers.
    if not buy(player, about.price, 'clothes', function() all[#all + 1] = piece return Scarlett.data.set(player, 'city:clothes', all) end) then return end
    trying[player] = { piece = piece, price = about.price }
    TriggerClientEvent('scarlett-city:wear', player, piece)
    local now = trying[player]
    SetTimeout(8000, function() if trying[player] == now then trying[player] = nil end end)
end

RegisterNetEvent('scarlett-city:worn', function(piece, fine)
    local player = tonumber(source)
    local now = trying[player]
    if not now or now.piece ~= piece then return end
    trying[player] = nil
    if fine ~= true then
        local all = mine(player)
        local at = has(all, piece)
        if not at then return end  -- they have thrown it away
        table.remove(all, at)
        Scarlett.data.set(player, 'city:clothes', all)
        Scarlett.money.give(player, now.price, 'city: clothes back')
        return notify(player, T('That does not fit you now. You have your money back', 'Eso no te queda ahora. Tienes tu dinero de vuelta'), 'bad')
    end
    notify(player, T('%s, yours for ever: /clothes', '%s, tuyo para siempre: /clothes', pieces[piece].label), 'good')
end)
AddEventHandler('playerDropped', function() trying[tonumber(source)] = nil end)

local function rack(player, kind, whose)
    return function()
        local options, all = {}, mine(player)
        for _, piece in ipairs(kind.pieces) do
            if piece[2] == whose then
                options[#options + 1] = { label = piece[3], value = has(all, piece[1]) and T('Yours', 'Tuyo') or Scarlett.cash(kind.price), action = function() wear(player, piece[1]) end }
            end
        end
        return { title = kind.label, options = options }
    end
end

if Config.clothes and Clothes then
    Scarlett.place('clothes', { label = Config.clothes.label, colour = Config.clothes.colour, icon = Config.clothes.icon, use = function(player)
        local options = {}
        for whose, label in ipairs({ T('For him', 'Para él'), T('For her', 'Para ella') }) do
            options[whose] = { label = label, menu = function()
                local kinds = {}
                for i, kind in ipairs(Clothes) do kinds[i] = { label = kind.label, value = Scarlett.cash(kind.price), menu = rack(player, kind, whose) } end
                return { title = label, options = kinds }
            end }
        end
        return { title = Config.clothes.label, note = T('What you buy is put on at once, and stays yours', 'Lo que compras te lo pones al momento, y se queda contigo'), options = options }
    end })

    Scarlett.command('clothes', { help = T('The clothes that you have bought', 'La ropa que has comprado') }, function(player)
        Scarlett.menu(player, function()
            local options = {}
            for i, piece in ipairs(mine(player)) do
                local about = pieces[piece]
                if about then
                    options[#options + 1] = { label = about.label, value = about.kind.label, menu = function()
                        return has(mine(player), piece) and { title = about.label, options = {
                            { label = T('Put it on', 'Ponérselo'), action = function() wear(player, piece) return false end },
                            { label = T('Throw it away', 'Tirarlo'), danger = true, action = function()
                                local all = mine(player)
                                local at = has(all, piece)
                                if at then table.remove(all, at) Scarlett.data.set(player, 'city:clothes', all) end
                            end },
                        } } or nil
                    end }
                end
            end
            return { title = T('Your clothes', 'Tu ropa'), empty = T('You have bought none yet', 'Todavía no has comprado nada'), options = options }
        end)
    end)
end
