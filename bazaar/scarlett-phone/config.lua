-- Scarlett Phone (Apache-2.0). Change what you want: when the resource is updated, your file stays.
Config = {
    -- 'auto' is the language of each player. Or 'en', or 'es', for everybody.
    language = 'auto',
    -- The key that opens it. Each player can choose another one with /bind phone KEY.
    key = 'M',
    -- Where it is and how tall, in hundredths of the height of the screen.
    right = 4, bottom = 4, height = 76,
    -- Icons that write an order for the player. No code is needed for these.
    --   label: a text, or one for each language    icon: one of the names in html/app.js, or the path of an SVG of 24 x 24
    --   command: what it writes, without the bar    needs: the resource that has to be on. Without it there is no icon
    shortcuts = {
        { label = { en = 'Races', es = 'Carreras' }, icon = 'flag', color = '#2C7A4B', command = 'race', needs = 'scarlett-races' },
        { label = { en = 'Group', es = 'Grupo' }, icon = 'people', color = '#3A5FB0', command = 'group', needs = 'scarlett-groups' },
    },
}
