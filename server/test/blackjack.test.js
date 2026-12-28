import assert from "node:assert/strict";
import { after, before, describe, test } from "node:test";
import { act, can, deal, dealerHasBlackjack, drawCard, newShoe, nextTurn, playDealer, settle, staked, total } from "../src/blackjack.js";
import { CHIPS, GIL, connect, newGilTable, newId, newTable, pile, rest } from "./players.js";
import { start } from "./start.js";

const RANKS = ["A", "2", "3", "4", "5", "6", "7", "8", "9", "10", "J", "Q", "K"];
const card = (name) => RANKS.indexOf(name);
const cards = (names) => names.split(" ").map(card);
const BET = 1000;

// Players with one bet each, and the cards in the order in which they are drawn
function table(names, players = 1, kind = "chips", chips = 100_000) {
  const next = cards(names);
  const t = { kind, steps: 0, players: Object.fromEntries([...Array(players).keys()].map((seat) => [`p${seat}`, { seat, chips, bets: { hand: pile(BET) }, hands: [] }])) };
  t.draw = () => { assert.ok(next.length, "more cards than expected"); return next.shift(); };
  deal(t, t.draw);
  nextTurn(t);
  t.do = (what) => { assert.ok(can(t).includes(what), what); act(t, what, t.draw); return nextTurn(t); };
  t.end = () => { playDealer(t, t.draw); assert.equal(next.length, 0); return Object.values(t.players).map((p) => [settle(p, t.dealer), p.hands.map((h) => h.result).join()]); };
  return t;
}

describe("rules", () => {
  test("totals", () => {
    for (const [hand, sum] of [["A K", 21], ["A A", 12], ["A 6", 17], ["A 6 10", 17], ["A A 9", 21], ["K Q 2", 22], ["A A A A 7 10", 21], ["5 5 J A", 21]])
      assert.equal(total(cards(hand)), sum, hand);
    assert.equal(total([12, 25, 51, 13]), 31); // other suits
  });

  // The cards come as: player, dealer, player, dealer (hidden), and then as they are drawn
  test("how a hand can end", () => {
    const stand = (names) => { const t = table(names); while (t.turn) t.do("stand"); return t.end()[0]; };
    assert.deepEqual(stand("10 9 9 9"), [2000, "win"]);
    assert.deepEqual(stand("10 9 8 10"), [0, "lose"]);
    assert.deepEqual(stand("10 9 9 K"), [1000, "push"]);
    assert.deepEqual(stand("10 6 2 10 10"), [2000, "win"]); // the dealer goes over
    assert.deepEqual(stand("10 6 9 A"), [2000, "win"]); // and stands on ace and six
    assert.deepEqual(stand("10 2 9 3 K 5"), [0, "lose"]); // 20
    assert.deepEqual(stand("A 9 K 10"), [2500, "blackjack"]);
    assert.deepEqual(stand("A A K K"), [1000, "push"]);
    assert.deepEqual(stand("A 5 K 6"), [2500, "blackjack"]); // the dealer draws nothing, it can't change anything
  });

  test("a dealer's blackjack ends the round", () => {
    for (const names of ["10 A 9 K", "10 K 9 A"]) {
      const t = table(names);
      assert.ok(dealerHasBlackjack(t));
      assert.deepEqual(t.end(), [[0, "lose"]]);
    }
    const t = table("7 7 4 9 10 5"); // 21 with three cards isn't one
    t.do("hit");
    assert.equal(t.turn, null); // and there is nothing left to decide
    assert.deepEqual(t.end(), [[1000, "push"]]);
  });

  test("hit, bust and double", () => {
    let t = table("10 10 5 7 K");
    assert.equal(t.do("hit"), false);
    assert.deepEqual(t.end(), [[0, "bust"]]);
    t = table("6 10 5 7 K");
    assert.equal(t.do("double"), false);
    assert.equal(staked(t.players.p0), 2000);
    assert.deepEqual(t.end(), [[4000, "win"]]);
    t = table("6 10 4 7 2 3");
    t.do("hit");
    assert.deepEqual(can(t), ["hit", "stand"]);
    t.do("hit");
    t.do("stand");
    assert.deepEqual(t.end(), [[0, "lose"]]);
    t = table("K 10 6 6 A 5"); // 17 with a soft ace turned hard, dealer 21
    t.do("hit");
    t.do("stand");
    assert.deepEqual(t.end(), [[0, "lose"]]);
  });

  test("split", () => {
    let t = table("8 10 8 7 3 K 10 5");
    assert.deepEqual(can(t), ["hit", "stand", "double", "split"]);
    t.do("split"); // 8 3 and 8 K
    assert.deepEqual([t.turn.hand, can(t)], [0, ["hit", "stand", "double"]]);
    t.do("double"); // 21
    assert.equal(t.turn.hand, 1);
    t.do("hit"); // 23
    assert.deepEqual(t.end(), [[4000, "win,bust"]]);
    assert.equal(staked(t.players.p0), 3000);

    t = table("A 10 A 7 K 5"); // one card each on aces, and 21 is no blackjack
    assert.equal(t.do("split"), false);
    assert.deepEqual(t.end(), [[2000, "win,lose"]]);
    t = table("K 10 Q 7 K Q"); // any two that count ten, but only once
    t.do("split");
    assert.deepEqual(can(t), ["hit", "stand", "double"]);
    assert.deepEqual(can(table("9 10 10 7")), ["hit", "stand", "double"]);
  });

  test("doubling and splitting need chips, but gil may go above the limit", () => {
    assert.deepEqual(can(table("8 10 8 7", 1, "chips", 1999)), ["hit", "stand"]);
    assert.equal(can(table("8 10 8 7", 1, "gil", 0)).length, 4);
  });

  test("one after the other, by seat", () => {
    const t = table("10 A 5 10 9 K 6 6 K 4", 3); // 19, blackjack, 11. Dealer 10 and 6
    assert.equal(t.players.p1.hands[0].done, true);
    assert.deepEqual([t.turn.player, t.turn.step], ["p0", 1]);
    t.do("stand");
    assert.deepEqual([t.turn.player, t.turn.step], ["p2", 2]);
    t.do("hit");
    assert.equal(t.turn, null);
    assert.deepEqual(t.end(), [[0, "lose"], [2500, "blackjack"], [2000, "win"]]);
  });

  test("every card is equally likely, and there are six of each", () => {
    const shoe = newShoe(), seen = Array(52).fill(0);
    for (let i = 0; i < 312; i++) seen[drawCard(shoe)]++;
    assert.deepEqual(seen, Array(52).fill(6));
    const counts = Array(52).fill(0), draws = 104_000;
    for (let i = 0; i < draws; i++) counts[drawCard(newShoe())]++;
    const off = counts.reduce((sum, n) => sum + (n - draws / 52) ** 2 / (draws / 52), 0);
    assert.ok(off < 100, `${off}`); // more than this happens once in 20,000 times
  });
});

