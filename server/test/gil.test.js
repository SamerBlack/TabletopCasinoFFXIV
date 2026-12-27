import assert from "node:assert/strict";
import { after, before, describe, test } from "node:test";
import { BETS, worth } from "../src/roulette.js";
import { CHIPS, GIL, SPOT, connect, join, newGilTable, newId, newTable, piles, rest } from "./players.js";
import { start } from "./start.js";

let server; // 20 seconds pass in 1
before(async () => { server = await start(20); });
after(async () => { await server?.stop(); });

const spin = async (host) => {
  await host.pace();
  host.send("spin", { table: host.table });
  const paying = await host.until("table", (m) => m.phase === "paying");
  const open = await host.until("table", (m) => m.phase === "open");
  return { number: paying.last[0], open };
};
const gain = (bets, number) => Object.entries(bets).reduce((sum, [name, amount]) => sum - amount + (BETS.get(name).includes(number) ? amount * 36 / BETS.get(name).length : 0), 0);
// Rounds until the player owes or is owed something: always true after one with these bets
const EDGE = { red: 10_000, 17: 1000 };

describe("gil", { concurrency: true }, () => {
  test("totals add up over several rounds, and only the two see them", async () => {
    const [host, a, b] = await newGilTable(server, 2);
    const watcher = await connect(server, host.place);
    const expected = { [a.id]: 0, [b.id]: 0 };
    for (let i = 0; i < 4; i++) {
      const bets = [{ red: 10_000, 17: 1000 }, { "0-1-2-3": 2000, dozen1: 5000 }];
      await a.bet(bets[0]);
      await b.bet(bets[1]);
      const { number, open } = await spin(host);
      expected[a.id] += gain(bets[0], number);
      expected[b.id] += gain(bets[1], number);
      const owed = Object.fromEntries(Object.entries(expected).filter(([, n]) => n !== 0));
      assert.deepEqual(Object.fromEntries(Object.entries(open.owed).filter(([, n]) => n !== 0)), owed);
    }
    for (const p of [a, b]) {
      const seen = (await rest(p)).filter((m) => m.type === "table" && m.id === host.table);
      assert.equal(seen.at(-1).owed[p.id] ?? 0, expected[p.id]);
      assert.ok(seen.every((m) => Object.keys(m.owed).every((id) => id === p.id) && m.asks.length === 0));
      assert.ok(seen.every((m) => m.players.every((who) => (who.chips === undefined) === (who.player !== p.id))));
    }
    const seen = (await rest(watcher)).filter((m) => m.type === "table");
    assert.ok(seen.some((m) => m.phase === "rolling" && worth(m.players[0].bets.red) === 10_000));
    assert.ok(seen.every((m) => !m.seated && Object.keys(m.owed).length + Object.keys(m.claims).length + m.asks.length === 0 && m.players.every((who) => who.chips === undefined)));
    assert.ok(![host, a, b].some((p) => JSON.stringify(seen).includes(p.key)));
  });

  test("the bank doesn't bet, and limits hold", async () => {
    const [host, a] = await newGilTable(server);
    await host.no("bet", { table: host.table, count: 1, bets: piles({ red: 1000 }) }, "seat");
    await a.no("bet", { table: a.table, count: 1, bets: piles({ red: 101_000 }) }, "limits");
    await a.no("bet", { table: a.table, count: 1, bets: piles({ red: 100_000, 17: 1000 }) }, "limits");
    await a.bet({ red: 99_000, 17: 1000 });
    for (const [type, more] of [["spin", {}], ["close", {}], ["move", SPOT], ["remove", { player: a.id }], ["answer", { player: a.id, accept: true }]])
      await a.no(type, { table: a.table, ...more }, "host");
    await host.no("leave", { table: host.table }, "host");
  });

  test("nobody gets away while a round is running", async () => {
    const [host, a] = await newGilTable(server);
    await a.bet(EDGE);
    host.send("spin", { table: host.table });
    await host.until("table", (m) => m.phase === "rolling");
    await host.no("close", { table: host.table }, "closed");
    await host.no("remove", { table: host.table, player: a.id }, "closed");
    await a.no("leave", { table: a.table }, "closed");
    await a.close();
    const after_ = await host.until("table", (m) => m.phase === "paying");
    assert.equal(after_.owed[a.id], gain(EDGE, after_.last[0])); // also without the player
  });

  test("paying: claimed by one, confirmed by the other", async () => {
    const [host, a] = await newGilTable(server);
    await a.bet(EDGE);
    const { open } = await spin(host);
    const owed = open.owed[a.id], all = Math.abs(owed), at = { table: host.table, player: a.id };
    await a.no("paid", { ...at, amount: all + 1 }, "amount");
    await a.no("paid", { ...at, amount: 0 }, "message");
    await a.no("confirm", { ...at, amount: 100, yes: true }, "amount");

    // Part of it, from the player
    a.send("paid", { ...at, amount: 100 });
    assert.deepEqual((await host.until("table", (m) => m.claims[a.id])).claims, { [a.id]: { by: a.id, amount: 100 } });
    await a.no("confirm", { ...at, amount: 100, yes: true }, "claim"); // not by yourself
    await host.no("paid", { ...at, amount: 100 }, "claim");
    await host.no("confirm", { ...at, amount: 99, yes: true }, "amount");
    host.send("confirm", { ...at, amount: 100, yes: true });
    const less = await a.until("table", (m) => !m.claims[a.id]);
    assert.equal(less.owed[a.id], owed - Math.sign(owed) * 100);
    await host.no("confirm", { ...at, amount: 100, yes: true }, "amount"); // only once

    // The rest, from the host: first refused, then right
    host.send("paid", { ...at, amount: all - 100 });
    await a.until("table", (m) => m.claims[a.id]?.by === host.id);
    a.send("confirm", { ...at, amount: all - 100, yes: false });
    assert.equal((await a.until("table", (m) => !m.claims[a.id])).owed[a.id], less.owed[a.id]);
    await host.pace();
    host.send("paid", { ...at, amount: all - 100 });
    await a.until("table", (m) => m.claims[a.id]);
    a.send("confirm", { ...at, amount: all - 100, yes: true });
    assert.equal((await a.until("table", (m) => !m.claims[a.id])).owed[a.id], 0);
  });

  test("others can't touch a total", async () => {
    const [host, a, b] = await newGilTable(server, 2);
    const watcher = await connect(server, host.place);
    await a.bet(EDGE);
    await spin(host);
    await b.no("paid", { table: host.table, player: a.id, amount: 1 }, "host");
    await b.no("confirm", { table: host.table, player: a.id, amount: 1, yes: true }, "host");
    await watcher.no("paid", { table: host.table, player: watcher.id, amount: 1 }, "seat");
  });

  test("a total is still there after leaving and joining again", async () => {
    const [host, a] = await newGilTable(server);
    await a.bet(EDGE);
    const { open } = await spin(host);
    a.send("leave", { table: a.table });
    await a.until("left");
    assert.deepEqual((await a.until("table", (m) => !m.seated)).owed, {});
    await host.until("table", (m) => m.players.length === 0 && m.owed[a.id] === open.owed[a.id]);
    await join(host, a);
    a.send("leave", { table: a.table });
    await a.until("left");
  });

  test("a removed player is told, and can only watch", async () => {
    const [host, a] = await newGilTable(server);
    await a.bet(EDGE);
    host.send("remove", { table: host.table, player: a.id });
    await a.until("left");
    await a.no("bet", { table: a.table, count: 5, bets: {} }, "seat");
    await a.no("sit", { table: a.table, key: a.key }, "seat");
  });
});

