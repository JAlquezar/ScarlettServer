// SPDX-License-Identifier: Apache-2.0
// Only on a client, and only for the resources of FiveM: what moves a body. An animation that this game has is played with ScarlettPlayClip.
// The ones of GTA V are not in this game: the best known ones become a scene of this game that looks like them, with its object in the hand.
// The other players see both. The numbers of the scenes come from the list of Kerosene (MIT, see NOTICE.md). The code is our own.
#pragma once

namespace scarlett
{
constexpr const char* kPreludeGestures = R"LUA(
local G = _G
if not G.ScarlettDialect or G.ScarlettDialect() ~= "fivem" or not G.TaskStartScenarioInPlaceHash or not G.ClearPedTasks then return end
local type, rawset, tonumber = type, rawset, tonumber
local start, clear, now, pressed, told = G.TaskStartScenarioInPlaceHash, G.ClearPedTasks, G.GetGameTimer, G.IsControlPressed, {}
local play, exists, playing, hands = G.ScarlettPlayClip, G.DoesAnimDictExist, G.IsEntityPlayingAnim, G.TaskHandsUp

-- "the scene of GTA V, or the beginning of dictionary/clip" and the scene of this game. "hands" is the order of this game to put them up.
local SCENES, CLIPS = [[
AA_COFFEE 68AA60CB|AA_SMOKE 53C5566F|BINOCULARS 9DFF1839|BUM_SLUMPED 25ABA0AF|BUM_STANDING 27800188|CAR_PARK_ATTENDANT 04D8A3AB|CHEERING 739EC644|CLIPBOARD D5BA327D|CONST_DRILL 4EDF0519
COP_IDLES 797321EB|DRINKING 68AA60CB|DRUG_DEALER 209CE39D|DRUG_DEALER_HARD 209CE39D|MOBILE_FILM_SHOCKING F7356024|GARDENER_LEAF_BLOWER 91CDDBB7|GARDENER_PLANT F585EC47|GUARD_PATROL AD5C9085
GUARD_STAND AD5C9085|GUARD_STAND_ARMY 8FB274F4|HAMMERING 9315BEAD|HANG_OUT_STREET 03F4C5C7|HIKER_STANDING 27800188|JANITOR D12777CE|JOG_STANDING 65591ABB|LEANING C5B2C76A|MAID_CLEAN 435A0DA1
MUSCLE_FREE_WEIGHTS F468EA13|PAPARAZZI 7A36875A|PARTYING 0B063999|PICNIC ADC6AB66|PUSH_UPS 281E9F1E|SEAT_LEDGE 8236B885|SEAT_LEDGE_EATING 8236B885|SEAT_STEPS C0364B35|SEAT_WALL 928D0B65
SEAT_WALL_EATING ADC6AB66|SEAT_WALL_TABLET 14B8208E|SECURITY_SHINE_TORCH 797321EB|SIT_UPS 30CF8238|SMOKING 53C5566F|SMOKING_POT E6A22895|STAND_FISHING 9BD450A8|STAND_IMPATIENT 27800188
STAND_IMPATIENT_UPRIGHT 27800188|STAND_MOBILE 924F0761|STAND_MOBILE_UPRIGHT 924F0761|STUPOR 25ABA0AF|SUNBATHE E2BCA31D|SUNBATHE_BACK B8843E57|TOURIST_MAP E7FE060B|TOURIST_MOBILE F7356024
VEHICLE_MECHANIC 2CD80E44|WELDING E4166A86|WINDOW_SHOP_BROWSE 7D7D1A98|YOGA EF7C9ECA|CROSS_ROAD_WAIT 27800188|MEDIC_KNEEL 0A7E6674|MEDIC_TEND_TO_DEAD 0A7E6674|MEDIC_TIME_OF_DEATH 34609DAC
POLICE_CROWD_CONTROL 797321EB|POLICE_INVESTIGATE A1784D18|ATM FED8352F|BUM_BIN A1784D18|BUM_SHOPPING_CART E713B2CA|MUSCLE_CHIN_UPS 65591ABB|PARKING_METER A1784D18|SEAT_ARMCHAIR 3168E410
SEAT_BAR 3168E410|SEAT_BENCH D764A948|SEAT_BENCH_DRINK D764A948|SEAT_BENCH_FOOD D764A948|SEAT_BUS_STOP_WAIT D764A948|SEAT_CHAIR 3168E410|SEAT_CHAIR_MP_PLAYER 3168E410|SEAT_CHAIR_UPRIGHT 3168E410
SEAT_CHAIR_FOOD 42621340|SEAT_COMPUTER CA2CBE6E|SEAT_DECKCHAIR 3168E410|SEAT_STRIP_WATCH 3168E410]], [[
missminuteman_1ig_2/handsup hands|random@mugging3/handsup hands|random@arrests/idle_2_hands_up hands|random@arrests@busted/ hands|random@getawaydriver/ hands|mp_arresting/a_arrest hands
mp_player_intdrink/ 68AA60CB|amb@world_human_drinking@ 68AA60CB|amb@code_human_wander_drinking@ 68AA60CB|mp_player_inteat@ A399EA23|amb@code_human_wander_eating_donut@ A399EA23
amb@world_human_aa_coffee@ 68AA60CB|amb@world_human_aa_smoke@ 53C5566F|amb@world_human_smoking_pot@ E6A22895|amb@world_human_smoking@ 53C5566F|amb@incar@male@smoking@ 53C5566F
cellphone@/cellphone_photo F7356024|cellphone@self 966B6182|cellphone@ 924F0761|amb@world_human_stand_mobile 924F0761|amb@code_human_wander_texting 924F0761|amb@world_human_mobile_film_shocking@ F7356024
amb@world_human_tourist_map@ E7FE060B|amb@world_human_binoculars@ 9DFF1839|amb@world_human_paparazzi@ 7A36875A|amb@code_human_in_bus_passenger_idles@female@tablet 671519D0|amb@world_human_seat_wall_tablet@ 671519D0
amb@world_human_clipboard@ D5BA327D|missfam4/base D5BA327D|missheistdockssetup1clipboard@ D5BA327D|missheistdockssetup1ig_10@ D5BA327D|amb@medic@standing@timeofdeath@ 34609DAC|veh@busted_std 34609DAC
amb@medic@standing@ 0A7E6674|mini@cpr@ 0A7E6674|missheistfbi3b_ig8_2/ 0A7E6674|amb@world_human_bum_wash@ 0A7E6674|amb@code_human_police_investigate@ A1784D18|amb@prop_human_bum_bin@ A1784D18
amb@prop_human_parking_meter@ A1784D18|amb@prop_human_atm@ FED8352F|mini@repair/ 87E0781F|mini@triathlon/ 65591ABB|amb@world_human_vehicle_mechanic@ 2CD80E44|amb@world_human_welding@ E4166A86
amb@world_human_hammering@ 9315BEAD|amb@world_human_const_drill@ 4EDF0519|anim@heists@fleeca_bank@drilling/ 4EDF0519|amb@world_human_gardener_leaf_blower@ 91CDDBB7|amb@world_human_gardener_plant@ F585EC47
amb@world_human_janitor@ D12777CE|amb@world_human_maid_clean@ 435A0DA1|timetable@floyd@clean_kitchen@ BAE80858|amb@world_human_stand_fishing@ 9BD450A8|amb@world_human_car_park_attendant@ 04D8A3AB
amb@world_human_hang_out_street@ 03F4C5C7|amb@world_human_cop_idles@ 797321EB|amb@world_human_guard_patrol@ AD5C9085|amb@world_human_stand_guard@ AD5C9085|amb@world_human_stand_impatient@ 27800188
amb@world_human_leaning@ C5B2C76A|amb@world_human_cheering@ 739EC644|amb@world_human_partying@ 0B063999|amb@world_human_push_ups@ 281E9F1E|amb@world_human_sit_ups@ 30CF8238|amb@world_human_yoga@ EF7C9ECA
amb@world_human_muscle_free_weights@ F468EA13|amb@prop_human_muscle_chin_ups@ 65591ABB|amb@world_human_jog_standing@ 65591ABB|amb@world_human_sunbathe@male@back@ B8843E57|amb@world_human_sunbathe@female@back@ B8843E57
amb@world_human_sunbathe@ E2BCA31D|amb@world_human_bum_slumped@ 25ABA0AF|amb@world_human_stupor@ 25ABA0AF|amb@world_human_picnic@ ADC6AB66|amb@world_human_seat_steps@ C0364B35|amb@world_human_seat_wall 928D0B65
amb@prop_human_seat_computer@ CA2CBE6E|amb@prop_human_seat_bench@ D764A948|amb@prop_human_seat_ 3168E410|timetable@ron@ig_5_p3/ 3168E410|timetable@ron@ig_3_couch/ DCB81ADD|anim@heists@prison_heiststation@ 478E9675
mp_prison_break/hack 478E9675|anim@heists@ornate_bank@hack/ 478E9675|anim@gangops@morgue@table@/ C244946D|dead/ C244946D|missarmenian2/ 25ABA0AF|mini@cpr@char_b 25ABA0AF|combat@damage@rb_writhe/ F96C7EA6
timetable@tracy@sleep@/ C244946D|missfbi3_sniping/dance 2D4B22B4|special_ped@mountain_dancer@ 7801796B|anim@amb@nightclub 2D4B22B4|anim@amb@casino@mini@dance@ 2D4B22B4|mini@strip_club@private_dance@ 1A2F6C3C
amb@world_human_prostitute@ C5B2C76A|misscarstealfinalecar_5_ig_3/crouchloop 0A7E6674|oddjobs@hunter/ 0A7E6674|pickup_object/ A1784D18]]

local function pairsOf(text, each)
    for from, to in text:gmatch("([^|%s]+) ([^|%s]+)") do each(from, to == "hands" and to or tonumber(to, 16)) end
end
local scenes, clips, found, count
local function sceneOf(name)
    if type(name) ~= "string" then return name end
    if not scenes then scenes = {} pairsOf(SCENES, function(from, to) scenes[from] = to end) end
    local short = name:upper():gsub("^WORLD_HUMAN_", ""):gsub("^CODE_HUMAN_", ""):gsub("^PROP_HUMAN_", "")
    return scenes[short] or name
end
local function clipOf(key)
    if not clips then clips, found, count = {}, {}, 0 pairsOf(CLIPS, function(from, to) clips[#clips + 1] = { from, to } end) end
    local known = found[key]
    if known ~= nil then return known end
    local best, long = false, 0
    for i = 1, #clips do
        local from = clips[i][1]
        if #from > long and key:sub(1, #from) == from then best, long = clips[i][2], #from end
    end
    if count < 512 then count = count + 1 found[key] = best end
    return best
end

-- What each body is doing, as the script believes: many look at it in each frame, and ask for it again when the answer is no.
local doing = {}
local function keyOf(dict, name) return (tostring(dict) .. "/" .. tostring(name)):lower() end
local function finish(ped, mine)
    local was = doing[ped]
    if not was or mine and was ~= mine then return end
    doing[ped] = nil
    if was.shown then was.shown = false clear(ped, false) end
end
local function isDoing(ped, key)
    local was = doing[ped]
    if was and was.till <= now() then finish(ped, was) was = nil end
    return was ~= nil and (key == nil or was.key == key)
end
local function walks() return pressed and (pressed(0, 32) or pressed(0, 33) or pressed(0, 34) or pressed(0, 35)) end

local function gesture(ped, dict, name, ms, flags)
    ms, flags = math.tointeger(tonumber(ms) or -1) or math.floor(ms), math.tointeger(tonumber(flags) or 0) or 0
    if exists and play and exists(dict) then
        doing[ped] = nil
        return play(ped, dict, name, { ms = ms, flags = flags })
    end
    local key = keyOf(dict, name)
    if isDoing(ped, key) then return end
    local scene, loops = clipOf(key), flags & 3 ~= 0
    local mine = { key = key, till = ms > 0 and now() + ms or loops and math.huge or now() + 3000 }
    local was = doing[ped]
    doing[ped] = mine
    if not scene then
        if was and was.shown then clear(ped, false) end
        if not told[key] and #told < 32 then told[key], told[#told + 1] = true, key print("the animation '" .. key .. "' of GTA V is not in this game, and nothing looks like it: it is not seen") end
        return
    end
    local me = ped == PlayerPedId()
    -- With those flags the legs are free: somebody who is walking goes on walking.
    if me and flags & 48 ~= 0 and walks() then return end
    if scene == "hands" then if not hands then return end hands(ped, ms > 0 and ms or -1) else start(ped, scene, -1, true) end
    mine.shown = true
    CreateThread(function()
        while doing[ped] == mine and mine.till > now() do
            if me and flags & 48 ~= 0 and mine.shown and walks() then mine.shown = false clear(ped, false) end
            Wait(mine.shown and me and 0 or 250)
        end
        finish(ped, mine)
    end)
end

rawset(G, "TaskPlayAnim", function(ped, dict, name, _, _, ms, flags) return gesture(ped, dict, name, ms, flags) end)
-- With a place and a turn in the middle, in six numbers or in two vectors.
rawset(G, "TaskPlayAnimAdvanced", function(ped, dict, name, at, turn, ...)
    local rest = { ... }
    local skip = type(at) == "number" and 4 or 0
    return gesture(ped, dict, name, rest[skip + 3], rest[skip + 4])
end)
rawset(G, "IsEntityPlayingAnim", function(entity, dict, name, kind)
    if exists and playing and exists(dict) then return playing(entity, dict, name, kind or 3) end
    return isDoing(entity, keyOf(dict, name))
end)
local stop = G.StopAnimTask
rawset(G, "StopAnimTask", function(ped, dict, name, out)
    if isDoing(ped, keyOf(dict, name)) then return finish(ped) end
    if stop and exists and exists(dict) then return stop(ped, dict, name, out) end
end)
for _, name in ipairs({ "ClearPedTasks", "ClearPedTasksImmediately" }) do
    local was = G[name]
    if was then rawset(G, name, function(ped, ...) doing[ped] = nil return was(ped, ...) end) end
end
local second = G.ClearPedSecondaryTask
if second then rawset(G, "ClearPedSecondaryTask", function(ped, ...) finish(ped) return second(ped, ...) end) end

rawset(G, "TaskStartScenarioInPlace", function(ped, name, _, begins) doing[ped] = nil return start(ped, sceneOf(name), -1, begins and true or false) end)
local at = G.TaskStartScenarioAtPosition
if at then rawset(G, "TaskStartScenarioAtPosition", function(ped, name, ...) doing[ped] = nil return at(ped, sceneOf(name), ...) end) end
local using = G.IsPedUsingScenarioHash
if using then rawset(G, "IsPedUsingScenario", function(ped, name) return using(ped, sceneOf(name)) end) end
)LUA";
} // namespace scarlett
