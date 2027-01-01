# Contributing

Thank you for helping. For a small fix, open a pull request. For something big, open an issue first, so that nobody works for nothing.

## Where help is most useful

Most of what is new has passed its tests without anybody seeing it in the game yet. For these you do not need to write code:

- **Play and tell.** Join a server with a friend and try what the last [release notes](RELEASE_NOTES.md) say that nobody has played. Tell us in [Discord](https://discord.gg/QuKAtzvj3Q) what happened, good or bad, with the ZIP of logs. There are also test sessions there.
- **Portuguese.** Nobody who speaks it has read `locales/pt.json` yet. Correct what sounds wrong.
- **Another language.** Copy `locales/en.json` to the code of yours, such as `fr.json`, and translate the values. The server finds it by itself: set `Language` to that code.
- **Linux.** Run the server there, and say which system it is and what did not work.
- **Resources.** Run one of yours from FiveM and send us what the console says is missing.

## Build and test

You need the .NET 8 SDK, and for the native part Visual Studio 2022 or its Build Tools with "Desktop development with C++" (on Linux, `g++`). You do not need the game.

```powershell
powershell -ExecutionPolicy Bypass -File native/ScarlettScript/build_script.ps1
dotnet test tests/ScarlettServer.Tests/ScarlettServer.Tests.csproj -c Release
powershell -ExecutionPolicy Bypass -File tools/check-repo.ps1
```

On Linux the script is `native/ScarlettScript/build_script.sh`. The native library is not in git, and a few tests fail until you build it.

## Rules

- No NuGet packages in the server, and no C# file over 400 lines, tests aside.
- Text that people see goes in `locales/en.json`, `locales/es.json` and `locales/pt.json`, with the same keys.
- The server decides: what a client says about money, things or other players is checked before it is believed.
- A change in the network messages also changes [ScarlettLauncher](https://github.com/JAlquezar/ScarlettLauncher), with the same test vectors in both.
- Something new comes turned on, and has an order that turns it off while the server runs.
- Add a test for what you change. Say what you tried with players, and what you could not try.
- Write your own code. Do not paste or translate code from projects with another license (FiveM, GPL and AGPL projects and others). If you take an idea, a value or a library from somewhere, add a line to `NOTICE.md`.
- No files of the game, keys, or data of real people, also not in tests and pictures.
- Security problems do not go in a pull request: see [SECURITY.md](SECURITY.md).

Your contribution is published under the license of this repository, [Apache-2.0](LICENSE).
