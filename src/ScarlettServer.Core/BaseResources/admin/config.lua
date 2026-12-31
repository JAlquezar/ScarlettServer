-- Scarlett (Apache-2.0). What the menu /admin offers. The names of the vehicles are the ones of the game, and /car takes any other.
Config = {
    cars = { 'sultan', 'buffalo6', 'elegy', 'banshee', 'comet', 'dominator9', 'gauntlet4', 'coquette4', 'cheetah2', 'infernus2', 'sandking_4dr', 'sanchez', 'bmx' },
    -- What /give gives. The value is the name for the server, that also takes others.
    things = {
        { value = 'medkit', label = { en = 'First aid kit', es = 'Botiquín' } }, { value = 'armour_vest', label = { en = 'Vest', es = 'Chaleco' } },
        { value = 'ammo', label = { en = 'Ammunition', es = 'Munición' } }, { value = 'pistol', label = { en = 'Pistol', es = 'Pistola' } },
        { value = 'carbine', label = { en = 'Rifle', es = 'Rifle' } }, { value = 'shotgun', label = { en = 'Shotgun', es = 'Escopeta' } }, { value = 'smg', label = { en = 'Submachine gun', es = 'Subfusil' } },
        { value = 'WEAPON_MELEE_KNIFE', label = { en = 'Knife', es = 'Cuchillo' } },
    },
    weather = {
        { value = 'clear', label = { en = 'Clear', es = 'Despejado' } }, { value = 'clouds', label = { en = 'Clouds', es = 'Nubes' } }, { value = 'rain', label = { en = 'Rain', es = 'Lluvia' } },
        { value = 'thunder', label = { en = 'Storm', es = 'Tormenta' } }, { value = 'fog', label = { en = 'Fog', es = 'Niebla' } }, { value = 'sunset', label = { en = 'Sunset', es = 'Atardecer' } },
    },
    -- Metres each second, and how many times faster with Shift.
    fly = { speed = 14.0, fast = 6.0 },
}
