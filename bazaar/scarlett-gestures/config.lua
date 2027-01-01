-- Scarlett Gestures (Apache-2.0). Change what you want: when the resource is updated, your file stays.
Config = {
    -- The key of the menu. Each player can change it in the options of their game.
    key = 'F3',
    -- Walking ends the gesture.
    walking_ends = true,
    -- /e seat and /e rest: to sit in the benches and the chairs that the city has. The server also has "set scarlett_seats off".
    seats = true,
    -- Yours. With a scene of the game, by its name or its number, or with a clip of the game:
    --   { id = 'wait2', group = 'stand', en = 'Wait for the bus', es = 'Esperar al autobús', scene = 0xC6315488 },
    --   { id = 'text2', group = 'phone', en = 'Write a message', es = 'Escribir un mensaje', set = 'ambient@iteminteraction@cellphone@lh@portrait@hud', clip = 'texting_portrait', flags = 49 },
    more = {},
}
