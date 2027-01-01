-- Scarlett Races (Apache-2.0). Change what you want: when the resource is updated, your file stays.
Config = {
    -- 'auto' is the language of each player. Or 'en', 'es' or 'pt', for everybody.
    language = 'auto',
    -- Meters between two points while a track is recorded, and how many it has.
    gap = 90.0, fewest = 4, most = 80,
    -- How close to a point its center has to be passed, in meters.
    reach = 18.0,
    -- Seconds to join before a race starts, and the most laps.
    wait = 30, laps = 10,
    -- How many races at the same time, and how many in each one.
    most_races = 8, most_racers = 16,
    -- True: the cars are put in their places before the start, one behind the other, at both sides of the way. Only on tracks recorded since 2.0.
    grid = true,
    -- True: each race has a world of its own while it runs, without traffic or people, and nobody else is there.
    world = true,
    -- The cars of a race pass through each other. True: always. A number: those seconds after the start. False: they hit each other.
    ghosts = true,
    -- The key that puts you back at the last point, as /race back does. Each player can change it. False: no key.
    back_key = 'F4',
    -- When the first one arrives, the rest have these seconds. A race never lasts more than an hour.
    after = 120,
    -- Money for the first three, or 0. It is new money, so be careful with what you put.
    prizes = { 0, 0, 0 },
    -- True: anybody records tracks. False: the admins, and who has permission (add_ace group.mod command.racetracks allow).
    anybody_records = false,
    -- The icon in the phone (scarlett-phone). The orders of the chat work the same without it.
    phone = true,
}
