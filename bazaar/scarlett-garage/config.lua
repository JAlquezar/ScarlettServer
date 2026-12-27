-- Scarlett Garage (Apache-2.0). Change what you want: when the resource is updated, your file stays.
Config = {
    -- 'auto' is the language of each player. Or 'en', or 'es', for everybody.
    language = 'auto',
    -- How many cars a player can keep.
    most = 10,
    -- What part of the price comes back when a car is sold.
    resale = 0.5,
    -- How far from the car it can still be kept or locked, in meters.
    reach = 15.0,
    -- What the shop sells. The model has to exist in the game.
    shop = {
        { model = 'bmx', name = 'Tuff BMX', price = 400 },
        { model = 'sanchez', name = 'Maibatsu Sanchez', price = 6000 },
        { model = 'sultan', name = 'Emperor Sultan', price = 12000 },
        { model = 'buffalo6', name = 'Bravado Buffalo', price = 16000 },
        { model = 'elegy', name = 'Annis Elegy', price = 22000 },
        { model = 'sandking_4dr', name = 'Vapid Sandking XL', price = 24000 },
        { model = 'dominator9', name = 'Vapid Dominator GT', price = 28000 },
        { model = 'gauntlet4', name = 'Bravado Gauntlet Hellfire', price = 38000 },
        { model = 'banshee', name = 'Bravado Banshee', price = 42000 },
        { model = 'comet', name = 'Pfister Comet', price = 45000 },
        { model = 'coquette4', name = 'Invetero Coquette D10', price = 65000 },
        { model = 'cheetah2', name = 'Grotti Cheetah Classic', price = 70000 },
        { model = 'infernus2', name = 'Pegassi Infernus Classic', price = 80000 },
    },
}
