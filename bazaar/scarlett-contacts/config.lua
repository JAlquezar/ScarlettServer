-- Scarlett Contacts (Apache-2.0). Change what you want: when the resource is updated, your file stays.
Config = {
    -- 'auto' is the language of each player. Or 'en', 'es' or 'pt', for everybody.
    language = 'auto',
    -- The two icons. With false, that one is not there.
    contacts = true, messages = true,
    -- How many contacts, conversations and messages of each conversation are kept. After that the oldest go.
    most_contacts = 100, most_chats = 60, most_messages = 100,
    -- The longest message, in letters, and the milliseconds between two of the same player.
    longest = 240, pause = 500,
    -- A message to somebody that is playing is also a line in their chat.
    notice = true,
    -- True: "Where I am" sends a place, that the other one can put on their map.
    places = true,
    -- True: they can call each other, and talk from anywhere. It needs the voice of the server. And the seconds that it rings.
    calls = true, rings = 30,
    -- True: the console of the server shows every message, and the players read in their phone that it does.
    log = false,
}
