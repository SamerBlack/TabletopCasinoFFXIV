# Tabletop Casino (FFXIV Dalamud plugin)

Roulette and blackjack with other players at 3D tables. C#, `Dalamud.NET.Sdk/15.0.0`, API level 15, ImGui windows. Command: `/casino`.

Design and order of work: `docs/superpowers/specs/2026-12-26-tabletop-casino-design.md`. The 3D table, server, scrambled ids and spectators are modelled on `../TabletopChessFFXIV`. Read it, but change nothing there.

Open work and the in-game test list: `TODO.md`. For how add-ons are built, tested and released, use the skill `making-ffxiv-addons`.

## Where things are
- `TabletopCasino/Core/`: no game code, compiled into the tests too. Keep it that way.
- `TabletopCasino/Plugin.cs`: entry, command, services. `TabletopCasino/Windows/`: windows.

## Build and test
```
dotnet build TabletopCasino.slnx -c Release
dotnet test tests
```
Windows and anything that reads the game can only be tested in game, by the user.

## Rules
- Never send chat or act in game without a click.
- Never show who else runs the plugin.
- Don't push, release or deploy unless the user says so.
- Gil only, never real money or anything that stands for it. Never open a trade or move gil.
- Results (numbers, cards) come from the server only, and are drawn after bets are closed. Never send a face-down card to anyone, the host included.
- Only a player and their host see the total between them.
- Windows with gil say that payment is on trust.

## Working style
- The user is new to coding: explain changes in plain words, in terms of what they'll see in game.
- After a change, say what to test in game and add it to `TODO.md`.
