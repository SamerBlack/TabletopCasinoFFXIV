// Tabletop Casino server: runs the tables of the players in one place, and is the only referee.
// Players and places arrive scrambled, so it never holds a character's name. The messages are in PROTOCOL.md.
import { DurableObject } from "cloudflare:workers";
import { BETS, draw, settle } from "./roulette.js";

const VERSION = 1;
const MAX_MESSAGE = 8192;
const MAX_PER_SECOND = 10;
const MAX_CONNECTED = 500;
const MAX_TABLES = 50;
const MAX_BET = 999_999_999;
const START_CHIPS = 10_000;
const REMEMBERED = 10;

const MINUTE = 60_000;
const AWAY_TIME = 5 * MINUTE;
const CHECK_TIME = 60 * MINUTE; // so a table is noticed as left even if a server restart cut everyone off
const LASTS = { closing: 5000, rolling: 8000, paying: 4000 }; // "open" lasts until the host presses Spin

const ID = /^[A-Za-z0-9_-]{22}$/;
const PLACE = /^\/place\/([A-Za-z0-9_-]{22})\/live$/;

const reply = (status) => new Response(null, { status });
const newId = () => btoa(String.fromCharCode(...crypto.getRandomValues(new Uint8Array(16)))).replaceAll("+", "-").replaceAll("/", "_").slice(0, 22);
const isId = (value) => typeof value === "string" && ID.test(value);
const isWhole = (value, least, most) => Number.isInteger(value) && value >= least && value <= most;
const isNumber = (value) => Number.isFinite(value) && Math.abs(value) <= 100_000;
const isSpot = (m) => Array.isArray(m.position) && m.position.length === 3 && m.position.every(isNumber) && isNumber(m.rotation)
  && Array.isArray(m.legs) && m.legs.length === 4 && m.legs.every((l) => isNumber(l) && l >= 0 && l <= 1);
const isBets = (bets) => bets !== null && typeof bets === "object" && !Array.isArray(bets)
  && Object.entries(bets).every(([name, amount]) => BETS.has(name) && isWhole(amount, 1, MAX_BET));
const total = (bets) => Object.values(bets).reduce((sum, amount) => sum + amount, 0);

// The reason goes back to the add-on in a "no" message
class Refused extends Error {}
const need = (condition, reason) => { if (!condition) throw new Refused(reason); };

export default {
  async fetch(request, env) {
    const place = PLACE.exec(new URL(request.url).pathname)?.[1];
    if (!place) return reply(404);
    if (request.headers.get("Upgrade")?.toLowerCase() !== "websocket") return reply(426);
    return env.PLACES.get(env.PLACES.idFromName(place)).fetch(request);
  },
};

// One per place. Each connection remembers who it is: { player, table }, where table is the one it sits at
export class Place extends DurableObject {
  tables = new Map();
  speed = new WeakMap();

  constructor(ctx, env) {
    super(ctx, env);
    this.speedup = Number(env.SPEEDUP) || 1; // only the tests set this
    ctx.setWebSocketAutoResponse(new WebSocketRequestResponsePair("ping", "pong"));
    ctx.blockConcurrencyWhile(async () => {
      for (const [key, value] of await ctx.storage.list({ prefix: "table:" })) this.tables.set(key.slice(6), value);
    });
  }

  // Connections

  async fetch() {
    if (this.ctx.getWebSockets().length >= MAX_CONNECTED) return reply(429);
    const [client, server] = Object.values(new WebSocketPair());
    this.ctx.acceptWebSocket(server);
    return new Response(null, { status: 101, webSocket: client });
  }

  webSocketMessage(socket, text) {
    if (this.tooFast(socket)) return socket.close(4008);
    if ((text.length ?? text.byteLength) > MAX_MESSAGE) return socket.close(4009);
    let message = null;
    try { message = JSON.parse(text); } catch { /* refused below */ }
    const type = typeof message?.type === "string" ? message.type : null;
    try {
      need(Object.hasOwn(actions, type), "message");
      const me = socket.deserializeAttachment();
      need(me || type === "hello", "hello");
      actions[type].call(this, socket, message, me);
    } catch (e) {
      if (!(e instanceof Refused)) throw e;
      send(socket, { type: "no", about: type, reason: e.message });
    }
    this.setTimer();
  }

  webSocketClose(socket) {
    try { socket.close(); } catch { /* already closed */ }
    this.left(socket);
  }

  webSocketError(socket) { this.left(socket); }

  left(socket) {
    this.checkHosts(socket);
    this.setTimer();
  }

  tooFast(socket) {
    const second = Math.floor(Date.now() / 1000);
    let count = this.speed.get(socket);
    if (count?.second !== second) this.speed.set(socket, count = { second, messages: 0 });
    return ++count.messages > MAX_PER_SECOND;
  }

  // Everyone who has said hello, as [connection, who they are]
  people(except) {
    return this.ctx.getWebSockets()
      .filter((s) => s !== except && s.readyState === WebSocket.OPEN)
      .map((s) => [s, s.deserializeAttachment()])
      .filter(([, me]) => me);
  }

  // Tables

  save(id, table) {
    this.tables.set(id, table);
    this.ctx.storage.put(`table:${id}`, table);
  }

  // Saves a table and shows it to everyone who sits there
  changed(id, table) {
    this.save(id, table);
    const view = this.view(id, table);
    for (const [socket, me] of this.people()) if (me.table === id) send(socket, view);
  }

  view(id, table) {
    return {
      type: "table", id, host: table.host, position: table.position, rotation: table.rotation, legs: table.legs,
      phase: table.phase, elapsed: Math.max(0, Math.round((Date.now() - table.since) * this.speedup)), result: table.result, last: table.last,
      players: Object.entries(table.players).map(([player, { chips, bets, count, won }]) => ({ player, chips, bets, count, won })),
    };
  }

