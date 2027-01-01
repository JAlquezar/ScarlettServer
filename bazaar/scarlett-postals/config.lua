-- Scarlett Postals (Apache-2.0). Change what you want: when the resource is updated, your file stays.
-- "setr scarlett_postals off" turns all of it off while the server runs, and "setr scarlett_plates off" only the plates of the map.
Config = {
    -- The plates on the big map, and how many metres there are between two of them with the map far away. Nearer, there are more.
    map = true,
    apart = 1024,
    -- The code of where each player is, in a corner of their screen. Each one takes it away with /postal hide.
    on_screen = true,
}
-- Your own codes: a resource with their file, that says postal_file 'postals.json' in its fxmanifest.lua. They take the place of these ones.
-- The file is a list, as the one of nearest-postal: [ { "x": 120.5, "y": -340.0, "code": "512" }, ... ]
