-- Scarlett Roleplay (Apache-2.0). What a boss does: hire, promote, fire, and the fund. A boss only decides about the ranks under their own.
local T, notify = Scarlett.text, Scarlett.notify

local function rankName(crew, rank) return crew.ranks[rank] and crew.ranks[rank].label or '?' end
function TellRank(owner, crew, rank)
    local player = Playing(owner)
    if player then notify(player, T('%s: you are now %s', '%s: ahora eres %s', crew.label, rankName(crew, rank)), 'good') end
end

local function one(player, kind, id, owner)
    -- Both may have changed since it was drawn.
    local function mayDecide()
        local crew, rank, theirs = CrewOf(owner, kind)
        local _, mine = MyCrew(player, kind)
        if crew and theirs == id and IsBoss(player, kind, id) and rank < mine then return crew, rank, mine end
        notify(player, T('You may not decide that', 'No puedes decidir eso'), 'bad')
    end
    return function()
        local crew, rank, theirs = CrewOf(owner, kind)
        if not crew or theirs ~= id then return nil end
        local _, mine = MyCrew(player, kind)
        return { title = File(owner).name or '?', note = rankName(crew, rank), options = {
            { label = T('Raise', 'Ascender'), value = rank + 1 < (mine or 0) and rankName(crew, rank + 1) or nil, off = rank + 1 >= (mine or 0), action = function()
                local now, at, top = mayDecide()
                if now and at + 1 < top then SetCrew(owner, kind, id, at + 1) TellRank(owner, now, at + 1) end
            end },
            { label = T('Lower', 'Bajar de grado'), off = rank <= 1, action = function()
                local now, at = mayDecide()
                if now and at > 1 then SetCrew(owner, kind, id, at - 1) TellRank(owner, now, at - 1) end
            end },
            { label = T('Throw out', 'Echar'), danger = true, action = function()
                local now = mayDecide()
                if not now then return end
                local other = Playing(owner)
                SetCrew(owner, kind, nil)
                if other then notify(other, T('You are no longer in %s', 'Ya no estás en %s', now.label), 'bad') end
            end },
        } }
    end
end

local function hire(player, kind, id)
    return function()
        local options, crew = {}, Crews[kind][id]
        for _, near in ipairs(Scarlett.near(player, 5.0)) do
            local _, _, theirs = MyCrew(near.player, kind)
            if theirs ~= id then options[#options + 1] = { label = near.name, action = function()
                if not IsBoss(player, kind, id) then return false end
                local answered = MayAsk(player, near.player)
                if not answered then return end
                notify(player, T('Asked', 'Pedido'))
                Scarlett.menu(near.player, { title = crew.label, note = T('%s wants you with them', '%s quiere que entres', Scarlett.name(player)), options = {
                    { label = T('Accept', 'Aceptar'), action = function()
                        -- The one who asked may have gone, or be nobody there now.
                        answered(true)
                        if not GetPlayerName(player) or not IsBoss(player, kind, id) then return false end
                        local owner = Owner(near.player)
                        if owner then SetCrew(owner, kind, id, 1, Scarlett.name(near.player)) TellRank(owner, crew, 1) notify(player, T('%s is in', '%s entra', near.name), 'good') end
                        return false
                    end },
                    { label = T('No', 'No'), action = function() if GetPlayerName(player) then notify(player, T('%s says no', '%s dice que no', near.name), 'bad') end return false end },
                } })
            end } end
        end
        return { title = T('Who is near', 'Quién está cerca'), empty = T('There is nobody near', 'No hay nadie cerca'), options = options }
    end
end

local function staff(player, kind, id)
    return function()
        if not IsBoss(player, kind, id) then return nil end
        local crew, list = Crews[kind][id], {}
        for owner in pairs(Staff(kind, id)) do
            local _, rank, theirs = CrewOf(owner, kind)
            if theirs == id then list[#list + 1] = { owner = owner, rank = rank, name = File(owner).name or '?', here = Playing(owner) ~= nil } end
        end
        table.sort(list, function(a, b) if a.rank ~= b.rank then return a.rank > b.rank end return a.name < b.name end)
        local options = { { label = T('Bring somebody in', 'Meter a alguien'), menu = hire(player, kind, id) } }
        for _, it in ipairs(list) do
            options[#options + 1] = { label = it.name, value = rankName(crew, it.rank), note = not it.here and T('Not here now', 'No está ahora') or nil, menu = it.owner ~= Owner(player) and one(player, kind, id, it.owner) or nil }
        end
        return { title = T('The people', 'La gente'), options = options }
    end
end

local function fund(player, kind, id)
    return function()
        local _, _, mine = MyCrew(player, kind)
        if mine ~= id then return nil end
        local cash, bank = Scarlett.money.get(player)
        local have, inside = (cash or 0) + (bank or 0), Fund(kind, id)
        return { title = T('The fund', 'El fondo'), note = T('There is %s', 'Hay %s', Scarlett.cash(inside)), options = {
            { label = T('Put in', 'Poner'), off = have < 1, ask = { type = 'number', max = math.max(1, have) }, action = function(_, amount)
                local _, _, now = MyCrew(player, kind)
                if now == id and Scarlett.money.take(player, amount, ('fund: %s'):format(id)) then MoveFund(kind, id, amount) end
            end },
            IsBoss(player, kind, id) and { label = T('Take out', 'Sacar'), off = inside < 1, ask = { type = 'number', max = math.max(1, inside) }, action = function(_, amount)
                if not IsBoss(player, kind, id) or not MoveFund(kind, id, -amount) then return end
                if not Scarlett.money.give(player, amount, ('fund: %s'):format(id)) then MoveFund(kind, id, amount) end
            end },
        } }
    end
end

-- What is the same in a job and in a gang.
function CrewLines(player, kind, id)
    local boss = IsBoss(player, kind, id)
    return {
        boss and { label = T('The people', 'La gente'), menu = staff(player, kind, id) },
        (boss or kind == 'gang') and { label = T('The fund', 'El fondo'), value = Scarlett.cash(Fund(kind, id)), menu = fund(player, kind, id) },
        { label = kind == 'job' and T('Leave the job', 'Dejar el trabajo') or T('Leave the gang', 'Dejar la banda'), danger = true, action = function()
            local owner = Owner(player)
            local _, _, now = MyCrew(player, kind)
            if owner and now == id then SetCrew(owner, kind, nil) end
        end },
    }
end
