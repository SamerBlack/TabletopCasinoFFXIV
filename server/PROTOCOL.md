# Messages between the add-on and the server

Connect a WebSocket to `/place/<place id>/live`. Every message is one JSON object with a `type`. Player and place ids are 22 characters of base64url: 16 bytes of a hash, never a plain name.

Changing anything here breaks people on older versions. Raise `VERSION` in `src/index.js` when that happens.

## From the add-on

| Message | Meaning |
|---|---|
| `{type:"hello", version:1, player}` | Must come first |
| `{type:"open", position:[x,y,z], rotation, legs:[4 numbers]}` | Open a roulette table for play chips. `rotation` points to the players' side. `legs`: how much further down than usual each leg reaches, 0 to 1. One table per player |
| `{type:"sit", table, key}` | Take your seat again after reconnecting |
| `{type:"move", table, position, rotation, legs}` | Put your own table somewhere else, while bets are open |
| `{type:"bet", table, count, bets:{name:amount}}` | All your bets for this round, instead of the ones before. `count` is any whole number and comes back in the table, so you know which bets it has |
| `{type:"spin", table}` | Host only |
| `{type:"close", table}` | Host only |

The text `ping` is answered with `pong`.

Names of bets: one to six numbers from low to high with `-` between them (`17`, `17-20`, `0-1-2-3`), or `low`, `high`, `even`, `odd`, `red`, `black`, `dozen1` to `dozen3`, `column1` to `column3` (`column1` has the 1).

## From the server

| Message | Meaning |
|---|---|
| `{type:"old"}` | The add-on needs an update. The connection closes |
| `{type:"welcome"}` | |
| `{type:"seat", table, key}` | You sit at this table. Keep the key secret |
| `{type:"table", id, host, position, rotation, legs, phase, elapsed, result, last, players}` | A table as it is now, sent after every change. Only to those who sit there |
| `{type:"gone", table}` | It was closed |
| `{type:"no", about, reason}` | Your message of type `about` was refused |

`phase`, and `elapsed`, the milliseconds since it began:

| Phase | Lasts | |
|---|---|---|
| `open` | until the host presses Spin | Bets are taken |
| `closing` | 5 seconds | Bets are still taken |
| `rolling` | 8 seconds | `result` is the number, drawn when this phase began. In every other phase it is null |
| `paying` | 4 seconds | The number is in `last`, and the chips have been paid |

`last`: up to 10 numbers, newest first. `players`: `{player, chips, bets, count, won}`. `chips` counts those on the table too, until the round is paid. `won` is null except while paying: `{back, bets:[names]}`, what came back including the winning bets themselves, and which bets won.

Reasons for `no`: `message` (not understood), `hello`, `table` (it doesn't exist), `seat` (you don't sit there), `host` (only the host can), `playing` (you already have a table), `full`, `closed` (no more bets now), `chips` (more than you have).

A connection is closed when it sends more than 10 messages in a second (4008) or one that is too long (4009). A table closes when its host has been away for 5 minutes.
