// Plays on the server that is online: node test/online.mjs [address]
import assert from "node:assert/strict";
import { connect, newGilTable, newId, newTable, rest } from "./players.js";

const server = { url: process.argv[2] ?? "https://tabletop-casino.tabletop-chess-server.workers.dev" };

// Roulette with chips, a spectator, and nobody elsewhere sees it
const host = await newTable(server);
const [watcher, elsewhere] = await Promise.all([connect(server, host.place), connect(server, newId())]);
await host.bet({ red: 100_000, 17: 1000 });
host.send("spin", { table: host.table });
const rolling = await host.until("table", (m) => m.phase === "rolling", 30_000);
assert.ok(rolling.result >= 0 && rolling.result <= 36);
const paying = await host.until("table", (m) => m.phase === "paying", 40_000);
assert.deepEqual(paying.last, [rolling.result]);
assert.ok((await rest(watcher)).length > 0);
assert.deepEqual(await rest(elsewhere), []);

// The host loses the connection and takes the seat again with the key
await host.close();
const back = await connect(server, host.place, { player: host.id });
back.send("sit", { table: host.table, key: host.key });
await back.until("table", (m) => m.seated);

// Asking for a seat at a gil table
const [bank, guest] = await newGilTable(server);
await guest.bet({ red: 5000 });

console.log(`Roulette, a spectator, coming back and a gil table: fine. The ball landed on ${rolling.result}.`);
for (const p of [back, watcher, elsewhere, bank, guest]) p.close();
