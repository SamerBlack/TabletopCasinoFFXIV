# Gil tables: plan

**Goal:** open a table for gil or play chips that others nearby can join and watch, with a running total between host and player that both settle by trade and **Paid**.

**Spec:** `docs/superpowers/specs/2026-12-26-tabletop-casino-design.md`, step 4 of the order of work. The server stays on this PC until the user says otherwise.

## Decisions

- The server sends each person their own view of a table. Totals and payments go to the host and the player they are about, requests only to the host, play chips only to their owner.
- A table that spectators can't watch is still sent, without bets, numbers and players, so that people can find it and ask to join. It isn't drawn in the world for them.
- Closing, leaving and removing a player only work between rounds. Otherwise a host could see the number and close the table before paying.
- A payment is a fixed change to the total. It is confirmed with its amount, so nobody confirms something else than they saw, and rounds played in between don't matter.
- Messages changed, so the version is 2.
- For testing alone: practice guests, who are second connections from the same add-on, only with the server on this PC.
- The sign above a table is drawn flat over the game, so walls and menus don't hide it. It can be switched off.

## Tasks

1. **Server:** kinds and limits, joining (60 seconds, the same silence for declined and ignored), totals, payments, leaving, removing, 5 minutes away for players too, spectators. Tests for each, and that totals add up with what was won.
2. **Core:** `RouletteTable` with other tables, requests, totals and payments; `UnpaidList`; chips of several players on one spot stand on each other.
3. **World:** every table nearby, and signs.
4. **Window:** open form, tables nearby with Join and the trust notice, host's and player's controls, Unpaid, settings.
5. **Practice guests:** one that joins my table, and a pair that open one I can watch and join.

## Easy to get wrong
- A requester who walks away or disconnects before the answer.
- Someone who asks from far away or as somebody else: the host's add-on hides requests from characters that aren't in sight.
- Leaving with a total and coming back: it is there again.
- Closing a table with totals: a warning first, and the Unpaid list keeps them.
- Both press **Paid** at the same time: the first one counts, and the other sees it to confirm.
