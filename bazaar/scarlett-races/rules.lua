-- Scarlett Races (Apache-2.0). Who is racing is looked at all the time, with the positions that the server already has: they move as fast as something
-- can, and in the vehicle with which they started. What the game of a player says is only when to look.
Rules = {}
local SLACK = 40.0   -- metres that somebody may move at once: a position comes late, and then several together
local DROVE = 1500   -- milliseconds that the server remembers that they were driving

local function at(spot) return vector3(spot[1], spot[2], spot[3]) end

-- From here on. What they moved before does not count.
function Rules.begin(player, racer, now)
    racer.seen = { at = Races.placeOf(player), when = now, room = SLACK }
    racer.drove, racer.lost = now, nil
end

-- This resource is going to put them there, and only there.
function Rules.send(player, racer, spot, ms)
    VimpAllowTeleport(player, ms)
    racer.goes = { at = at(spot), till = GetGameTimer() + ms }
end

-- False when they have moved as nothing can. Then racer.lost says it, until they are put somewhere else.
function Rules.look(player, racer, way, now)
    local here, seen, goes = Races.placeOf(player), racer.seen, racer.goes
    if goes and now > goes.till then goes, racer.goes = nil, nil end
    if goes and #(here - goes.at) <= way.over then
        racer.goes, racer.lost = nil, nil
        seen.at, seen.when, seen.room = here, now, SLACK
        return true
    end
    local step = #(here - seen.at)
    -- While nothing new comes the time goes on adding up, and the next position may be that far.
    if step < 0.05 then return not racer.lost end
    seen.room = math.min(SLACK, seen.room) + way.fastest * (now - seen.when) / 1000 - step
    seen.at, seen.when = here, now
    if seen.room < 0 then seen.room, racer.lost = 0.0, true end
    return not racer.lost
end

function Rules.drives(player, racer, now)
    if World.carOf(player) == racer.car then racer.drove = now end
    return now - racer.drove <= DROVE
end
