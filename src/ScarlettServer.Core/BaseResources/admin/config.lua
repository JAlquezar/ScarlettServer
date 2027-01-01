-- Scarlett (Apache-2.0). What the menu of the administration offers. The names of the vehicles are the ones of the game, and /car takes any other.
Config = {
    cars = { 'sultan', 'buffalo6', 'elegy', 'banshee', 'comet', 'dominator9', 'gauntlet4', 'coquette4', 'cheetah2', 'infernus2', 'sandking_4dr', 'sanchez', 'bmx' },
    -- What /give offers. It also takes any other weapon by its name: weapon_heavysniper, as in FiveM, or weaponspec_smg_micro_default, as in the game.
    things = {
        { value = 'medkit', label = { en = 'First aid kit', es = 'Botiquín' } }, { value = 'armour_vest', label = { en = 'Vest', es = 'Chaleco' } },
        { value = 'ammo', label = { en = 'Ammunition', es = 'Munición' } }, { value = 'pistol', label = { en = 'Pistol', es = 'Pistola' } },
        { value = 'pistol50', label = { en = 'Heavy pistol', es = 'Pistola pesada' } }, { value = 'revolver', label = { en = 'Revolver', es = 'Revólver' } },
        { value = 'microsmg', label = { en = 'Micro submachine gun', es = 'Microsubfusil' } }, { value = 'smg', label = { en = 'Submachine gun', es = 'Subfusil' } },
        { value = 'carbine', label = { en = 'Carbine', es = 'Carabina' } }, { value = 'assaultrifle', label = { en = 'Assault rifle', es = 'Fusil de asalto' } },
        { value = 'shotgun', label = { en = 'Shotgun', es = 'Escopeta' } }, { value = 'sniper', label = { en = 'Sniper rifle', es = 'Fusil de francotirador' } },
        { value = 'combatmg', label = { en = 'Machine gun', es = 'Ametralladora' } }, { value = 'rpg', label = { en = 'Rocket launcher', es = 'Lanzacohetes' } },
        { value = 'grenade', label = { en = 'Grenades', es = 'Granadas' } }, { value = 'molotov', label = { en = 'Molotovs', es = 'Cócteles molotov' } },
        { value = 'knife', label = { en = 'Knife', es = 'Cuchillo' } }, { value = 'bat', label = { en = 'Baseball bat', es = 'Bate de béisbol' } },
    },
    weather = {
        { value = 'clear', label = { en = 'Clear', es = 'Despejado' } }, { value = 'clouds', label = { en = 'Clouds', es = 'Nubes' } }, { value = 'rain', label = { en = 'Rain', es = 'Lluvia' } },
        { value = 'thunder', label = { en = 'Storm', es = 'Tormenta' } }, { value = 'fog', label = { en = 'Fog', es = 'Niebla' } }, { value = 'sunset', label = { en = 'Sunset', es = 'Atardecer' } },
        { value = 'sunny', label = { en = 'Sunny', es = 'Soleado' } }, { value = 'overcast', label = { en = 'Overcast', es = 'Cubierto' } }, { value = 'drizzle', label = { en = 'Drizzle', es = 'Llovizna' } },
        { value = 'hurricane', label = { en = 'Hurricane', es = 'Huracán' } }, { value = 'cycle', label = { en = 'Changes by itself', es = 'Cambia solo' } },
    },
    -- The key that opens the menu of /admin. Each one may change it in the settings of their game.
    key = 'F4',
    -- Metres each second, and how many times faster with Shift.
    fly = { speed = 14.0, fast = 6.0 },
}
