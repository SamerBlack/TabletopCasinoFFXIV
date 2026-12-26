# 3D roulette table: plan

**Goal:** `/casino` puts a 3D roulette table in front of the player, with a wheel that turns and a ball that lands in a pocket. No server, no bets.

**Spec:** `docs/superpowers/specs/2026-12-26-tabletop-casino-design.md`, step 2 of the order of work.

**Way of building:** the drawing in the world is adapted from `../TabletopChessFFXIV` (`World/BoardRenderer.cs`, `World/GameScene.cs`, `World/WorldBoards.cs`), without its hologram and OBS parts. Everything in `Core/` and the renderer is free of game code and tested here, off-screen.

## Constraints

- One zero, 37 numbers, in the European order.
- The table stands at standing height. Nobody is made to sit or move.
- Characters and walls hide it, menus stay on top. Hidden in combat, cutscenes, group pose and PvP.
- The spin is a fixed function of time and result, so that later everyone sees the same thing.
- The result in this step is a local random number, only to look at the wheel. It is replaced by the server's in step 3.
- The dealer stands at -Z looking towards +Z. Players stand at +Z, with the wheel at their left (-X).

## Tasks

### 1. Layout and spin (`Core/`)
- `RouletteLayout`: `IsRed(int)`, `Number(int) -> Area`, `Fields -> list of Field(Text, Area, Color)`, sizes of the table and legs.
- `WheelSpin`: `Order`, `PocketAngle(int)`, `At(double seconds, int result) -> BallSpot(Rotor, Angle, Radius, Height, Visible)`, `Land = 8` seconds.
- Tests: all 37 numbers once; 18 red; 1 and 3 at the right spots; fields don't overlap and fit on the cloth; for every result the ball ends in that pocket; it never jumps after it appears; it moves against the wheel; negative and very long times are fine.

### 2. Shapes and picture (`Core/`, `World/TablePicture.cs`)
- `Mesh` with a place in the printed picture per corner. `TableShapes`: `Table`, `Leg`, `Bowl`, `Rotor`, `Ball`, `Shadow`.
- `TablePicture`: the printed cloth and the wheel's numbers.
- Tests: no broken numbers, every index in range, and the bowl stays on the table.

### 3. Renderer (`World/TableRenderer.cs`)
- `Draw(in SceneInput, IReadOnlyList<PlacedTable>)`.
- Tests as for chess: drawn, fades, hidden behind near things, menus on top, size change. Pictures to look at: `table.bmp`, `wheel.bmp`, `cloth.bmp`, `slope.bmp`.

### 4. In the game (`World/`, `Windows/MainWindow.cs`, `Plugin.cs`)
- `Placement.Find(me, facing, ground, blocked)`: where the table goes, or what to change ("Find more level ground.", "There is no room here.").
- `ShownTable`: place, spin, remove with a fade. Removed when the zone changes.
- Window: **Show a table in front of me**, **Spin**, **Remove**, and the last numbers, shown only after the ball has landed.

## Easy to get wrong
- Spin pressed twice: the button is off until the ball has landed.
- Removing the table, or teleporting, while the ball is rolling.
- Turning the add-on off while the table is shown.
- Logging out with the window open.
- Uneven ground: legs get longer, or the window says to find level ground.
