// The rules of blackjack, without anything about connections. A card is a number from 0 to 51:
// card % 13 is its rank (0 ace, 1 to 9 for two to ten, then jack, queen, king), and a suit is 13 cards.
// A hand at a table: { cards, bet: chips as in roulette.js, done, result }
import { worth } from "./roulette.js";

export const SPOT = "hand"; // the name of the only bet
const DECKS = 6;

// How many of each card are left. The next card is only drawn when it is needed, so nobody can find it out before.
export const newShoe = () => Array(52).fill(DECKS);

export function drawCard(shoe) {
  const left = shoe.reduce((sum, count) => sum + count, 0);
  // Every card is equally likely: numbers from the last, incomplete round are thrown away
  const fair = 65536 - 65536 % left;
  let [n] = crypto.getRandomValues(new Uint16Array(1));
  while (n >= fair) [n] = crypto.getRandomValues(new Uint16Array(1));
  n %= left;
  const card = shoe.findIndex((count) => (n -= count) < 0);
  shoe[card]--;
  return card;
}

const value = (card) => Math.min(card % 13 + 1, 10);

export function total(cards) {
  const sum = cards.reduce((all, card) => all + value(card), 0);
  return sum <= 11 && cards.some((card) => value(card) === 1) ? sum + 10 : sum; // one ace may count 11
}

const natural = (cards) => cards.length === 2 && total(cards) === 21;
const isBlackjack = (player, hand) => player.hands.length === 1 && natural(hand.cards); // not after a split
const checkDone = (hand) => { if (total(hand.cards) >= 21) hand.done = true; };
const newHand = (cards, bet) => ({ cards, bet, done: false, result: null });

export const bySeat = (table) => Object.entries(table.players).sort(([, a], [, b]) => a.seat - b.seat);
export const staked = (player) => player.hands.reduce((sum, hand) => sum + worth(hand.bet), 0);

// Two cards for everyone who has bet. The dealer's second one is face down.
export function deal(table, draw = drawCard) {
  table.shoe = newShoe();
  table.dealer = [];
  table.shown = false;
  const playing = bySeat(table).map(([, p]) => p).filter((p) => p.bets[SPOT]);
  for (const p of playing) p.hands = [newHand([], p.bets[SPOT])];
  for (let round = 0; round < 2; round++) {
    for (const p of playing) p.hands[0].cards.push(draw(table.shoe));
    table.dealer.push(draw(table.shoe));
  }
  for (const p of playing) checkDone(p.hands[0]);
}

export const dealerHasBlackjack = (table) => natural(table.dealer);

// Whose decision comes next. False when nobody has one left. step: so that a late click can't count for the next decision
export function nextTurn(table) {
  for (const [player, p] of bySeat(table)) {
    const hand = p.hands.findIndex((h) => !h.done);
    if (hand < 0) continue;
    table.turn = { player, hand, step: ++table.steps };
    return true;
  }
  table.turn = null;
  return false;
}

// What the one whose turn it is may do. With play chips they need enough of them. Gil bets may go above the limit this way.
export function can(table) {
  const player = table.players[table.turn.player], hand = player.hands[table.turn.hand];
  const enough = table.kind === "gil" || staked(player) + worth(hand.bet) <= player.chips;
  const list = ["hit", "stand"];
  if (hand.cards.length === 2 && enough) {
    list.push("double");
    if (player.hands.length === 1 && value(hand.cards[0]) === value(hand.cards[1])) list.push("split");
  }
  return list;
}

export function act(table, what, draw = drawCard) {
  const player = table.players[table.turn.player], hand = player.hands[table.turn.hand];
  if (what === "stand") hand.done = true;
  else if (what === "split") {
    const [first, second] = hand.cards;
    player.hands = [first, second].map((card) => newHand([card, draw(table.shoe)], hand.bet));
    for (const h of player.hands) {
      checkDone(h);
      if (value(first) === 1) h.done = true; // one card each on aces
    }
  } else {
    if (what === "double") {
      hand.bet = hand.bet.map((count) => count * 2);
      hand.done = true;
    }
    hand.cards.push(draw(table.shoe));
    checkDone(hand);
  }
}

// Turns over the hidden card and draws up to 17, unless that can't change anything any more. Returns how many were drawn.
export function playDealer(table, draw = drawCard) {
  table.shown = true;
  const open = Object.values(table.players).some((p) => p.hands.some((h) => total(h.cards) <= 21 && !isBlackjack(p, h)));
  while (open && total(table.dealer) < 17) table.dealer.push(draw(table.shoe));
  return table.dealer.length - 2;
}

// Writes down how each hand ended, and returns what the player gets back, with their own bets in it
export function settle(player, dealer) {
  const theirs = total(dealer);
  let back = 0;
  for (const hand of player.hands) {
    const bet = worth(hand.bet), mine = total(hand.cards);
    if (mine > 21) hand.result = "bust";
    else if (isBlackjack(player, hand)) hand.result = natural(dealer) ? "push" : "blackjack";
    else if (natural(dealer)) hand.result = "lose";
    else hand.result = theirs > 21 || mine > theirs ? "win" : mine === theirs ? "push" : "lose";
    back += { bust: 0, lose: 0, push: bet, win: 2 * bet, blackjack: bet + Math.floor(bet * 3 / 2) }[hand.result];
  }
  return back;
}
