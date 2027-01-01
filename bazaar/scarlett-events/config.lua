-- Scarlett Events (Apache-2.0). Change what you want: when the resource is updated, your file stays.
-- Nothing starts until the owner puts a place, going there and writing /event add <name>.
Config = {
    -- Minutes from one to the next, and how many players there have to be.
    every = 30,
    people = 2,
    -- The metres of a place, if /event add does not say them.
    metres = 40,
    -- Be there: it is said "notice" minutes before, and it lasts "lasts" minutes. Whoever is there half of that time, and at the end, gets the prize.
    meeting = { notice = 3, lasts = 5, prize = 400 },
    -- Get there first: the prizes of the first ones. Only for who was farther than "from" metres when it was said. It ends after "lasts" minutes.
    first = { from = 300, lasts = 10, prizes = { 1000, 600, 300 } },
    -- A race of scarlett-races on one of its tracks. The prizes are the ones of its config.lua. notice: the minutes to get to the start.
    race = { notice = 3, laps = 2 },
    -- To have one of them no more, write false instead of its braces.
}
