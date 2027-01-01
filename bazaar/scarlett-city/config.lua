-- Scarlett City (Apache-2.0). What each shop sells. To change it, write /base city copy in the console: the copy is in your folder "resources", and is yours.
-- A text is written once, or once for each language: { en = '...', es = '...' }. Remove a shop here and /place does not offer it.
Config = {
    -- Things for the bag. most: how many fit. food and drink: how much hunger and thirst they take away, from 0 to 100, in a server with
    -- roleplay. health: which part of the life comes back, from 0 to 1. stops: it stops the bleeding.
    things = {
        water = { label = { en = 'Water', es = 'Agua' }, most = 6, drink = 45, health = 0.05 },
        soda = { label = { en = 'Soft drink', es = 'Refresco' }, most = 6, drink = 30, food = 5, health = 0.05 },
        coffee = { label = { en = 'Coffee', es = 'Café' }, most = 4, drink = 20, food = 5, health = 0.05 },
        crisps = { label = { en = 'Crisps', es = 'Patatas fritas' }, most = 6, food = 15, health = 0.05 },
        sandwich = { label = { en = 'Sandwich', es = 'Sándwich' }, most = 5, food = 35, health = 0.1 },
        burger = { label = { en = 'Burger', es = 'Hamburguesa' }, most = 4, food = 60, health = 0.15 },
        bandage = { label = { en = 'Bandage', es = 'Venda' }, most = 5, health = 0.25, stops = true, note = { en = 'Some health, and it stops the bleeding', es = 'Algo de vida, y para el sangrado' } },
        firstaid = { label = { en = 'First aid kit', es = 'Botiquín' }, most = 2, health = 1.0, stops = true, note = { en = 'All the health', es = 'Toda la vida' } },
    },

    shops = {
        food = { label = { en = 'Food shop', es = 'Tienda de comida' }, colour = { 120, 220, 140 }, icon = 52, sells = {
            { thing = 'water', price = 5 }, { thing = 'soda', price = 6 }, { thing = 'coffee', price = 8 }, { thing = 'crisps', price = 7 }, { thing = 'sandwich', price = 15 }, { thing = 'burger', price = 25 },
        } },
        pharmacy = { label = { en = 'Pharmacy', es = 'Farmacia' }, colour = { 120, 200, 255 }, sells = {
            { thing = 'bandage', price = 60 }, { thing = 'firstaid', price = 350 }, { thing = 'water', price = 5 },
        } },
        -- give: what goes to the hand and not to the bag. The names are the ones of /give, and many is the ammunition that comes with it.
        weapons = { label = { en = 'Gun shop', es = 'Armería' }, colour = { 255, 120, 110 }, icon = 110, sells = {
            { give = 'knife', label = { en = 'Knife', es = 'Cuchillo' }, price = 150 },
            { give = 'pistol', many = 60, label = { en = 'Pistol', es = 'Pistola' }, price = 1200 },
            { give = 'smg', many = 120, label = { en = 'Submachine gun', es = 'Subfusil' }, price = 5500 },
            { give = 'shotgun', many = 40, label = { en = 'Shotgun', es = 'Escopeta' }, price = 4200 },
            { give = 'carbine', many = 120, label = { en = 'Rifle', es = 'Rifle' }, price = 9500 },
            { give = 'ammo', many = 120, label = { en = 'Ammunition', es = 'Munición' }, price = 180 },
            { give = 'armour_vest', label = { en = 'Vest', es = 'Chaleco' }, price = 900 },
        } },
    },

    clothes = { label = { en = 'Clothes shop', es = 'Tienda de ropa' }, colour = { 255, 134, 180 }, icon = 73 },
    -- These two need scarlett-garage.
    dealer = { label = { en = 'Car dealer', es = 'Concesionario' }, colour = { 255, 210, 120 }, icon = 326 },
    garage = { label = { en = 'Garage', es = 'Garaje' }, colour = { 190, 170, 255 }, icon = 357 },
    atm = { label = { en = 'Cash machine', es = 'Cajero' }, colour = { 160, 255, 200 }, icon = 108 },
}
