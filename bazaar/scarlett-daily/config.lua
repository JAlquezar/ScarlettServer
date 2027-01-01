-- Scarlett Daily (Apache-2.0). Change what you want: when the resource is updated, your file stays.
-- It gives money, so it does not come turned on with the server: it works from when you install it.
Config = {
    -- How many each day, and the prize for doing all of them, besides the one of each one. They go to the bank.
    each_day = 3,
    all = 1000,
    -- kind: what is counted, always by the server. amount: how much of it. prize: in dollars.
    --   drive, walk   metres, in a vehicle or on foot      play     minutes playing, moving once in a while
    --   together      minutes with another player near     race     races of scarlett-races finished       podium   among the first three
    --   event         prizes won in scarlett-events        territory  territories taken                    eat      things eaten or drunk
    -- One whose resource is not on is never chosen. A text is written once, or once for each language.
    tasks = {
        { id = 'drive', kind = 'drive', amount = 10000, prize = 400, label = { en = 'Drive 10 kilometres', es = 'Conduce 10 kilómetros' } },
        { id = 'longdrive', kind = 'drive', amount = 25000, prize = 800, label = { en = 'Drive 25 kilometres', es = 'Conduce 25 kilómetros' } },
        { id = 'walk', kind = 'walk', amount = 2000, prize = 400, label = { en = 'Walk or run 2 kilometres', es = 'Anda o corre 2 kilómetros' } },
        { id = 'play', kind = 'play', amount = 45, prize = 500, label = { en = 'Play for 45 minutes', es = 'Juega 45 minutos' } },
        { id = 'together', kind = 'together', amount = 20, prize = 500, label = { en = 'Be with other players for 20 minutes', es = 'Pasa 20 minutos con otros jugadores' } },
        { id = 'race', kind = 'race', amount = 2, prize = 600, label = { en = 'Finish 2 races', es = 'Termina 2 carreras' } },
        { id = 'podium', kind = 'podium', amount = 1, prize = 700, label = { en = 'Be among the first three in a race', es = 'Queda entre los tres primeros de una carrera' } },
        { id = 'event', kind = 'event', amount = 1, prize = 600, label = { en = 'Win something in an event', es = 'Gana algo en un evento' } },
        { id = 'territory', kind = 'territory', amount = 1, prize = 700, label = { en = 'Take a territory with your gang', es = 'Toma un territorio con tu banda' } },
        { id = 'eat', kind = 'eat', amount = 4, prize = 300, label = { en = 'Eat or drink 4 things', es = 'Come o bebe 4 cosas' } },
    },
}
