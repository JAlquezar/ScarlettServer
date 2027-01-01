-- Scarlett Garage (Apache-2.0). Change what you want: when the resource is updated, your file stays.
Config = {
    -- 'auto' is the language of each player. Or 'en', 'es' or 'pt', for everybody.
    language = 'auto',
    -- How many cars a player can keep.
    most = 10,
    -- What part of the price comes back when a car is sold.
    resale = 0.5,
    -- How far from the car it can still be kept or locked, in meters.
    reach = 15.0,
    -- /garage and /garage shop open a page. With false, everything goes in the chat.
    page = true,
    -- The icon in scarlett-phone, when the server has it.
    phone = true,
    -- What the shop sells. The model has to exist in the game. The kind is the drawing: bicycle, motorbike, sedan, muscle, offroad or sports.
    shop = {
        { model = 'bmx', name = 'Tuff BMX', price = 400, kind = 'bicycle' },
        { model = 'sanchez', name = 'Maibatsu Sanchez', price = 6000, kind = 'motorbike' },
        { model = 'sultan', name = 'Emperor Sultan', price = 12000, kind = 'sedan' },
        { model = 'buffalo6', name = 'Bravado Buffalo', price = 16000, kind = 'muscle' },
        { model = 'elegy', name = 'Annis Elegy', price = 22000, kind = 'sports' },
        { model = 'sandking_4dr', name = 'Vapid Sandking XL', price = 24000, kind = 'offroad' },
        { model = 'dominator9', name = 'Vapid Dominator GT', price = 28000, kind = 'muscle' },
        { model = 'gauntlet4', name = 'Bravado Gauntlet Hellfire', price = 38000, kind = 'muscle' },
        { model = 'banshee', name = 'Bravado Banshee', price = 42000, kind = 'sports' },
        { model = 'comet', name = 'Pfister Comet', price = 45000, kind = 'sports' },
        { model = 'coquette4', name = 'Invetero Coquette D10', price = 65000, kind = 'sports' },
        { model = 'cheetah2', name = 'Grotti Cheetah Classic', price = 70000, kind = 'sports' },
        { model = 'infernus2', name = 'Pegassi Infernus Classic', price = 80000, kind = 'sports' },
    },
}
