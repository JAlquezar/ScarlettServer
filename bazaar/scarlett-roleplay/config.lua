-- Scarlett Roleplay (Apache-2.0). To change it, write /base roleplay copy in the console: the copy is in your folder "resources", and is yours.
-- A text is written once, or once for each language: { en = '...', es = '...' }.
Config = {
    -- Every so many minutes who is working is paid, in the bank. help: what the others get. 0 for nothing.
    pay_every = 15,
    help = 40,
    -- When somebody pays a bill: which part is for who made it. The rest goes to the fund of the job.
    share = 0.5,
    -- The highest bill and the highest fine.
    most = 20000,
    -- Minutes until somebody who eats and drinks nothing has nothing left. At zero they lose health, and never die of it.
    food = 120,
    drink = 80,
    -- What each bite and each sip of the food of the game takes away, from 0 to 100.
    bite = 15,
    sip = 15,
    -- A hit that leaves somebody under this part of their health makes them bleed until a bandage or a doctor. They never die of it.
    bleeds_under = 0.4,
    -- Minutes that handcuffs last if nobody takes them off.
    cuffs = 10,
    -- When the police of the game arrests somebody: what they pay for each star, for the fund of the police. They come out in the street of the nearest of
    -- these police stations (east and north in the map), and for so many seconds the agents leave them alone. arrest_cuffs: minutes in handcuffs there
    -- for each star. Without stations they stay where they were.
    arrest_fine = 200,
    arrest_quiet = 30,
    arrest_cuffs = 0,
    stations = {
        vector2(-1257.5, -1409.7), vector2(-781.8, 784.1), vector2(1483.4, 404.6), vector2(1383.1, 2579.0),  -- Vice City and Vice Beach
        vector2(-2645.9, -3531.3), vector2(-4989.0, -3375.9), vector2(-3980.7, -2441.0),  -- Hamlet, Watson Bay and Mariana County
        vector2(-2776.7, -6232.9), vector2(-7040.5, 196.1), vector2(-6239.0, 3120.5),  -- Key Lento, Capri and Port Gellhorn
        vector2(-2844.4, 4271.4), vector2(-1457.5, 2861.4), vector2(144.2, 4109.0),  -- Ambrosia, Belville and Waning Sands
    },
    -- Where somebody hangs from who carries them, across the shoulders, and from who leads them by the arm: right, ahead and up in metres, and the turn in degrees.
    carry = { at = vector3(0.0, -0.05, 0.65), turn = vector3(0.0, 90.0, 0.0) },
    lead = { at = vector3(0.35, 0.35, 0.0), turn = vector3(0.0, 0.0, 0.0) },
    -- The police stops the cars of the street. reach: from how far with /pullover, in metres, and touch: by looking at them. near: from how far they tell
    -- the driver what to do. leave: from how far that one goes on alone. most: how many at once for each one.
    stops = { reach = 40.0, touch = 10.0, near = 12.0, leave = 120.0, most = 2 },
    -- To search the people of the street who are dead or gave up. cash: between these two, and chance: in how many of them, from 0 to 1. things: what
    -- may be in their pockets too. Each player finds at most this much cash, in so many searches, every so many minutes.
    bodies = { near = 2.5, seconds = 4, cash = { 5, 60 }, chance = 0.6, most = 250, times = 8, minutes = 20,
        things = { { thing = 'water', chance = 0.1 }, { thing = 'crisps', chance = 0.1 }, { thing = 'bandage', chance = 0.05 } } },
    -- Whether the police of the game leaves alone the players who are working as police.
    police_safe = true,

    -- open: anybody may take it with /job. The others are hired by a boss, or by the owner with /setjob.
    -- does: what they do to the people near. police, doctor and mechanic. bills: they may ask for money.
    -- radio: the channel that they have while they work. From 900 on, nobody gets in by writing /radio.
    -- The ranks go from the lowest to the highest. A boss hires, promotes, fires, and takes money from the fund.
    jobs = {
        police = { label = { en = 'Police', es = 'Policía' }, does = 'police', radio = 911, fund = 5000, ranks = {
            { label = { en = 'Cadet', es = 'Cadete' }, pay = 150 }, { label = { en = 'Officer', es = 'Agente' }, pay = 220 }, { label = { en = 'Sergeant', es = 'Sargento' }, pay = 300 },
            { label = { en = 'Chief', es = 'Jefe' }, pay = 400, boss = true },
        } },
        ambulance = { label = { en = 'Ambulance', es = 'Ambulancia' }, does = 'doctor', radio = 912, bills = true, fund = 5000, ranks = {
            { label = { en = 'Trainee', es = 'En prácticas' }, pay = 150 }, { label = { en = 'Paramedic', es = 'Paramédico' }, pay = 230 }, { label = { en = 'Doctor', es = 'Médico' }, pay = 310 },
            { label = { en = 'Director', es = 'Director' }, pay = 400, boss = true },
        } },
        mechanic = { label = { en = 'Mechanic', es = 'Mecánico' }, does = 'mechanic', bills = true, open = true, fund = 2000, ranks = {
            { label = { en = 'Apprentice', es = 'Aprendiz' }, pay = 100 }, { label = { en = 'Mechanic', es = 'Mecánico' }, pay = 170 }, { label = { en = 'Owner', es = 'Dueño' }, pay = 250, boss = true },
        } },
        taxi = { label = { en = 'Taxi', es = 'Taxi' }, bills = true, open = true, fund = 1000, ranks = {
            { label = { en = 'Driver', es = 'Conductor' }, pay = 110 }, { label = { en = 'Manager', es = 'Encargado' }, pay = 200, boss = true },
        } },
    },

    -- The owner puts the first boss with /setgang. Nobody pays them: their fund is what they put in it.
    gangs = {
        flamingos = { label = 'Flamingos', ranks = { { label = { en = 'New', es = 'Nuevo' } }, { label = { en = 'Member', es = 'Miembro' } }, { label = { en = 'Leader', es = 'Líder' }, boss = true } } },
        tide = { label = { en = 'Black Tide', es = 'Marea Negra' }, ranks = { { label = { en = 'New', es = 'Nuevo' } }, { label = { en = 'Member', es = 'Miembro' } }, { label = { en = 'Leader', es = 'Líder' }, boss = true } } },
    },

    fines = {
        { label = { en = 'Dangerous driving', es = 'Conducción peligrosa' }, amount = 250 }, { label = { en = 'Driving somebody else\'s vehicle', es = 'Conducir un vehículo ajeno' }, amount = 600 },
        { label = { en = 'Carrying a weapon', es = 'Llevar un arma' }, amount = 900 }, { label = { en = 'Attacking somebody', es = 'Agredir a alguien' }, amount = 1500 },
    },
}