let server; // 20 seconds pass in 1
before(async () => { server = await start(20); });
after(async () => { await server?.stop(); });

const PLAY = { ...CHIPS, game: "blackjack" }, FOR_GIL = { ...GIL, game: "blackjack" };

// Plays one round for these people by simple rules, and returns everything that anyone was told
async function round(host, players) {
  await host.pace();
  host.send("deal", { table: host.table });
  const paid = Promise.all(players.map(async (p) => {
    const seen = [];
    for (;;) {
      const m = await p.until("table", (t) => t.id === host.table, 8000);
      seen.push(m);
      if (m.phase === "paying") return seen;
      if (m.turn?.player !== p.id || seen.some((s) => s !== m && s.turn?.step === m.turn.step)) continue;
      const hand = m.players.find((who) => who.player === p.id).hands[m.turn.hand];
      const what = m.turn.can.includes("split") ? "split" : m.turn.can.includes("double") && total(hand.cards) >= 9 && total(hand.cards) <= 11 ? "double" : total(hand.cards) < 17 ? "hit" : "stand";
      await p.pace();
      p.send("act", { table: host.table, step: m.turn.step, do: what });
    }
  }));
  const seen = await paid;
  const open = await players[0].until("table", (m) => m.phase === "open");
  return { seen: seen.flat(), end: seen[0].at(-1), open };
}

const results = (hands, dealer) => { const p = { hands: hands.map((h) => ({ ...h })) }; settle(p, dealer); return p.hands.map((h) => h.result); };

