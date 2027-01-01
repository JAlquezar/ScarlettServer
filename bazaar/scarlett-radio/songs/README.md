Put your songs here, and write `restart scarlett-radio` in the console of the server.

- Opus in `.ogg`, or WAV of 16 bits. To change an mp3: `ffmpeg -i song.mp3 -c:a libopus -b:a 64k "Artist - Song.ogg"`
- Each folder is another station: `songs/rock`, `songs/jazz`. Their names are in `config.lua`.
- All of them together, up to 64 MB. Use music that you are allowed to play.