  remove(id) {
    this.tables.delete(id);
    this.ctx.storage.delete(`table:${id}`);
    for (const [socket, me] of this.people()) {
      if (me.table !== id) continue;
      socket.serializeAttachment({ ...me, table: null });
      send(socket, { type: "gone", table: id });
    }
  }

  // Notes which hosts left and which came back
  checkHosts(leaving) {
    const here = new Set(this.people(leaving).map(([, me]) => `${me.table} ${me.player}`));
    for (const [id, table] of this.tables) {
      const present = here.has(`${id} ${table.host}`);
      if (present === (table.away === null)) continue;
      table.away = present ? null : Date.now();
      this.save(id, table);
    }
  }

  // The table and player a message is about, or a refusal
  seated(me, message) {
    need(isId(message.table), "message");
    const table = this.tables.get(message.table);
    need(table, "table");
    need(me.table === message.table && Object.hasOwn(table.players, me.player), "seat");
    this.advance(message.table, table);
    return [message.table, table, table.players[me.player]];
  }

  // Time

  phaseEnds(table) { return Object.hasOwn(LASTS, table.phase) ? table.since + LASTS[table.phase] / this.speedup : null; }

  // Goes on to the next part of the round when it is time
  advance(id, table) {
    const ends = this.phaseEnds(table);
    if (ends === null || ends > Date.now()) return;
    const players = Object.values(table.players);
    if (table.phase === "closing") {
      table.phase = "rolling";
      table.result = draw(); // only now that nobody can bet any more
    } else if (table.phase === "rolling") {
      table.phase = "paying";
      for (const p of players) {
        p.won = settle(p.bets, table.result);
        p.chips += p.won.back - total(p.bets);
      }
      table.last = [table.result, ...table.last].slice(0, REMEMBERED);
      table.result = null;
    } else {
      table.phase = "open";
      for (const p of players) [p.bets, p.won] = [{}, null];
    }
    table.since = Date.now();
    this.changed(id, table);
  }

  // One alarm covers whatever is due first
  setTimer() {
    const due = [...this.tables.values()].map((t) => Math.min(
      this.phaseEnds(t) ?? Infinity, t.away === null ? Date.now() + CHECK_TIME / this.speedup : t.away + AWAY_TIME / this.speedup));
    if (due.length) this.ctx.storage.setAlarm(Math.ceil(Math.min(...due)));
    else this.ctx.storage.deleteAlarm();
  }

  alarm() {
    this.checkHosts();
    for (const [id, table] of this.tables) {
      this.advance(id, table);
      // A round that has started is finished first
      if (table.phase === "open" && table.away !== null && table.away + AWAY_TIME / this.speedup <= Date.now()) this.remove(id);
    }
    this.setTimer();
  }
}

function send(socket, message) {
  try { socket.send(JSON.stringify(message)); } catch { /* it's closing; it catches up when it reconnects */ }
}

// What each message does. "this" is the place, and me is who sent it.
const actions = {
  hello(socket, m, me) {
    need(!me, "message");
    if (m.version !== VERSION) {
      send(socket, { type: "old" });
      return socket.close(4000);
    }
    need(isId(m.player), "message");
    socket.serializeAttachment({ player: m.player, table: null });
    this.checkHosts(); // in case a server restart cut people off unnoticed
    send(socket, { type: "welcome" });
  },

  open(socket, m, me) {
    need(isSpot(m), "message");
    need(![...this.tables.values()].some((t) => t.host === me.player), "playing");
    need(this.tables.size < MAX_TABLES, "full");
    const [id, key] = [newId(), newId()];
    socket.serializeAttachment({ ...me, table: id });
    send(socket, { type: "seat", table: id, key });
    this.changed(id, {
      host: me.player, position: m.position, rotation: m.rotation, legs: m.legs,
      phase: "open", since: Date.now(), result: null, last: [], away: null,
      players: { [me.player]: { key, chips: START_CHIPS, bets: {}, count: 0, won: null } },
    });
  },

  sit(socket, m, me) {
    need(isId(m.table) && isId(m.key), "message");
    const table = this.tables.get(m.table);
    need(table, "table");
    need(Object.hasOwn(table.players, me.player) && table.players[me.player].key === m.key, "seat");
    socket.serializeAttachment({ ...me, table: m.table });
    this.checkHosts();
    this.advance(m.table, table);
    send(socket, this.view(m.table, table));
  },

  move(socket, m, me) {
    const [id, table] = this.seated(me, m);
    need(isSpot(m), "message");
    need(table.host === me.player, "host");
    need(table.phase === "open", "closed");
    [table.position, table.rotation, table.legs] = [m.position, m.rotation, m.legs];
    this.changed(id, table);
  },

  bet(socket, m, me) {
    const [id, table, player] = this.seated(me, m);
    need(isBets(m.bets) && Number.isSafeInteger(m.count), "message");
    need(table.phase === "open" || table.phase === "closing", "closed");
    need(total(m.bets) <= player.chips, "chips");
    [player.bets, player.count] = [m.bets, m.count];
    this.changed(id, table);
  },

  spin(socket, m, me) {
    const [id, table] = this.seated(me, m);
    need(table.host === me.player, "host");
    need(table.phase === "open", "closed");
    [table.phase, table.since] = ["closing", Date.now()];
    this.changed(id, table);
  },

  close(socket, m, me) {
    const [id, table] = this.seated(me, m);
    need(table.host === me.player, "host");
    this.remove(id);
  },
};
