import assert from "node:assert/strict";
import { mkdtemp, rm } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { test } from "node:test";
import { connect, newTable, piles } from "./players.js";
import { start } from "./start.js";

test("a server restart loses nothing", async () => {
  const folder = await mkdtemp(join(tmpdir(), "tabletop-casino-"));
  let own;
  try {
    own = await start(1, folder);
    const p = await newTable(own);
    await p.bet({ 17: 1000, red: 4000 });
    p.send("spin", { table: p.table });
    await p.until("table", (m) => m.phase === "closing");
    await own.stop();

    own = await start(1, folder);
    const back = await connect(own, p.place, { player: p.id });
    back.send("sit", { table: p.table, key: p.key });
    assert.deepEqual((await back.until("table", (m) => m.seated)).players[0].bets, piles({ 17: 1000, red: 4000 }));
    await back.until("table", (m) => m.phase === "rolling", 7000);
  } finally {
    await own?.stop();
    await rm(folder, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 });
  }
});
