-- Scarlett Phone (Apache-2.0). Change what you want: when the resource is updated, your file stays.
Config = {
    -- 'auto' is the language of each player. Or 'en', 'es' or 'pt', for everybody.
    language = 'auto',
    -- The icons are in the phone of the game, and it is taken out as always: with 'auto' there is no other key. There is another phone, that is
    -- drawn on the screen, for when the one of the game cannot have them (an old launcher), or always with 'both'. Then 'auto' is F6.
    -- Any other key is the one that it says. M is not one: it is the map of the game, and that pauses it. /phone opens it too, and each player
    -- can choose with /bind phone KEY.
    key = 'auto',
    -- Where it is and how tall, in hundredths of the height of the screen.
    right = 4, bottom = 4, height = 76,
    -- The phone of the game. The icons of the resources are in it, with its own. It usually has room for two more: if there are others,
    -- one of the two opens the phone of the screen, with all of them.
    --   icons: false leaves the phone of the game without them    both: true, and the key works too
    --   inside: what they open is seen in the screen of that phone. With false, on a corner of the screen
    --   whole: our icons are what is seen as soon as it is taken out, and back from them are the ones of the game. Also 'setr scarlett_phone whole'
    --   hide: icons of the game that are not there, which makes room    lock: they are there, and do nothing
    -- They are settings, social, houses, weather, news, snapmatic, gallery, fitness, bank, camera, contacts, taxi, scooter and messages, or the
    -- number of any other: it is in scarlett_net.log after the phone has been out once, [phone] the game has 0x...
    -- The three of 'hide' spend the money of the story, that the server knows nothing about. bank, contacts and messages go away by themselves
    -- while scarlett-bank and scarlett-contacts are on, because those take their place. To have them all:  setr scarlett_phone_game all
    game = { icons = true, inside = true, whole = false, both = false, hide = { 'houses', 'taxi', 'scooter' }, lock = {} },
    -- Who the applications may show to a player that does not have their number. 'all': everybody that is playing. 'near': only the ones
    -- that are so many meters away. 'auto': everybody, or only the ones near if ESX or QBCore are running, where each one plays a character.
    people = 'auto', near = 8.0,
    -- Icons that write an order for the player. No code is needed for these.
    --   label: a text, or one for each language    icon: one of the names in html/app.js, or the path of an SVG of 24 x 24
    --   command: what it writes, without the bar    needs: the resource that has to be on. Without it there is no icon
    --   A resource that already puts its own icon does not get another one from here
    shortcuts = {
        -- { label = { en = 'Help', es = 'Ayuda' }, icon = 'chat', color = '#2C7A4B', command = 'help' },
    },
}
