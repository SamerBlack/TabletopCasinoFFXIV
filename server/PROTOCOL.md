# Messages between the add-on and the server

Connect a WebSocket to `/place/<place id>/live`. Every message is one JSON object with a `type`. Player and place ids are 22 characters of base64url: 16 bytes of a hash, never a plain name.

Changing anything here breaks people on older versions. Raise `VERSION` in `src/index.js` when that happens.

## From the add-on

| Message | Meaning |
|---|---|
| `{type:"hello", version:6, player, watch}` | Must come first. `watch`: wants other people's tables. To change it, reconnect |
| `{type:"open", game, kind, style, low, high, visible, position:[x,y,z], rotation, legs:[4 numbers]}` | Open a table. `game`: `roulette` or `blackjack`. `kind`: `gil`, where the host is the bank, or `chips` for practice, where the host plays too. `style`: `classic`, or `highroller`, which looks different, takes no chips under 25,000, and is the only one that takes those above 1,000,000. `low`: the smallest chip that is taken, one of the values below, and `high`: the most one player may bet per round, 999,999,999 for no limit; both left out for play chips. `visible`: people who don't sit there can watch. `rotation` points to the players' side. `legs`: how much further down than usual each leg reaches, 0 to 1 |
| `{type:"sit", table, key}` | Take your seat again after reconnecting |
| `{type:"join", table}` | Ask the host for a seat |
| `{type:"answer", table, player, accept}` | Host only: answer such a request |
| `{type:"leave", table}` | Give up your seat. Not the host |
| `{type:"remove", table, player}` | Host only: take away someone's seat |
| `{type:"move", table, position, rotation, legs}` | Host only |
| `{type:"bet", table, count, bets:{name:[9 counts]}}` | All your bets for this round, instead of the ones before. `count` is any whole number and comes back in the table, so you know which bets it has |
| `{type:"spin", table}` | Host only, at roulette |
| `{type:"deal", table}` | Host only, at blackjack, once someone has bet |
| `{type:"act", table, step, do}` | Blackjack, when it is your turn. `do`: `hit`, `stand`, `double` or `split`, one of those in `turn.can`. `step`: the number in `turn`, so that a late click never counts for the next decision |
| `{type:"paid", table, player, amount}` | This much of the total between the host and `player` was paid. Sent by either of the two; `player` is never the host |
| `{type:"confirm", table, player, amount, yes}` | Answer the other one's `paid`, or take back your own with `yes:false`. `amount` must be the same |
| `{type:"close", table}` | Host only |

`leave`, `remove`, `move`, `spin`, `deal` and `close` only work while the phase is `open`.

The text `ping` is answered with `pong`.

Chips are worth 1,000, 5,000, 25,000, 50,000, 100,000, 1,000,000, 10,000,000, 50,000,000 and 100,000,000. A bet is how many of each, in that order: `[2,0,0,0,1,0,0,0,0]` is 102,000. So everyone sees the chips as they were laid down.

Names of bets: one to six numbers from low to high with `-` between them (`17`, `17-20`, `0-1-2-3`), or `low`, `high`, `even`, `odd`, `red`, `black`, `dozen1` to `dozen3`, `column1` to `column3` (`column1` has the 1). At blackjack there is only `hand`.

A card is a number from 0 to 51. `card % 13` is its rank: 0 is the ace, 1 to 9 are two to ten, 10 to 12 are jack, queen and king. Then 13 each of diamonds, hearts, clubs and spades.

## From the server

| Message | Meaning |
|---|---|
| `{type:"old"}` | The add-on needs an update. The connection closes |
| `{type:"welcome"}` | With `watch`, a `table` for each one here follows |
| `{type:"seat", table, key}` | You sit at this table. Keep the key secret |
| `{type:"left", table}` | You no longer do: you left, or the host removed you |
| `{type:"asked", table}` | The host has your request |
| `{type:"unanswered", table}` | 60 seconds without a yes. It is never said why |
| `{type:"table", ...}` | A table as it is now, sent after every change. See below |
| `{type:"gone", table}` | It was closed |
| `{type:"no", about, reason}` | Your message of type `about` was refused |

### A table

`id`, `host`, `game`, `kind`, `style`, `low`, `high`, `visible`, `position`, `rotation`, `legs`, `seated` (you are the host or a player), and:

- `phase`, and `elapsed`, the milliseconds since it began:

| Phase | Lasts | |
|---|---|---|
| `open` | until the host presses Spin or Deal | Bets are taken |
| `closing` | 5 seconds. At blackjack it is skipped when the host is the only player | Bets are still taken |
| `rolling` | 13 seconds | `result` is the number, drawn when this phase began. In every other phase it is null |
| `dealing` | 0.35 seconds per card and 0.9 more | Blackjack: two cards for each player who bet, by seat, and two for the dealer |
| `playing` | 30 seconds for each decision, or 8 when that player isn't connected. Then they stand | `turn` says whose decision it is. Skipped when the dealer has a blackjack |
| `dealer` | 1.7 seconds and 0.9 for each card drawn | The hidden card is turned over, and the dealer draws up to 17 |
| `paying` | 4 seconds, 5 at blackjack | The round has been paid. At roulette the number is in `last` |

- `last`: up to 10 numbers, newest first.
- `players`: `{player, seat, bets, hands, won, chips, count}`. `seat`: 0 to 7, or 0 to 4 at blackjack, for the color and the place. `hands`: blackjack only, one or two of `{cards, bet:[9 counts], result}`. `bet` counts doubling, and `result` is null, or while paying `win`, `lose`, `push`, `bust` or `blackjack`. `won` is null except while paying: `{back, bets:[names]}`, what came back including the winning bets themselves, and which bets won. `chips` and `count` are only filled in for yourself. Everyone starts with 100,000,000 play chips. `chips` is that amount, and counts those on the table too, until the round is paid.
- `dealer`: blackjack only, `{cards, hidden}`, or null. While `hidden` is true there is a second card that nobody is told about, the host included.
- `turn`: blackjack only, `{player, hand, step, can}`, or null. `can` is only filled in for that player.
- `owed`: by player, what the host owes them. Less than 0: they owe the host. The host gets all of them, a player only their own, and others none.
- `claims`: by player, a `paid` that waits for an answer: `{by, amount}`. To the same people.
- `asks`: players who want a seat. Only to the host.

If you don't sit there and `visible` is false, `phase`, `last`, `players`, `dealer` and `turn` are always as if nothing had happened yet.

Reasons for `no`: `message` (not understood), `hello`, `table` (it doesn't exist), `seat` (you, or that player, don't sit there), `host` (only the host can, or only others can), `playing` (you already have a seat or table here), `full`, `slow` (more than 5 requests in a minute), `closed` (not in this phase), `bets` (nobody has bet), `turn` (not your turn, or not allowed), `chips` (more than you have), `limits`, `amount` (not what is owed or was claimed), `claim` (answer the other one's first), `ask` (that request is over).

A connection is closed when it sends more than 10 messages in a second (4008) or one that is too long (4009). A player who has been away for 5 minutes loses the seat, but not the total: it is there again when they come back to the same table. A table closes when its host has been away for 5 minutes. A round that has started is finished first.
