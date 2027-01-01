-- Scarlett Races (Apache-2.0). By road, on the water and in the air. What is not the same in each one is here, for the server and for the game of each
-- player. config.lua stays when the resource is updated, so a file from before has none of this: then it is what is written here.
--
--   gap      metres between two points while a track is recorded
--   reach    how near to a point its centre has to be passed. In the three directions: a point in the air has its height
--   over     what the server gives on top of that, for the way of a position until here
--   near     how near to the start everybody has to be when it begins
--   fastest  metres per second. Nothing that races there does more
--   row      metres between one place of the start and the next one, and side, how far it is from the way. Without row nobody is moved
--   gate     the start is a point that is passed on the move, after the "go", and the time of each one begins there
Ways = {
    road = { gap = Config.gap, reach = Config.reach, over = 22.0, near = 40.0, fastest = 110.0, row = 4.5, side = 3.5 },
    water = { gap = 120.0, reach = 25.0, over = 25.0, near = 60.0, fastest = 110.0, row = 7.0, side = 7.0 },
    air = { gap = 300.0, reach = 50.0, over = 50.0, near = 1000.0, fastest = 250.0, gate = true },
}

for _, kind in ipairs({ 'water', 'air' }) do
    local mine = Config[kind]
    if mine == false then Ways[kind].off = true
    elseif type(mine) == 'table' then for key, value in pairs(mine) do Ways[kind][key] = value end end
end

-- What GetVehicleType says of each vehicle. The rest goes by road.
function Ways.of(vehicle)
    local kind = GetVehicleType(vehicle)
    return (kind == 'plane' or kind == 'heli') and 'air' or (kind == 'boat' or kind == 'submarine') and 'water' or 'road'
end

-- Races without a track, to the mark of somebody's map.
Sprint = { least = 300.0, most = 10000.0, near = 80.0, reach = 30.0, wait = 20, racers = 12, at_once = 4, lasts = 600, after = 60, rest = 30 }
if Config.sprint == false then Sprint.off = true elseif type(Config.sprint) == 'table' then for key, value in pairs(Config.sprint) do Sprint[key] = value end end

-- Who stands at the start of a track, where the owner puts them with /race host.
Hosts = { models = { 'cs_amb_race_organizer', 's_m_x_aa_genmechanic_00' }, scenario = '0xD5BA327D', near = 80.0 }
if Config.hosts == false then Hosts.off = true elseif type(Config.hosts) == 'table' then for key, value in pairs(Config.hosts) do Hosts[key] = value end end
