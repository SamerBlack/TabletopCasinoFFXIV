# Roulette with play chips: plan

**Goal:** open a roulette table, bet play chips by clicking the field in the window, press Spin, and win or lose what the server says. Works alone, with a server on this PC.

**Spec:** `docs/superpowers/specs/2026-12-26-tabletop-casino-design.md`, step 3 of the order of work.

**Way of building:** connection, seat and server are adapted from `../TabletopChessFFXIV`. The server is the only referee. The add-on knows which numbers a bet covers, to show it, but never works out what is won.

## Constraints

- The number is drawn with cryptographic chance, without favouring any, and only after bets are closed.
- 10,000 play chips. Bets are whole and at most 999,999,999, and together no more than the player has.
- Spin gives 5 more seconds to bet, the ball rolls 8 seconds, then winnings show for 4.
- Nobody but the player receives the table yet: joining and spectators are step 4.
- The seat's key is never shown or logged. The server gets scrambled ids, never names.
- A table closes after its host has been away for 5 minutes.

## Tasks

### 1. Server (`server/`)
- `src/roulette.js`: `BETS` (name -> numbers), `draw()`, `settle(bets, number) -> {back, won}`.
- `src/index.js`: one Durable Object per place; messages in `PROTOCOL.md`.
- Tests: every payout, every number drawn about as often as the others, a whole round, late and wrong bets refused, no number before bets are closed, closing after 5 minutes, and nothing lost in a restart.

### 2. Add-on, no game code (`Core/`)
- `RouletteBets`: `All`, `At(x, z) -> Bet?`, `Bet(Name, Numbers, X, Z)`. The names are those of the server.
- `ServerLink` (connection), `RouletteTable` (seat, table, my bets with undo, clear and repeat), `Scramble`, `ServerAddress`.
- Tests: a click on a number, line, corner and edge; every bet the window can make is taken by the real server and covers the same numbers there.

### 3. World
- `PlacedTable` gets chips: one stack per bet, in the player's color, higher for more chips.
- `ShownTable` follows the server's table instead of its own spin.

### 4. Window
- Open, Move, Close; the field with chips and what the mouse is on; chip sizes, Undo, Clear, Repeat, Spin; last numbers and what was won.

## Easy to get wrong
- Clicking fast: the newest bets are sent a few times a second at most, and always before Spin.
- A click just as bets close: the server refuses, and the window goes back to what the server has.
- Reloading the add-on or teleporting during a spin: the seat is kept and the ball is where it should be.
- The server isn't running: the window says how to start it, and connects by itself once it runs.
- No chips left: the window says to open a new table.
