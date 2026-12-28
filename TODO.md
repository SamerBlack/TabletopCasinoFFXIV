# Tabletop Casino: to-do

## Test in game
- [x] `/casino` opens the window, and isn't taken by another add-on
- [ ] Switching the add-on off and on again in `/xlplugins` gives no error

## Test in game: towers without a limit
- [ ] Bet 1K chips and press **Repeat** many times, round after round, past 1000 chips on one spot. The tower goes on into the sky (or through the ceiling, unseen)
- [ ] Look up along it: no clear seam where the single chips become a plain column, and no lag, also for others nearby

## Test in game: blackjack
Needs the practice server: double-click `Practice server.cmd`.

- [ ] **Open a table**: choose **Blackjack**, then play chips. A half-round table appears in front of you, with you on the players' side
- [ ] Both designs look right by day, at night and indoors. The print on the cloth and the cards don't flicker when the camera moves
- [ ] The table stands well on a slope, with all four legs on the ground
- [ ] Click your golden circle to bet, right-click to take a chip away, then **DEAL**. Alone there is no waiting for last bets
- [ ] Cards slide out of the box one after the other and turn over. The dealer's second card stays face down until everyone has played
- [ ] Your ranks can be read on the 3D table from where you stand
- [ ] **HIT**, **STAND**, **DOUBLE** and **SPLIT** work, with golden light around your hand and a bar for the 30 seconds. When the time is up, you stand
- [ ] Splitting a pair makes two hands with their own chips and results
- [ ] The total next to a hand never changes before the card lies there
- [ ] At the end: chips of losers disappear, winners get theirs next to their bet, a blackjack gets one and a half times the bet, and the cards slide to the tray at the left
- [ ] Let two practice guests ask for a seat. They play by themselves, and their results are right
- [ ] For gil: **Let practice guests open a table in front of me**, watch, then ask for a seat. Totals and **Paid** work as at roulette
- [ ] The sign above the table shows the dealer's cards and each hand in the color of its chips, without names
- [ ] Listen for varied slides and flips during the deal and on **HIT**. The hidden card flips only when revealed. Listen for one slide as the cards go into the tray.
- [ ] With practice guests, check that the two notes play once when play passes to you. They should stay quiet after **HIT**, on guests' turns, during dealer play and while watching another table.
- [ ] Roulette still works as before, and the game runs as smoothly near a table

## Test in game: the new window
- [ ] The window shows the real table from above, a few seconds after the add-on starts. Until then it shows the simple field
- [ ] Left click lays a chip down, right click takes one away at once, without a question: the kind you have in hand, or else the one on top
- [ ] Right click doesn't also turn the camera or do anything else in the game
- [ ] Undo brings back a chip that was taken away
- [ ] On **SPIN** the picture shows the whole table, moves in on the wheel before the ball drops, and goes back to the numbers with the winner in golden light
- [ ] Colors are neither washed out nor see-through, and the text fits at your own interface size
- [ ] The game runs as smoothly with the window open as before

## Test in game: plaques at the high roller table
- [ ] Seven to choose from: 25K, 50K, 100K and 1M chips, then plaques for 10M (emerald), 50M (ruby) and 100M (mother-of-pearl with a diamond in each corner)
- [ ] They fit in a row in the window, and their values are easy to read
- [ ] On the 3D table they glitter when the camera moves, stand straight on each other, and chips stand on top of them
- [ ] The colored disc under a plaque still shows whose it is
- [ ] With play chips everyone starts with 1,000,000,000 at this table, and still with 100,000,000 at the normal one
- [ ] The normal table has no plaques

## Test in game: the premium look
- [ ] Chips: striped edge with thin gold strips, and on top a card suit between the stripes, a ring of pearls and the value. The 50K chip is all gold, the 1M chip is black with gold letters
- [ ] The window's chips have the same dark middle with a gold ring, and their values are easy to read
- [ ] Gold lines on the cloth shine when the camera moves, and don't flicker
- [ ] Below the numbers it says **ROULETTE** in gold, or **HIGH ROLLER** at the other table
- [ ] The wheel has gold diamonds on its slope, round gold ends on its handles and gold rings around the numbers
- [ ] Panels in the sides: light wood at the normal table, black marble with gold veins at the high roller table
- [ ] The game runs as smoothly near the table as before

## Test in game: chips with values
- [ ] Six chips to choose from, each with its value on it: 1K red, 5K blue, 25K green, 50K gold, 100K purple, 1M black with gold letters
- [ ] Clicking the same spot again and again builds a tower, in the window's amount and on the 3D table. It never swaps small chips for a larger one
- [ ] The values on the 3D chips can be read with the camera close by
- [ ] The colored disc under the chips, and the ring in the window, make clear whose chips they are
- [ ] Opening for gil: **Smallest chip** and **Most per player in one round** only offer the chip values, and **No limit** warns
- [ ] Frames per second with a few high towers