describe("joining", { concurrency: true }, () => {
  test("declined and ignored look the same, and the host isn't asked twice", async () => {
    const host = await newTable(server, newId(), GIL);
    const [declined, ignored] = [await connect(server, host.place), await connect(server, host.place)];
    await Promise.all([rest(declined), rest(ignored)]);
    const began = Date.now();
    for (const p of [declined, ignored]) p.send("join", { table: host.table });
    await host.until("table", (m) => m.asks.length === 2);
    host.send("answer", { table: host.table, player: declined.id, accept: false });
    await host.until("table", (m) => m.asks.length === 1);
    declined.send("join", { table: host.table });
    ignored.send("join", { table: host.table });
    const seen = await Promise.all([declined, ignored].map(async (p) => {
      const got = [];
      while (got.at(-1)?.type !== "unanswered") { if (p.got.length) got.push(p.got.shift()); else await new Promise((ok) => setTimeout(ok, 5)); }
      return got;
    }));
    assert.ok(Date.now() - began > 2900, "not before the time is up");
    assert.deepEqual(seen[0], seen[1]);
    assert.ok(!(await rest(host)).some((m) => m.asks?.includes(declined.id)));
    await host.no("answer", { table: host.table, player: ignored.id, accept: true }, "ask");
  });

  test("someone who went away is no longer asking", async () => {
    const host = await newTable(server, newId(), GIL);
    const p = await connect(server, host.place);
    p.send("join", { table: host.table });
    await host.until("table", (m) => m.asks.length === 1);
    await p.close();
    await host.until("table", (m) => m.asks.length === 0);
  });

  test("one seat per person, eight per table, and no begging", async () => {
    const [host, ...players] = await newGilTable(server, 8);
    const nine = await connect(server, host.place);
    await nine.no("join", { table: host.table }, "full");
    await players[0].no("join", { table: host.table }, "playing");
    await players[0].no("open", { ...SPOT, ...CHIPS }, "playing");
    await host.no("join", { table: host.table }, "playing");
    await nine.no("join", { table: newId() }, "table");
    players[3].send("leave", { table: host.table });
    await host.until("table", (m) => m.players.length === 7);
    await join(host, nine);
    const seats = (await rest(players[0])).at(-1).players;
    assert.deepEqual(seats.map((p) => p.seat).sort(), [0, 1, 2, 3, 4, 5, 6, 7]);
    assert.equal(seats.find((p) => p.player === nine.id).seat, 3);
    const beggar = await connect(server, host.place);
    const other = await newTable(server, host.place, GIL);
    for (let i = 0; i < 5; i++) { beggar.send("join", { table: other.table }); await beggar.until("asked"); }
    await beggar.no("join", { table: other.table }, "slow");
  });

  test("play chips: others can join, everyone has their own, and the host plays too", async () => {
    const host = await newTable(server);
    const p = await join(host, await connect(server, host.place));
    await p.bet({ red: 1000 });
    await host.bet({ black: 3000 });
    const { open } = await spin(host);
    assert.deepEqual(open.owed, {});
    assert.ok([99_997_000, 100_003_000].includes(open.players.find((w) => w.player === host.id).chips));
    assert.ok([99_999_000, 100_001_000].includes((await p.until("table", (m) => m.phase === "paying")).players.find((w) => w.player === p.id).chips));
  });
});

