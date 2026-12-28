// Pretend add-ons for the tests
import assert from "node:assert/strict";
import { randomBytes } from "node:crypto";
import { setTimeout as wait } from "node:timers/promises";
import { VALUES } from "../src/roulette.js";

// An amount as chips, in as few as possible. Without the plaques, which only high rollers can use
export const pile = (amount) => [5, 4, 3, 2, 1, 0].reduce((chips, i) => { chips[i] = Math.floor(amount / VALUES[i]); amount %= VALUES[i]; return chips; }, VALUES.map(() => 0));
export const piles = (bets) => Object.fromEntries(Object.entries(bets).map(([name, amount]) => [name, pile(amount)]));

export const newId = () => randomBytes(16).toString("base64url");
export const CHIPS = { game: "roulette", kind: "chips", style: "classic", visible: true };
export const GIL = { game: "roulette", kind: "gil", style: "classic", low: 1000, high: 100000, visible: true };
export const SPOT = { position: [1.5, 0, -20.25], rotation: 0.5, legs: [0, 0.1, 0, 0.2] };

// A connected add-on. until() gives the next message that fits and drops the ones before it.
export async function connect(server, place, options = {}) {
  const socket = new WebSocket(`${server.url.replace("http", "ws")}/place/${place}/live`);
  const got = [];
  let wake = () => {};
  let code = null;
  const closed = new Promise((ok) => { socket.onclose = (e) => { code = e.code; ok(e.code); wake(); }; });
  socket.onmessage = (e) => { got.push(e.data === "pong" ? { type: "pong" } : JSON.parse(e.data)); wake(); };
  await new Promise((ok, bad) => { socket.onopen = ok; socket.onerror = () => bad(new Error("could not connect")); });

  const sent = [];
  const me = {
    id: options.player ?? newId(),
    socket, got, closed,
    raw: (text) => { sent.push(Date.now()); socket.send(text); },
    send: (type, more = {}) => me.raw(JSON.stringify({ type, ...more })),
    // Tests are quicker than people, so wait when needed to stay under the speed limit of the server
    async pace() {
      const free = (sent.at(-8) ?? 0) + 1200 - Date.now();
      if (free > 0) await wait(free);
    },
    async until(type, fits = () => true, patience = 4000) {
      const end = Date.now() + patience;
      for (;;) {
        while (got.length) { const m = got.shift(); if (m.type === type && fits(m)) return m; }
        const left = end - Date.now();
        if (left <= 0 || code !== null) throw new Error(`no "${type}" message (closed: ${code})`);
        await Promise.race([new Promise((ok) => { wake = ok; }), wait(left)]);
      }
    },
    async no(type, more, reason) {
      await me.pace();
      me.send(type, more);
      const m = await me.until("no");
      assert.deepEqual([m.about, m.reason], [type, reason]);
    },
    close: () => { socket.close(); return closed; },
  };
  if (options.hello !== false) {
    me.send("hello", { version: 6, player: me.id, watch: options.watch ?? true });
    await me.until("welcome");
  }
  return me;
}

// Everything that arrives up to now: the server answers in order
export async function rest(p) {
  p.raw("ping");
  const seen = [];
  for (;;) {
    if (!p.got.length) { await wait(5); continue; }
    const m = p.got.shift();
    if (m.type === "pong") return seen;
    seen.push(m);
  }
}

// Someone with a table of their own. bet() waits until the server has the bets.
export async function newTable(server, place = newId(), rules = CHIPS) {
  const p = await connect(server, place);
  p.send("open", { ...SPOT, ...rules });
  const seat = await p.until("seat");
  p.first = await p.until("table");
  return Object.assign(p, { place, table: seat.table, key: seat.key, bet: bet(p, seat.table) });
}

export const bet = (p, table) => {
  let count = 0;
  return async (bets) => {
    await p.pace();
    p.send("bet", { table, count: ++count, bets: piles(bets) });
    return p.until("table", (m) => m.players.find((who) => who.player === p.id)?.count === count);
  };
};

// A gil table with its host and one player per name
export async function newGilTable(server, players = 1, rules = GIL) {
  const host = await newTable(server, newId(), rules);
  const guests = [];
  for (let i = 0; i < players; i++) {
    const p = await connect(server, host.place);
    guests.push(await join(host, p));
  }
  return [host, ...guests];
}

export async function join(host, p) {
  p.send("join", { table: host.table });
  await host.until("table", (m) => m.asks.includes(p.id));
  host.send("answer", { table: host.table, player: p.id, accept: true });
  const { key } = await p.until("seat");
  await p.until("table", (m) => m.seated);
  await host.until("table", (m) => m.players.some((who) => who.player === p.id));
  return Object.assign(p, { place: host.place, table: host.table, key, bet: bet(p, host.table) });
}
