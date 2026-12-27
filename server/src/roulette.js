// The rules of roulette with one zero, 37 numbers

const RED = [1, 3, 5, 7, 9, 12, 14, 16, 18, 19, 21, 23, 25, 27, 30, 32, 34, 36];
const range = (from, to) => Array.from({ length: to - from + 1 }, (_, i) => from + i);

function makeBets() {
  const all = range(1, 36);
  const bets = new Map([
    ["low", range(1, 18)], ["high", range(19, 36)],
    ["even", all.filter((n) => n % 2 === 0)], ["odd", all.filter((n) => n % 2 === 1)],
    ["red", RED], ["black", all.filter((n) => !RED.includes(n))],
  ]);
  for (const i of [1, 2, 3]) {
    bets.set(`dozen${i}`, range(i * 12 - 11, i * 12));
    bets.set(`column${i}`, all.filter((n) => n % 3 === i % 3));
  }
  const add = (...numbers) => bets.set(numbers.join("-"), numbers);
  add(0);
  for (const n of all) {
    const top = n % 3 === 0; // 3, 6, 9 and so on lie at the dealer's edge
    add(n);
    if (!top) add(n, n + 1);
    if (n <= 33) add(n, n + 3);
    if (!top && n <= 33) add(n, n + 1, n + 3, n + 4);
    if (n % 3 === 1) add(n, n + 1, n + 2);
    if (n % 3 === 1 && n <= 33) add(...range(n, n + 5));
  }
  for (const n of [1, 2, 3]) add(0, n);
  add(0, 1, 2);
  add(0, 2, 3);
  add(0, 1, 2, 3);
  return bets;
}

export const BETS = makeBets();

// The chips there are. A bet is how many of each, in this order.
export const VALUES = [1000, 5000, 25_000, 50_000, 100_000, 1_000_000, 10_000_000, 50_000_000, 100_000_000];
export const worth = (chips) => chips.reduce((sum, count, i) => sum + count * VALUES[i], 0);

// Every number is equally likely: 222 is six times 37, and the few bytes from there on are thrown away
export function draw() {
  for (;;) {
    const [byte] = crypto.getRandomValues(new Uint8Array(1));
    if (byte < 222) return byte % 37;
  }
}

// bets: name and amount. back: what the player gets, with the winning bets themselves in it. A bet on one number pays 35 to 1, on two 17 to 1, and so on.
export function settle(bets, number) {
  const won = Object.keys(bets).filter((name) => BETS.get(name).includes(number));
  return { back: won.reduce((sum, name) => sum + bets[name] * (36 / BETS.get(name).length), 0), bets: won };
}
