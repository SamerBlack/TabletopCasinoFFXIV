import assert from "node:assert/strict";
import { test } from "node:test";
import { BETS, draw, settle } from "../src/roulette.js";

test("all the usual bets, and no others", () => {
  const bySize = {};
  for (const [name, numbers] of BETS) {
    assert.equal(new Set(numbers).size, numbers.length, name);
    assert.ok(numbers.every((n) => Number.isInteger(n) && n >= 0 && n <= 36), name);
    if (/^\d/.test(name)) assert.equal(name, [...numbers].sort((a, b) => a - b).join("-"));
    bySize[numbers.length] = (bySize[numbers.length] ?? 0) + 1;
  }
  assert.deepEqual(bySize, { 1: 37, 2: 60, 3: 14, 4: 23, 6: 11, 12: 6, 18: 6 });
  for (const name of ["17-20", "17-18", "1-2-3", "0-1-2", "17-18-20-21", "31-32-33-34-35-36"]) assert.ok(BETS.has(name), name);
  for (const name of ["3-4", "36-37", "0-4", "34-37", "0-1-3", "3-4-6-7"]) assert.ok(!BETS.has(name), name);
});

test("what each bet pays", () => {
  const pays = { 1: 35, 2: 17, 3: 11, 4: 8, 6: 5, 12: 2, 18: 1 };
  for (const [name, numbers] of BETS)
    for (let n = 0; n <= 36; n++) {
      const { back, bets } = settle({ [name]: 10 }, n);
      assert.equal(back, numbers.includes(n) ? 10 + 10 * pays[numbers.length] : 0, `${name} on ${n}`);
      assert.deepEqual(bets, numbers.includes(n) ? [name] : []);
    }
});

test("zero loses all outside bets, and several bets add up", () => {
  const outside = Object.fromEntries([...BETS].filter(([, numbers]) => numbers.length >= 12).map(([name]) => [name, 10]));
  assert.equal(settle(outside, 0).back, 0);
  assert.deepEqual(settle({ 17: 10, black: 100, red: 100, "17-20": 5 }, 17), { back: 360 + 200 + 90, bets: ["17", "black", "17-20"] });
});

test("one of each is worth what the house keeps", () => {
  // Betting on every number brings back 36 of 37 chips, whatever comes up
  const all = Object.fromEntries(Array.from({ length: 37 }, (_, n) => [n, 1]));
  for (let n = 0; n <= 36; n++) assert.equal(settle(all, n).back, 36);
});

test("no number comes up more often than the others", () => {
  const rounds = 370_000, seen = Array(37).fill(0);
  for (let i = 0; i < rounds; i++) seen[draw()]++;
  const expected = rounds / 37;
  const difference = seen.reduce((sum, n) => sum + (n - expected) ** 2 / expected, 0);
  assert.ok(difference < 90, `chi-squared ${difference}`); // a fair wheel gets there less than once in 100,000 runs
});
