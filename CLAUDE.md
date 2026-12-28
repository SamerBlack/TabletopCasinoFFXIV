# Tabletop Casino (FFXIV Dalamud plugin)

Roulette and blackjack with other players at 3D tables. C#, `Dalamud.NET.Sdk/15.0.0`, API level 15, ImGui windows. Command: `/casino`.

Design and order of work: `docs/superpowers/specs/2026-12-26-tabletop-casino-design.md`. The 3D table, server, scrambled ids and spectators are modelled on `../TabletopChessFFXIV`. Read it, but change nothing there.

Open work and the in-game test list: `TODO.md`. For how add-ons are built, tested and released, use the skill `making-ffxiv-addons`.

## Where things are
- `TabletopCasino/Core/`: no game code, compiled into the tests too. Keep it that way. `RouletteLayout.cs` (sizes, fields on the cloth), `WheelSpin.cs` (wheel and ball from time and result), `TableShapes.cs` (models), `Mesh.cs`, `PrintPlan.cs` (where things are in the printed picture), `Placement.cs` (where the table goes), `BlackjackLayout.cs` (sizes of the half-round table, where cards and chips lie), `BlackjackShapes.cs` (its models and the cards), `BlackjackPrint.cs` (where things are in its picture), `Cards.cs` (cards as numbers, totals to show), `MovingCards.cs` (cards sliding and turning over, and what has landed), `RouletteBets.cs` (every bet, and which one a click means), `CasinoTable.cs` (my seat, table and bets, requests, payments and other people's tables, as told by the server), `UnpaidList.cs` (what isn't settled, saved on this PC), `PracticeGuest.cs` (pretend people to try tables alone), `SoundMaker.cs` (every sound, made from numbers), `TableSounds.cs` (which sound when), `SoundFiles.cs` (recordings from `TabletopCasino/Sounds/`, which replace the made sounds), `Mixer.cs` and `Speakers.cs` (several sounds at once), `ServerLink.cs` (connection), `Messages.cs`, `Pile.cs` (the six chips there are, and counting them), `ChipStack.cs` (chips on the cloth), `Scramble.cs` (ids).
- `TabletopCasino/World/`: `TableRenderer.cs` (Direct3D), `TablePicture.cs` (numbers and lines on cloth and wheel), `BlackjackPicture.cs` (the blackjack cloth and the cards) and `TopView.cs` (where the window looks at the table from) have no game code and are tested off-screen. `WindowTable.cs` (the window's picture of my table, with a renderer of its own). `GameScene.cs` (camera, depth and menus from the game), `ShownTable.cs` (fading, wheel and chips at this moment), `WorldTables.cs` (when tables show), `WorldSounds.cs` (where sounds come from, and the game's volume), `Surroundings.cs` (who and where the player is, room for a table).
- `TabletopCasino/Plugin.cs`: entry, command, services. `TabletopCasino/Windows/`: `MainWindow.cs`, `RouletteField.cs` (the field to bet on, over that picture, or a flat one while there is no picture), `BlackjackField.cs` (the same for blackjack), `TableSigns.cs` (signs above tables).
- `server/`: Cloudflare Worker with one Durable Object per place. `src/index.js` (tables, joining, rounds, totals), `src/roulette.js` (bets, chance, payouts), `src/blackjack.js` (dealing, turns, the dealer, payouts), `PROTOCOL.md` (every message). Online in the user's Cloudflare account; `ServerAddress.Online` is its address. `npm run deploy` replaces it for everyone at once, so only when the user says so. `Practice server.cmd` runs one on this PC, used after ticking it in Settings (only in the copy under Dev Tools).

