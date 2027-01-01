-- Scarlett Heists (Apache-2.0). To change it, write /base heists copy in the console: the copy is in your folder "resources", and is yours.
-- Everything here is decided and counted by the server.
Config = {
    shop = {
        label = { en = 'Shop that can be robbed', es = 'Tienda que se puede robar' }, colour = { 255, 120, 110 }, icon = 52,
        -- Who is behind the counter: one of these, always the same in each shop.
        keepers = { 's_f_x_aa_shopkeeperconveniencestorefranchise_00', 's_f_x_aa_shopkeeperconveniencestoremarket_00', 's_f_x_aa_shopkeeperbodega_00' },
        -- What there is in the till, between these two. It comes out in so many handfuls, one each so many seconds.
        till = { 400, 1200 }, handfuls = 8, seconds = 5,
        -- From farther than this, in metres, no more comes out.
        near = 8.0,
        -- Minutes until the same shop can be robbed again, and until the same player robs another one.
        rest = 15, player_rest = 5,
        -- How many at the same time, and how many police of the roleplay have to be working. They are told where it is.
        at_once = 3, police = 0,
        -- The stars of the game for who begins one. 0 for none.
        stars = 2,
    },
    -- What is stolen goes in a bag that everybody sees. It is money when its carrier has been this far from where it was stolen, in metres, and this many minutes have gone by.
    bag = {
        model = '0xCC8B2EC5037E818D', bone = 24818, at = vector3(-0.05, -0.18, 0.0), turn = vector3(0.0, 90.0, 0.0),
        away = 150.0, minutes = 2,
        -- Minutes that it waits on the ground if its carrier dies or leaves. The police of the roleplay takes it back, and this part of it is their reward.
        ground = 10, reward = 0.2,
    },
    -- To search who is dead: false for never, 'roleplay' for only when the server is in that mode, true for always.
    -- part and most: how much of the money in their pocket. things: how many of their bag. rest: minutes until somebody searches the same one again.
    bodies = { on = 'roleplay', part = 0.5, most = 1000, things = 2, seconds = 4, near = 2.5, rest = 10 },
}
