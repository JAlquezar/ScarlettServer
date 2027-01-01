-- Scarlett Escort (Apache-2.0). Change what you want: when the resource is updated, your file stays.
Config = {
    -- One of these, each time. They are people of this game, by their name.
    models = { 's_m_x_privatesecuritybodyguard_00', 's_m_x_aa_privatesecurityhigh_00', 's_m_x_di_privatesecurity_00' },
    -- Without a weapon: weapon = false.
    weapon = 'WEAPON_PISTOL', rounds = 250,
    -- The metres behind you.
    behind = 2.5,
    -- Further away than this, it comes back beside you.
    lost = 120,
    -- The seconds until another one comes, when yours has died.
    wait = 60,
    -- Only for the administrators.
    admin = false,
}
