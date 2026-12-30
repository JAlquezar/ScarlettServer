-- Scarlett Phone (Apache-2.0). Change what you want: when the resource is updated, your file stays.
Config = {
    -- 'auto' is the language of each player. Or 'en', or 'es', for everybody.
    language = 'auto',
    -- The key that opens it. Each player can choose another one with /bind phone KEY.
    key = 'M',
    -- Where it is and how tall, in hundredths of the height of the screen.
    right = 4, bottom = 4, height = 76,
    -- The phone of the game. The icons of the resources are in it too, with its own. It usually has room for two more: if there are
    -- others, one of the two opens this phone, with all of them.
    --   icons: false leaves the phone of the game without them
    --   hide: icons of the game that are not there, which makes room    lock: they are there, and do nothing
    -- Each icon is a number. Take the phone out once, and they are in scarlett_net.log with their names: [phone] the game has 0x...
    game = { icons = true, hide = {}, lock = {} },
    -- Icons that write an order for the player. No code is needed for these.
    --   label: a text, or one for each language    icon: one of the names in html/app.js, or the path of an SVG of 24 x 24
    --   command: what it writes, without the bar    needs: the resource that has to be on. Without it there is no icon
    shortcuts = {
        { label = { en = 'Races', es = 'Carreras' }, icon = 'flag', color = '#2C7A4B', command = 'race', needs = 'scarlett-races' },
        { label = { en = 'Group', es = 'Grupo' }, icon = 'people', color = '#3A5FB0', command = 'group', needs = 'scarlett-groups' },
    },
}