## Build and test
```
dotnet build TabletopCasino.slnx -c Release
dotnet build tests
dotnet test tests --no-build --filter "FullyQualifiedName!~RendererTests"
dotnet test tests --no-build --filter "FullyQualifiedName~RendererTests"
```
The last two can run at the same time. The server, after `npm install` in `server/`:
```
npm test
node test/online.mjs   # plays on the server that is online
npm run test:plugin   # the add-on against a real server, after dotnet build tests
```
 The renderer test saves `table.bmp`, `wheel.bmp`, `cloth.bmp`, `dealer.bmp`, `edge.bmp`, `print.bmp`, `chips.bmp`, `chip.bmp`, `values.bmp`, `bank.bmp` and `million.bmp` (chips up close), `side.bmp` (panels and legs), `tables.bmp`, `royal*.bmp` (the high roller table), `blackjack*.bmp` (both designs), `plaque.bmp` and `plaques.bmp`, `far.bmp`, `slope.bmp`, `window-*.bmp` (what the window shows) and `light-*.bmp` in `tests/bin/Debug/net10.0-windows/`: look at them after changing shapes or shading.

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
- The server decides everything. The add-on shows odds, but never works out what is won.
- The names of bets are the same in `RouletteBets.cs` and `server/src/roulette.js`. `npm run test:plugin` checks that they mean the same.
- Every person gets their own view of a table (`view` in `src/index.js`). A new field there has to say who may see it.
- Closing, leaving and removing only work between rounds, so nobody can see the number and get away.
- `owed` is seen from the host: more than 0 means the host owes the player. `Unpaid.Amount` is seen from this player.
- Ids can be made up by anyone, so requests from characters who aren't in sight are never shown.
- A bet is how many chips of each value, not an amount, so everyone sees the chips as they were laid down. `Pile.Values`, `VALUES` in `server/src/roulette.js` and `TableShapes.ChipColors` must have the same order.
- From `Pile.FirstPlaque` on (10M, 50M, 100M) the chips are plaques. Only the high roller table takes them, `HIGHEST` on the server. They are as high as chips, so both can stand on each other.
- A chip's color is its value. Whose it is, the disc under it says.
- Bets and towers of chips have no limit. Only `MostInDetail` and `MostOnTable` in `TableRenderer` are drawn chip by chip, and the rest of a tower is one stretched column, so nobody can freeze other people's games. The window shows 12 of a spot (`MostInWindow`), because from above a tower would cover the table.
- Practice guests only work with the server on this PC (`ServerAddress.IsThisPc`).
- The two designs are `TableLook.Classic` and `TableLook.HighRoller` in `TableShapes.cs`. On the server the second is `style: "highroller"`, which takes no chips under 25,000.
- Sounds are made in code, unless `TabletopCasino/Sounds/` has a file for them. `art/sounds.md` lists the names and what to ask ChatGPT for. The spin is put together from short recordings, so that it stays in time with the ball. `WheelSpin.Land` must be as long as `rolling` on the server. `SoundMaker.Spin` follows `WheelSpin`, so a change to the ball's path changes the sound too. The sound tests save `*.wav` next to the pictures. Claude can't hear them: only the user can judge them.
- The saved seat holds a secret key. Never show or log it, nor names or ids.
- My own newest bets come from `CasinoTable.Bets`, because the server may not have them yet. `count` says which ones it has.
- The dealer stands at -Z looking towards +Z. The players stand at +Z, with the wheel at their left (-X).
- Angles on the wheel grow clockwise from above. The game's own turning (`CreateRotationY`) goes the other way, so the wheel is drawn with minus its angle.
- The game's depth runs backwards: 1 is close, 0 is far.
- Felt, leather, wood, marble and gold are worked out in `TableRenderer`'s shader, from numbers in `Surface` (`Mesh.cs`). Only the print (lines, numbers, ovals, the faces of the chips) is a picture. Gold ink in it shines like metal: the shader knows it by its color, so ivory must stay paler than gold. Details smaller than a pixel must fade out (`Calm`), or they flicker.
- With upscaling the game keeps no record of its menus, so then the table covers them.
- `TableRenderer.Prepared` (shader, models, print) takes one to three seconds, so it is made in the background when the add-on loads. Keep slow work in there.
- Free graphics objects between frames only (see `Plugin.Dispose`).

- Blackjack: a card is drawn on the server only at the moment it is dealt, so there is no order that could leak. The dealer's second card is drawn at once, but the message only says `hidden: true`.
- The server tells all cards of a deal at once. Show totals and results from `MovingCards.Landed`, not from the game's own hands, or the window gives them away before the card lies there. Its times (`Deal`, `Draws`, `FirstDraw`) belong to `CARD` and `DRAWN` on the server.
- At blackjack `Bets` is what was bet, `PlayerAtTable.Staked` also what was doubled and split. Use `Staked` for what someone won.
- Signs show hands in the seat's color without a name, because a name would tell who has the add-on.
- Seat 0 is at +X, the dealer's left, and plays first. The half-round table has its own legs: `TableShapes.LegsOf`.

## Working style
- The user is new to coding: explain changes in plain words, in terms of what they'll see in game.
- After a change, say what to test in game and add it to `TODO.md`.
