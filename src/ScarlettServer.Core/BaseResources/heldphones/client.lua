-- Phones (Apache-2.0). The phone that a player has in the hand, in the hand of that player in the games of the others.
local KEY, MODEL = 'scarlettPhone', 0x27FF07A669B198F4
local HELD = { [0] = true, [4] = true, [9] = true, [13] = true }  -- taken out, in a call, looked at, and its camera. The others put it away
local EVERY, CHECK, MOST, NEAR, TRIES = 250, 1000, 8, 40.0, 5     -- two times in milliseconds, phones at once, metres, and in a row
local copies, loading = {}, false                                 -- by player: { ped, state, at, tries, gone }

-- On foot and alive: in a vehicle nobody has seen how it looks.
local function able(ped) return not IsPedInAnyVehicle(ped, false) and not IsEntityDead(ped) end

local function held(state)
    state = math.type(state) and math.tointeger(state)
    return state and HELD[state] and state or nil
end

local function mine()
    local ped = PlayerPedId()
    return able(ped) and held(GetMobilePhoneStateForPed(ped)) or nil
end

local function away(player)
    local copy = copies[player]
    copies[player] = nil
    if copy and copy.state and DoesEntityExist(copy.ped) then DestroyMobilePhoneForPed(copy.ped, false, false) end
end

-- Brings the phone of one of them to what its player says.
local function follow(player, ped, want, now)
    local copy = copies[player]
    if copy and copy.ped ~= ped then away(player) copy = nil end  -- another body, that has none
    if not copy then copy = { ped = ped, at = 0, tries = 0 } copies[player] = copy end
    -- The game may end it by itself, for instance to walk. It is put again each time later, and in the end it is left.
    if copy.state and now - copy.at >= CHECK << copy.tries then
        if GetMobilePhoneStateForPed(ped) == -1 then copy.state, copy.tries = nil, copy.tries + 1 else copy.at, copy.tries = now, 0 end
    end
    if copy.state == want or (copy.tries >= TRIES and copy.gone == want) then return end
    if not copy.state then
        CreateMobilePhoneForPed(ped, want, 0.0, false, MODEL, false)
    else
        SetMobilePhoneStateForPed(ped, want)
    end
    if copy.gone ~= want then copy.tries = 0 end
    copy.state, copy.gone, copy.at = want, want, now
end

local function others()
    local me, here, now, near = PlayerId(), GetEntityCoords(PlayerPedId()), GetGameTimer(), {}
    for _, player in ipairs(GetActivePlayers()) do
        local want = player ~= me and held(Player(player).state[KEY])
        local ped = want and GetPlayerPed(player) or 0
        if ped ~= 0 and able(ped) then
            local far = #(GetEntityCoords(ped) - here)
            if far < NEAR then near[#near + 1] = { player = player, ped = ped, want = want, far = far } end
        end
    end
    table.sort(near, function(a, b) return a.far < b.far end)
    local keep = {}
    for i = 1, math.min(#near, MOST) do keep[near[i].player] = near[i] end
    for player in pairs(copies) do if not keep[player] then away(player) end end
    if not next(keep) then
        if loading then SetModelAsNoLongerNeeded(MODEL) loading = false end
        return
    end
    if not loading then RequestModel(MODEL) loading = true end
    if not HasModelLoaded(MODEL) then return end
    for player, one in pairs(keep) do follow(player, one.ped, one.want, now) end
end

CreateThread(function()
    local told
    while true do
        local now = mine()
        if now ~= told then told = now LocalPlayer.state:set(KEY, now, true) end
        others()
        Wait(EVERY)
    end
end)

AddEventHandler('onClientResourceStop', function(name)
    if name ~= GetCurrentResourceName() then return end
    for player in pairs(copies) do away(player) end
    if loading then SetModelAsNoLongerNeeded(MODEL) end
    LocalPlayer.state:set(KEY, nil, true)
end)