describe("high rollers", { concurrency: true }, () => {
  test("no small chips, not even many of them", async () => {
    const host = await newTable(server, newId(), { ...CHIPS, style: "highroller" });
    await host.no("bet", { table: host.table, count: 1, bets: { red: [0, 100, 0, 0, 0, 0, 0, 0, 0] } }, "limits");
    await host.bet({ red: 1_000_000 });
    const { open } = await spin(host);
    assert.deepEqual([open.style, open.low], ["highroller", 25_000]);
    // Plaques, which the classic table refuses
    const plaques = { red: [0, 0, 0, 0, 0, 0, 2, 1, 9] };
    host.send("bet", { table: host.table, count: 2, bets: plaques });
    assert.deepEqual((await host.until("table", (m) => m.players[0].count === 2)).players[0].bets, plaques);
    const plain = await newTable(server, newId(), CHIPS);
    await plain.no("bet", { table: plain.table, count: 1, bets: { red: [0, 0, 0, 0, 0, 0, 1, 0, 0] } }, "limits");
    await (await connect(server, newId())).no("open", { ...GIL, ...SPOT, low: 10_000_000, high: 999_999_999 }, "message");
    assert.ok([999_000_000, 1_001_000_000].includes(open.players[0].chips));
    await newTable(server, newId(), { ...GIL, style: "highroller", low: 25_000, high: 999_999_999 });
  });
});

describe("spectators", { concurrency: true }, () => {
  test("they see tables when they arrive, and when they close", async () => {
    const host = await newTable(server, newId(), GIL);
    const [early, blind] = [await connect(server, host.place), await connect(server, host.place, { watch: false })];
    const seen = await early.until("table");
    assert.deepEqual([seen.id, seen.host, seen.kind, seen.low, seen.high, seen.seated], [host.table, host.id, "gil", 1000, 100000, false]);
    host.send("close", { table: host.table });
    await early.until("gone", (m) => m.table === host.table);
    assert.deepEqual(await rest(blind), []);
  });

  test("a table that can't be watched only shows that it is there", async () => {
    const [host, a] = await newGilTable(server, 1, { ...GIL, visible: false });
    const watcher = await connect(server, host.place);
    const seen = await watcher.until("table");
    assert.deepEqual([seen.visible, seen.players, seen.last, seen.phase], [false, [], [], "open"]);
    await a.bet(EDGE);
    await spin(host);
    assert.deepEqual(await rest(watcher), []);
    const late = await (await connect(server, host.place)).until("table");
    assert.deepEqual([late.players, late.last], [[], []]);
    await join(host, watcher);
  });

  test("5 minutes away costs a player the seat, not the total", async () => {
    const [host, a] = await newGilTable(server);
    await a.bet(EDGE);
    const { open } = await spin(host);
    await a.close();
    const left = Date.now();
    const without = await host.until("table", (m) => m.players.length === 0, 17000);
    assert.ok(Date.now() - left > 14000);
    assert.equal(without.owed[a.id], open.owed[a.id]);
  });
});
