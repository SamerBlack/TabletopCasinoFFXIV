import assert from "node:assert/strict";
import { after, before, describe, test } from "node:test";
import { CHIPS, SPOT, bet, connect, newId, newTable } from "./players.js";
import { start } from "./start.js";

let server;
before(async () => { server = await start(); });
after(async () => { await server?.stop(); });

describe("tables", { concurrency: true }, () => {
  test("opening one gives a seat, chips and the table", async () => {
    const p = await newTable(server);
    const { elapsed, ...table } = p.first;
    assert.ok(elapsed < 1000);
    assert.deepEqual(table, {
      type: "table", id: p.table, host: p.id, ...CHIPS, low: 1, high: null, ...SPOT, seated: true, phase: "open", result: null, last: [],
      players: [{ player: p.id, seat: 0, chips: 10000, bets: {}, count: 0, won: null }], owed: {}, claims: {}, asks: [],
    });
    await p.no("open", { ...SPOT, ...CHIPS }, "playing");
  });

  test("only the player has the key", async () => {
    const p = await newTable(server);
    const other = await connect(server, p.place);
    await p.bet({ 17: 10 });
    await other.no("bet", { table: p.table, count: 1, bets: {} }, "seat");
    await other.no("spin", { table: p.table }, "seat");
    await other.no("close", { table: p.table }, "seat");
    await other.no("sit", { table: p.table, key: newId() }, "seat");
    await other.no("sit", { table: p.table, key: p.key }, "seat"); // someone else's key is no use
    assert.ok(!JSON.stringify(p.first).includes(p.key));
  });

  test("bets replace the ones before", async () => {
    const p = await newTable(server);
    await p.bet({ 17: 10, red: 500 });
    const [me] = (await p.bet({ "17-20": 20 })).players;
    assert.deepEqual([me.bets, me.chips], [{ "17-20": 20 }, 10000]);
    assert.deepEqual((await p.bet({})).players[0].bets, {});
    assert.deepEqual((await p.bet({ red: 10000 })).players[0].bets, { red: 10000 });
  });

  test("bets that make no sense are refused, and the good ones stay", async () => {
    const p = await newTable(server);
    await p.bet({ 17: 10 });
    for (const bets of [null, 5, [], [10], { 37: 10 }, { "3-4": 10 }, { __proto__x: 1 }, { constructor: 1 }, { 17: 0 }, { 17: -5 }, { 17: 1.5 }, { 17: "10" }, { 17: null }, { 17: 1e9 }])
      await p.no("bet", { table: p.table, count: 9, bets }, "message");
    await p.no("bet", { table: p.table, count: "x", bets: {} }, "message");
    await p.no("bet", { table: p.table, count: 9, bets: { 17: 10001 } }, "chips");
    await p.no("bet", { table: p.table, count: 9, bets: { 17: 5000, red: 5001 } }, "chips");
    await p.no("bet", { table: newId(), count: 9, bets: {} }, "table");
    p.send("move", { table: p.table, ...SPOT });
    assert.deepEqual((await p.until("table")).players[0].bets, { 17: 10 });
  });

  test("a table needs a real place", async () => {
    const p = await connect(server, newId());
    for (const bad of [{ position: [1, 2] }, { position: [1, "2", 3] }, { position: [1, 2, 1e9] }, { rotation: null }, { legs: [0, 0, 0] }, { legs: [0, 0, 0, -1] }, { legs: [0, 0, 0, 2] }, { kind: "euro" }, { style: "neon" }, { kind: "gil", style: "highroller", low: 9999, high: 50000 }, { visible: 1 }, { kind: "gil" }, { kind: "gil", low: 0, high: 5 }, { kind: "gil", low: 10, high: 5 }, { kind: "gil", low: 1, high: 1e9 }])
      await p.no("open", { ...SPOT, ...CHIPS, ...bad }, "message");
  });

  test("moving and closing", async () => {
    const p = await newTable(server);
    p.send("move", { table: p.table, position: [4, 5, 6], rotation: 1, legs: [0, 0, 0, 0] });
    assert.deepEqual((await p.until("table")).position, [4, 5, 6]);
    p.send("close", { table: p.table });
    await p.until("gone", (m) => m.table === p.table);
    await p.no("sit", { table: p.table, key: p.key }, "table");
    p.send("open", { ...SPOT, ...CHIPS });
    await p.until("table", (m) => m.id !== p.table);
  });

  test("the seat is there again after reconnecting", async () => {
    const p = await newTable(server);
    await p.bet({ 17: 10 });
    await p.close();
    const back = await connect(server, p.place, { player: p.id });
    back.send("sit", { table: p.table, key: p.key });
    assert.deepEqual((await back.until("table", (m) => m.seated)).players[0].bets, { 17: 10 });
  });

  test("the number is only known once bets are closed", async () => {
    const p = await newTable(server);
    await p.bet({ 17: 10 });
    p.send("spin", { table: p.table });
    const closing = await p.until("table", (m) => m.phase === "closing");
    assert.equal(closing.result, null);
    await p.no("spin", { table: p.table }, "closed");
    await p.no("move", { table: p.table, ...SPOT }, "closed");
    const late = await bet(p, p.table)({ 20: 30 }); // still allowed
    assert.deepEqual([late.phase, late.result, late.players[0].bets], ["closing", null, { 20: 30 }]);
    const rolling = await p.until("table", (m) => m.phase === "rolling", 7000);
    assert.ok(Number.isInteger(rolling.result) && rolling.result >= 0 && rolling.result <= 36);
    assert.deepEqual([rolling.last, rolling.players[0].chips, rolling.players[0].won], [[], 10000, null]); // not given away early
    await p.no("bet", { table: p.table, count: 9, bets: { [rolling.result]: 10000 } }, "closed");
  });
});

describe("rough treatment", { concurrency: true }, () => {
  test("nothing works before hello, and nonsense is refused", async () => {
    const p = await connect(server, newId(), { hello: false });
    await p.no("open", SPOT, "hello");
    p.raw("not json");
    assert.equal((await p.until("no")).reason, "message");
    await p.no("toString", {}, "message");
    await p.no("hello", { version: 3, player: "Alice", watch: true }, "message");
  });

  test("old versions are told so", async () => {
    const p = await connect(server, newId(), { hello: false });
    p.send("hello", { version: 1, player: newId() });
    await p.until("old");
    assert.equal(await p.closed, 4000);
  });

  test("too fast or too long ends the connection", async () => {
    const [fast, long] = [await connect(server, newId()), await connect(server, newId())];
    for (let i = 0; i < 30; i++) fast.raw("{}");
    assert.equal(await fast.closed, 4008);
    long.raw("x".repeat(9000));
    assert.equal(await long.closed, 4009);
  });

  test("other addresses give nothing", async () => {
    assert.equal((await fetch(server.url)).status, 404);
    assert.equal((await fetch(`${server.url}/place/${newId()}/live`)).status, 426);
  });
});