describe("blackjack tables", { concurrency: true }, () => {
  test("with play chips, alone: no waiting, right results, chips add up", async () => {
    const p = await newTable(server, newId(), PLAY);
    assert.deepEqual([p.first.game, p.first.dealer, p.first.turn], ["blackjack", null, null]);
    await p.no("deal", { table: p.table }, "bets");
    await p.no("spin", { table: p.table }, "message");
    await p.no("bet", { table: p.table, count: 1, bets: { red: pile(1000) } }, "message");
    let chips = 100_000_000;
    for (let i = 0; i < 6; i++) {
      await p.bet({ hand: 5000 });
      const { seen, end, open } = await round(p, [p]);
      assert.ok(!seen.some((m) => m.phase === "closing"));
      const me = end.players[0];
      assert.deepEqual(results(me.hands, end.dealer.cards), me.hands.map((h) => h.result));
      chips += me.won.back - staked(me);
      assert.deepEqual([me.chips, open.players[0].chips, open.players[0].hands, open.players[0].bets, open.dealer], [chips, chips, [], {}, null]);
    }
  });

  test("the hidden card stays hidden from everyone, and gil totals add up", async () => {
    const [host, a, b] = await newGilTable(server, 2, FOR_GIL);
    const watcher = await connect(server, host.place);
    const owed = { [a.id]: 0, [b.id]: 0 };
    for (let i = 0; i < 4; i++) {
      await a.bet({ hand: 5000 });
      await b.bet({ hand: 1000 });
      const { seen, end } = await round(host, [a, b]);
      for (const p of end.players) owed[p.player] += p.won.back - staked(p);
      const others = [...await rest(host), ...await rest(watcher)].filter((m) => m.type === "table");
      const all = [...seen, ...others];
      assert.ok(all.some((m) => m.phase === "dealing") && others.some((m) => m.dealer?.hidden));
      for (const m of all) {
        assert.ok(!["shoe", "hole", "shown", "steps"].some((secret) => secret in m));
        if (m.phase === "dealing" || m.phase === "playing") assert.deepEqual([m.dealer.cards.length, m.dealer.hidden], [1, true]);
        if (m.phase === "dealer" || m.phase === "paying") assert.ok(!m.dealer.hidden && m.dealer.cards.length >= 2);
        assert.ok(m.phase === "paying" || m.players.every((p) => p.won === null && p.hands.every((h) => h.result === null)));
      }
      assert.ok(others.every((m) => !m.turn || m.turn.can.length === 0)); // nobody else has buttons
      const last = others.filter((m) => m.host === host.id && Object.keys(m.owed).length > 0).at(-1);
      if (last) for (const id of [a.id, b.id]) assert.equal(last.owed[id] ?? 0, owed[id]);
    }
  });

  test("only on one's turn, once, and with the right step", async () => {
    const [host, a, b] = await newGilTable(server, 2, FOR_GIL);
    for (;;) {
      await a.bet({ hand: 1000 });
      await b.bet({ hand: 1000 });
      await host.pace();
      host.send("deal", { table: host.table });
      const m = await a.until("table", (t) => t.phase === "playing" || t.phase === "dealer");
      if (m.turn?.player !== a.id) { await a.until("table", (t) => t.phase === "open", 8000); continue; }
      const { step } = m.turn;
      await b.no("act", { table: a.table, step, do: "stand" }, "turn");
      await host.no("act", { table: a.table, step, do: "stand" }, "turn");
      await host.no("close", { table: a.table }, "closed");
      await a.no("leave", { table: a.table }, "closed");
      await a.no("act", { table: a.table, step: step + 1, do: "stand" }, "turn");
      await a.no("act", { table: a.table, step, do: "surrender" }, "turn");
      a.send("act", { table: a.table, step, do: "stand" });
      await a.no("act", { table: a.table, step, do: "stand" }, "turn"); // a double click
      return;
    }
  });

  test("who doesn't answer stands after 30 seconds, and sooner when they are gone", async () => {
    const p = await newTable(server, newId(), PLAY);
    const patient = async (leave) => {
      for (;;) {
        await p.bet({ hand: 1000 });
        await p.pace();
        p.send("deal", { table: p.table });
        const m = await p.until("table", (t) => t.phase === "playing" || t.phase === "dealer");
        if (m.phase === "dealer") { await p.until("table", (t) => t.phase === "open", 8000); continue; }
        const from = Date.now();
        if (leave) return p.close();
        const next = await p.until("table", (t) => t.phase === "dealer");
        assert.ok(Date.now() - from > 1300, "too early");
        assert.equal(next.players[0].hands[0].cards.length, 2);
        await p.until("table", (t) => t.phase === "open", 8000);
        return;
      }
    };
    await patient(false);
    await patient(true);
    await new Promise((ok) => setTimeout(ok, 1100)); // 22 seconds: 8 for the turn, then the dealer and the paying
    const back = await connect(server, p.place, { player: p.id });
    back.send("sit", { table: p.table, key: p.key });
    assert.notEqual((await back.until("table", (m) => m.seated)).phase, "playing");
  });

  test("five seats", async () => {
    const [host] = await newGilTable(server, 5, FOR_GIL);
    const sixth = await connect(server, host.place);
    await sixth.no("join", { table: host.table }, "full");
  });
});
