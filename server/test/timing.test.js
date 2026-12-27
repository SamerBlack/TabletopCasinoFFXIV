import assert from "node:assert/strict";
import { after, before, describe, test } from "node:test";
import { BETS } from "../src/roulette.js";
import { connect, newTable, piles } from "./players.js";
import { start } from "./start.js";

let server; // 60 seconds pass in 1
before(async () => { server = await start(60); });
after(async () => { await server?.stop(); });

const spin = async (p) => {
  p.send("spin", { table: p.table });
  const rolling = await p.until("table", (m) => m.phase === "rolling");
  const paying = await p.until("table", (m) => m.phase === "paying");
  const open = await p.until("table", (m) => m.phase === "open");
  return { rolling, paying, open };
};

describe("with time running faster", { concurrency: true }, () => {
  test("round after round, the chips are right", async () => {
    const p = await newTable(server);
    let chips = 100_000_000;
    const last = [];
    for (let round = 0; round < 6; round++) {
      const bets = { red: 100_000, dozen2: 50_000, 17: 1000, "0-1-2-3": 20_000 };
      await p.bet(bets);
      await p.pace();
      const { rolling, paying, open } = await spin(p);
      const won = Object.keys(bets).filter((name) => BETS.get(name).includes(rolling.result));
      const back = won.reduce((sum, name) => sum + bets[name] * 36 / BETS.get(name).length, 0);
      chips += back - 171_000;
      last.unshift(rolling.result);
      assert.deepEqual([paying.last, paying.result], [last, null]);
      assert.equal(paying.players[0].chips, chips);
      assert.deepEqual(paying.players[0].bets, piles(bets)); // still on the table, to look at
      assert.equal(paying.players[0].won.back, back);
      assert.deepEqual([...paying.players[0].won.bets].sort(), won.sort());
      assert.deepEqual([open.players[0].bets, open.players[0].won, open.players[0].chips], [{}, null, chips]);
    }
  });

  test("a round without bets is fine", async () => {
    const p = await newTable(server);
    const { paying } = await spin(p);
    assert.deepEqual([paying.players[0].chips, paying.players[0].won], [100_000_000, { back: 0, bets: [] }]);
  });

  test("a round goes on while the host is away, and after 5 minutes the table closes", async () => {
    const p = await newTable(server);
    await p.bet({ red: 1000 });
    p.send("spin", { table: p.table });
    await p.until("table", (m) => m.phase === "closing");
    await p.close();
    await new Promise((ok) => setTimeout(ok, 1000));
    const back = await connect(server, p.place, { player: p.id });
    back.send("sit", { table: p.table, key: p.key });
    const table = await back.until("table", (m) => m.seated);
    assert.equal(table.phase, "open");
    assert.ok([99_999_000, 100_001_000].includes(table.players[0].chips));
    await back.close();
    await new Promise((ok) => setTimeout(ok, 5600));
    const late = await connect(server, p.place, { player: p.id });
    await late.no("sit", { table: p.table, key: p.key }, "table");
  });

  test("a table with its host present stays", async () => {
    const p = await newTable(server);
    await new Promise((ok) => setTimeout(ok, 6000));
    assert.deepEqual((await p.bet({ 17: 1000 })).players[0].bets, piles({ 17: 1000 }));
  });
});
