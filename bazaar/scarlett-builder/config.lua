-- Scarlett Builder (Apache-2.0). Change what you want: when the resource is updated, your file stays.
Config = {
    -- 'auto' is the language of each player. Or 'en', 'es' or 'pt', for everybody.
    language = 'auto',
    -- How many things and lights fit. Each player only has near them the ones that the game can show.
    most = 1500,
    -- A piece of the city that is bigger than this, in metres, is not hidden by /build hide: it may be the street that you stand on.
    biggest = 60,
    -- The keys while something is being put, as Windows numbers them: 0x42 is the B.
    keys = { put = 0x42, leave = 0x08, left = 0x4A, right = 0x4C, far = 0x49, near = 0x4B, up = 0x55, down = 0x4F, slow = 0x10 },
}
