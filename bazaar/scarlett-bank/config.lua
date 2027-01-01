-- Scarlett Bank (Apache-2.0). Change what you want: when the resource is updated, your file stays.
Config = {
    -- 'auto' is the language of each player. Or 'en', 'es' or 'pt', for everybody.
    language = 'auto',
    -- The least and the most that can be sent at once.
    least = 1, most = 1000000,
    -- True: the cash can be put in the bank from the phone. False: the players need another way, like a cash machine of another resource.
    deposit = true,
    -- At the cash machines of the game, and at the ones of /place atm, this page opens instead of what was there. False: as they were.
    machines = true,
    -- How many movements each player sees.
    movements = 40,
}
