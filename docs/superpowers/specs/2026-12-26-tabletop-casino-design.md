# Tabletop Casino: design

**Status: approved on 2026-12-26.**

An FFXIV add-on for playing roulette and blackjack with other players at 3D tables in the game world. Players can bet gil on trust, and anyone nearby with the add-on can watch.

Items marked **(my call)** were not discussed. Change any of them.

## Why

A casino night in FFXIV normally runs on chat and dice rolls. Here there is a real table, a wheel that turns, and a bank that can't cheat.

"For casino nights with friends or at venues" is my reading. Correct it if it's wrong.

**It works if:** a host opens a table and a friend places a first bet within a minute, everyone agrees on who owes what, and a passer-by can follow the game without clicking.

**It fails if:**
- anyone, the host included, can predict or change a result
- the window, the 3D table and the debts ever disagree
- someone thinks the add-on guarantees payment
- it crashes the game or gets in the way of normal play

## What you decided

- Blackjack and roulette, between players in game.
- Bets in gil, on trust. The add-on keeps the record, and players pay each other by trade.
- 3D tables in the world that people with the add-on see live.
- A player is the bank at a gil table.

## The risk with Square Enix

Checked on 2026-12-26:

- The User Agreement (3.6) forbids "illegal activities" and names gambling as an example. It doesn't say whether betting gil counts.
- The Prohibited Activities list says fraud often comes from broken agreements about trading, loot or betting. Not paying can therefore be reported and punished.
- Third-party tools are forbidden in general. That goes for every add-on.
- Dalamud's rules don't mention gambling. They forbid harming Square Enix's "monetary interests", and are written for its official list, which we don't use.
- I found no official statement that player casinos are allowed.

There is a risk to the accounts of people who use this, and it can't be ruled out. Whether to release it to others is decided separately, at step 6.

## What it does

### Opening a table

1. Type `/casino` and press **Open a table**.
2. Choose the game, and **Gil** or **Play chips**. For gil, set the lowest bet and the most one player may bet per round.
3. The window shows the most you could lose in one round if every seat is taken.
4. The table appears in front of you. If the ground isn't level or there is no room, the window says so.

One table per host. Nobody is made to sit or move: people stand around it. **(my call)**

**Play chips** is for practice. The bank is "the House", the one who opened the table can play too, everyone starts with 100,000,000 in chips (1,000,000,000 at the high roller table), and nobody owes anything. **(my call)**

### Joining

1. Someone with the add-on walks up and presses **Join** in `/casino`. Before that they see the host, the limits and whether spectators can watch.
2. At a gil table the window says: "Bets are on trust. The add-on can't make anyone pay." They tick that they understand.
3. The host sees the request and accepts or declines. Betting on trust is only sensible if both agree to it. **(my call)**
4. A declined and an ignored request look the same, and both run out after 60 seconds.

Up to 8 players at roulette and 5 at blackjack. The host can remove a player between rounds. **(my call)**

### Roulette

```
+- Roulette: Alice's table ---------------------------+
| Place your bets        Last: 17  4  0  32  11       |
| +--+----------------------------------------+-----+ |
| |  | 3  6  9 12 15 18 21 24 27 30 33 36     | 2:1 | |
| |0 | 2  5  8 11 14 17 20 23 26 29 32 35     | 2:1 | |
| |  | 1  4  7 10 13 16 19 22 25 28 31 34     | 2:1 | |
| +--+----------------------------------------+-----+ |
|    | 1st 12 | 2nd 12 | 3rd 12 |                    |
|    | 1-18 | Even | Red | Black | Odd | 19-36 |      |
| (1K) (5K) (25K) (50K) (100K) (1M) [Undo] [Clear] [Repeat]   |
| Your bets: 30,000 gil     You owe Alice 250,000     |
+-----------------------------------------------------+
```

- One zero, 37 numbers, as in Europe. **(my call)**
- Click a number, a line between numbers or a corner, as on a real table. All the usual bets work.

| Bet | Pays |
|---|---|
| One number | 35 to 1 |
| Two numbers | 17 to 1 |
| Three numbers | 11 to 1 |
| Four numbers | 8 to 1 |
| Six numbers | 5 to 1 |
| Dozen or column | 2 to 1 |
| Red, black, odd, even, 1-18, 19-36 | 1 to 1 |

- On zero, the last two rows of the table above lose.
- The host presses **Spin**. Everyone has 5 more seconds to bet, then bets are closed. **(my call)**
- The wheel turns for about 13 seconds. Winnings show when the ball has landed.

### Blackjack

- Players bet, then the host presses **Deal**. The host makes no other choices: the server plays the dealer's hand by fixed rules, so a host can't favour anyone.
- Rules **(my call)**: six decks, shuffled fresh every round. The dealer stands on every 17. Blackjack pays 3 to 2, rounded down to whole gil. Double on the first two cards. Split once, with one card each on split aces. No insurance and no surrender.
- With an ace or ten showing, the dealer checks for blackjack before anyone plays.
- Each player has 30 seconds per decision, then stands automatically.
- Player cards are face up. The dealer's second card is face down, and nobody's add-on receives it until it is turned over. That includes the host's.
- Doubling and splitting may go above the bet limit, so the "most you could lose" number counts them.

### Who owes whom