## Test in game: high roller table and sounds
- [ ] **High roller table**: blue velvet, black and gold, cream padded edge, and **HIGH ROLLER** in gold on the cloth
- [ ] It looks right by day, at night and indoors, and the velvet and padding don't flicker when the camera moves
- [ ] No chips under 25K
- [ ] Practice guests also open a high roller table when that is chosen
- [ ] Choosing a chip, putting it on cloth, putting it on another chip and taking it back all sound different
- [ ] Repeat each chip action over several rounds. The same recording should never play twice in a row for that action, even with other actions between.
- [ ] Listen for the last-bets bell. The roll should start on release, loop without a gap or click eight seconds later and stop as the ball leaves the rim.
- [ ] Listen for the ticks at the gold pieces, five bounces and one final pocket sound. Walk up mid-spin and check that the sound follows the ball.
- [ ] The spin takes 13 seconds. The ball slows down to a crawl before it drops, and hops five times. Exciting, or too long?
- [ ] After the spin: the rake for losing chips, a payout when someone wins, and a short tune when I win
- [ ] Someone asks for a seat: two knocks
- [ ] Sounds come from the table's side when the camera turns, and fade when walking away
- [ ] **Settings**: volume, off, and other people's tables. Muting the game, or its sound effects, mutes the table too
- [ ] Switching the add-on off during a spin stops the sound, without an error

## Test in game: gil tables, alone with practice guests
Needs the practice server: double-click `Practice server.cmd`.

Watching and joining (**Let practice guests open a table in front of me**):
- [ ] A table appears with a sign above it, and a guest bets on it every round
- [ ] The sign is easy to read, at a good height, and disappears further away
- [ ] The table is listed under **Tables nearby**. **Ask for a seat** only works after ticking that bets are on trust
- [ ] After sitting down, the disc under my chips has another color than the guest's, in the window and on the 3D table
- [ ] After a round, the total with the bank is right. **Paid** settles it, also in parts
- [ ] **Leave** with a total warns first, and **Unpaid** keeps it. **Cross off** removes it

Being the bank (**Gil**, **Open a roulette table in front of me**):
- [ ] The window shows the most I could lose, and that bets are on trust
- [ ] **Let a practice guest ask for a seat**, then close the window: it opens again with the request
- [ ] **Accept**, wait for the bets, **Spin**: the guest's total is right
- [ ] **Guests say they paid**: I am asked whether that is right. **No** and **Yes** both do what they say
- [ ] **Remove**, and **Close table** with an open total
- [ ] With three guests: colors, chips on each other, and everything fits in the window
- [ ] **Settings**: other people's tables and signs can be switched off

Only with a second person (both with the practice server switched off):
- [ ] Someone nearby sees the table, joins, and both see the same total
- [ ] Walking away, teleporting and crashing during a round
- [ ] A declined and an ignored request look the same

## Test in game: roulette with play chips
Needs the practice server: double-click `Practice server.cmd`.
- [ ] Settings has "Use the practice server on this PC", and switching it changes the server
- [ ] Without the server the window says how to start it, and connects by itself within a few seconds
- [ ] **Open a roulette table in front of me**: the table appears, and the window shows the field
- [ ] The field is easy to read, also when the window is made smaller or larger
- [ ] Moving the mouse over the field lights up the numbers of the bet, and says what it pays
- [ ] Clicking a number, a line, a corner and the lower edge puts chips there, in the window and on the 3D table
- [ ] **Undo**, **Clear** and **Repeat**
- [ ] **Spin**: 5 seconds for last bets, the ball rolls, and the window names the number only once the ball lies still
- [ ] Ball, lit number and result agree, losing chips go away, and the chips left are right
- [ ] Switch the add-on off and on during a spin: the table and bets are still there
- [ ] Teleport away and back within 5 minutes: the table is there again
- [ ] **Move it in front of me** and **Close table**

## Test in game: 3D roulette table
- [ ] The table stands on the ground, the wheel at your right hand, and it looks solid
- [ ] Walk around it: from the other side the numbers read normally, with the wheel at your left
- [ ] The height feels right next to your character, now that the legs are half as long
- [ ] Materials up close: threads and faint card suits in the felt, grain and a gold seam in the leather, lamps mirrored in the wood and gold
- [ ] Turn and zoom the camera slowly: felt, leather and gold don't flicker or crawl
- [ ] The premium look: shiny dark wood, soft black edge, gold lines, and the bank's chips at the dealer's side
- [ ] The ball rolls against the wheel, hops and stops at the number the window shows
- [ ] The wheel and ball move smoothly
- [ ] The numbers on cloth and wheel are easy to read, and don't flicker from further away
- [ ] Your character, other players and walls hide it. Map, inventory and hotbars stay on top
- [ ] At night and in dark rooms the table is darker too
- [ ] On a slope: the table is level and the legs reach the ground. On steep ground or close to a wall the window says what is wrong
- [ ] **Close table** makes it fade away
- [ ] It hides in combat, cutscenes and group pose
- [ ] Turn the add-on off and on during a spin: no crash
- [ ] Frames per second with and without the table
