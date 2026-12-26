# Tabletop Casino (FFXIV Dalamud plugin)

Roulette and blackjack with other players at 3D tables. C#, `Dalamud.NET.Sdk/15.0.0`, API level 15, ImGui windows. Command: `/casino`.

Design and order of work: `docs/superpowers/specs/2026-12-26-tabletop-casino-design.md`. The 3D table, server, scrambled ids and spectators are modelled on `../TabletopChessFFXIV`. Read it, but change nothing there.

Open work and the in-game test list: `TODO.md`. For how add-ons are built, tested and released, use the skill `making-ffxiv-addons`.

## Where things are
- `TabletopCasino/Core/`: no game code, compiled into the tests too. Keep it that way. `RouletteLayout.cs` (sizes, fields on the cloth), `WheelSpin.cs` (wheel and ball from time and result), `TableShapes.cs` (models), `Mesh.cs`, `PrintPlan.cs` (where things are in the printed picture), `Placement.cs` (where the table goes).
- `TabletopCasino/World/`: `TableRenderer.cs` (Direct3D) and `TablePicture.cs` (numbers and lines on cloth and wheel) have no game code and are tested off-screen. `GameScene.cs` (camera, depth and menus from the game), `ShownTable.cs` (place, spin, remove), `WorldTables.cs` (when tables show).
- `TabletopCasino/Plugin.cs`: entry, command, services. `TabletopCasino/Windows/`: windows.

## Build and test
```
dotnet build TabletopCasino.slnx -c Release
dotnet build tests
dotnet test tests --no-build --filter "FullyQualifiedName!~RendererTests"
dotnet test tests --no-build --filter "FullyQualifiedName~RendererTests"
```
The last two can run at the same time. The renderer test saves `table.bmp`, `wheel.bmp`, `cloth.bmp`, `dealer.bmp`, `edge.bmp`, `print.bmp`, `far.bmp`, `slope.bmp` and `light-*.bmp` in `tests/bin/Debug/net10.0-windows/`: look at them after changing shapes or shading.

Windows and anything that reads the game can only be tested in game, by the user.

## Rules
- Never send chat or act in game without a click.
- Never show who else runs the plugin.
- Don't push, release or deploy unless the user says so.
- Gil only, never real money or anything that stands for it. Never open a trade or move gil.
- Results (numbers, cards) come from the server only, and are drawn after bets are closed. Never send a face-down card to anyone, the host included.
- Only a player and their host see the total between them.
- Windows with gil say that payment is on trust.

## Gotchas
- The dealer stands at -Z looking towards +Z. The players stand at +Z, with the wheel at their left (-X).
- Angles on the wheel grow clockwise from above. The game's own turning (`CreateRotationY`) goes the other way, so the wheel is drawn with minus its angle.
- The game's depth runs backwards: 1 is close, 0 is far.
- Felt, leather, wood and gold are worked out in `TableRenderer`'s shader, from numbers in `Surface` (`Mesh.cs`). Only the print (lines, numbers, ovals) is a picture. Details smaller than a pixel must fade out (`Calm`), or they flicker.
- With upscaling the game keeps no record of its menus, so then the table covers them.
- Free graphics objects between frames only (see `Plugin.Dispose`).

## Working style
- The user is new to coding: explain changes in plain words, in terms of what they'll see in game.
- After a change, say what to test in game and add it to `TODO.md`.