- One running total between each player and the host, never between two players.
- Only those two see it. Other players and spectators see the chips on the table and the results, but no totals.
- To pay, trade as usual in game. Then either of them presses **Paid** and enters the amount, with the full amount filled in. The other confirms it, and the total goes down. Part payments work.
- The add-on never opens a trade, moves gil or checks a trade.
- Each of the two add-ons also saves its own copy on its own PC after every round. After the table closes, unpaid totals stay in the **Unpaid** list, where each crosses off their own copy. **(my call)**
- Closing a table with unpaid totals warns the host first.
- A sentence next to every total says that payment is on trust.

### The table in the world

- Roulette: a low table, 0.54 yalms high (the legs were halved after the first look in game), with a padded black edge, dark wood and gold. It has the betting field, chips, and a wheel with a ball. Blackjack: a half-round table with cards and chips. **(my call)**
- Chips have a color per value, with the value on them: 1K red, 5K blue, 25K green, 50K gold, 100K purple, 1M black with gold letters. The high roller table also has plaques: 10M emerald, 50M ruby, 100M mother-of-pearl with diamonds. A disc under them in the player's color says whose they are.
- Characters and walls hide the table, and game menus stay on top, as with the chess board.
- It is for looking only. You play in the window.

### Spectators

- Anyone nearby with the add-on sees the table, chips, cards, wheel and results, with nothing to click.
- Within 15 yalms a sign floats above it: the host, the limits, what is happening, and the last numbers or the hands.
- The host decides whether spectators can watch. People see that before they join. **(my call)**

### When someone leaves

- **A player disconnects:** their bets stand. At blackjack they stand automatically. The seat is kept for 5 minutes.
- **The host disconnects:** a round that has started finishes by itself, because the server runs it. Bets not yet started go back. After 5 minutes the table closes.
- **A player leaves owing gil:** the total stays, and is there again if they come back.

### Settings

- Show other people's tables, and show signs
- Sound volume

Tables are hidden in combat, cutscenes and group pose. Nothing runs in PvP. In duties only your own party is included, as in Tabletop Chess.

## Privacy

- The server gets scrambled ids for characters and places, never plain names. It also holds the bets and totals while a table is open, and deletes them when it closes.
- Names shown at a table come from characters your own game can see.
- The **Unpaid** list on your own PC contains the other person's name, because otherwise you couldn't find them. It isn't sent anywhere.
- Nobody is shown as having the add-on unless they opened or joined a table themselves.
- The server can't prove who a character is. The host's add-on only shows a request when that character really stands nearby. Each seat has a secret key, so nobody can take over someone else's.

## How it is built

A new project, `TabletopCasinoFFXIV`, next to the others, made with the add-on script. Internal name `TabletopCasino`, command `/casino`.

- **`Core/`**, without game code and with tests: connection, table state, where a click on the roulette field bets, shapes, animation, the unpaid list.
- **Windows and the world:** as in Tabletop Chess, with its way of drawing, hiding behind things and reading the ground.
- **Server:** its own Cloudflare Worker, one Durable Object per place. It is the only referee: it checks bets, draws numbers and cards, plays the dealer and works out the totals. The add-on contains no payout rules.
- **Chance:** from the server's cryptographic random numbers, without favouring any number. A result is drawn only after bets are closed. The add-on gets it then, so that the wheel can stop on it.
- **Saved after every change,** so a server restart loses nothing.
- **Limits** on message size and speed, tables, players and bets. Bets are whole gil and at most 999,999,999.
- **Art and sound:** tables, wheel, chips and cards are our own work. Sounds are CC0 recordings, with their source written down.

## Approaches considered

| | For | Against |
|---|---|---|
| **New add-on, copying the 3D and server parts from Tabletop Chess (my pick)** | Chess can't break. Each add-on is released on its own | A fix to shared parts has to be made twice |
| Add it to Tabletop Chess | Least new code | Chess players would get a gambling add-on, with its risk |
| A shared library for both | Every fix once | Means rebuilding Tabletop Chess, which is already released |

| Bank | For | Against |
|---|---|---|
| **A player hosts (your choice)** | Gil bets work, with one clear total per player | The host needs enough gil |
| Play chips only | No gil risk | No wager system |

## Order of work

After each step you try it in game.

1. **Empty add-on** that loads and opens a window.
2. **3D roulette table** in front of you, with a turning wheel and ball. No server.
3. **Roulette with play chips**, with a server on your PC. You can test this alone.
4. **Gil tables:** joining, totals, **Paid**, spectators. For testing with a second person the server has to go online, which only happens when you say so.
5. **Blackjack**, first with play chips, then gil.
6. **Release**, only if you decide to after weighing the risk above.

## Testing

- **Automatic:** every roulette payout, blackjack hands and rules, fair spread of random results, totals always adding up to zero, refused bets, late bets, reconnecting, and that the dealer's hidden card is never sent early.
- **In game, by you:** everything visual. Step 4 needs a second person, and is best with a third as spectator.

## Not in version 1

Poker and other games, credit limits, betting between players, side bets, tips, game history, playing by clicking on the 3D table, profile pictures, showing in OBS, and any use of real money.

## Left to the builder

Message format, exact sizes and colors, chip values, animation details, and server limits.

To check while building: how much gil fits in one trade, so the window can say how many trades a payment takes.
