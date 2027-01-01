-- Scarlett Radio (Apache-2.0). Change what you want: when the resource is updated, your file stays.
--
-- The songs go in the folder 'songs' of this resource. Each folder inside of it is another station: 'songs/rock' is the station 'rock'.
-- They are Opus in .ogg, or WAV of 16 bits. An mp3 is changed with ffmpeg:  ffmpeg -i song.mp3 -c:a libopus -b:a 64k "Artist - Song.ogg"
-- All of them together, up to 64 MB: more than an hour and a half of music. Each player brings them when they come in, once.
-- Use music that you are allowed to play.
Config = {
    -- The name of the station of 'songs', and of each folder. A folder without a name here is called as the folder.
    name = 'Scarlett FM',
    names = { rock = 'Rock' },
    -- True: in another order each time that the resource starts. False: by the names of the files.
    shuffle = true,
    -- Inside of the car that is tuned. From 0 to 1.
    volume = 0.7,
    -- From outside of it: how loud beside it, and from how many metres it is not heard. With metres = 0, only inside.
    outside = { volume = 0.35, metres = 25 },
    -- The speakers that /speaker puts: how loud in the middle, and the metres if the order does not say them.
    speaker = { volume = 0.6, metres = 30 },
    -- Whether who is in the car is told the name of each song as it begins.
    tell = true,
    -- The key of the menu. Each player can choose another one with /bind radio KEY. '' for none.
    key = 'F10',
}
