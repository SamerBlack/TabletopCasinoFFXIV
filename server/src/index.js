// Tabletop Casino server: runs the tables of the players in one place, and is the only referee.
// Players and places arrive scrambled, so it never holds a character's name. The messages are in PROTOCOL.md.
import { DurableObject } from "cloudflare:workers";
import * as blackjack from "./blackjack.js";
import { BETS, VALUES, draw, settle, worth } from "./roulette.js";

const VERSION = 6;
const MAX_MESSAGE = 16384;
const MAX_PER_SECOND = 10;
const MAX_CONNECTED = 500;
const MAX_TABLES = 50;
const SEATS = { roulette: 8, blackjack: 5 };
const MAX_ASKS_PER_MINUTE = 5;
const MAX_BET = 999_999_999; // as much gil as a character can carry
const MOST_ON_SPOT = 1_000_000_000_000; // play chips can win more than any character carries. Far below where numbers lose digits
const START_CHIPS = { classic: 100_000_000, highroller: 1_000_000_000 }; // to practice with, so nobody runs out soon
const LOWEST = { classic: 1000, highroller: 25_000 }, HIGHEST = { classic: 1_000_000, highroller: 100_000_000 }; // chips
const REMEMBERED = 10;

const MINUTE = 60_000;
const ASK_TIME = MINUTE;
const AWAY_TIME = 5 * MINUTE;
const CHECK_TIME = 60 * MINUTE; // so a table is noticed as left even if a server restart cut everyone off
// "open" lasts until the host presses Spin or Deal. The add-on shows cards at the same pace: every one dealt takes CARD, every one the dealer draws DRAWN.
const CLOSING = 5000, ROLLING = 13000, PAYING = { roulette: 4000, blackjack: 5000 }, TURN = 30_000, AWAY_TURN = 8000, CARD = 350, DRAWN = 900;

const ID = /^[A-Za-z0-9_-]{22}$/;
const PLACE = /^\/place\/([A-Za-z0-9_-]{22})\/live$/;

const reply = (status) => new Response(null, { status });
const newId = () => btoa(String.fromCharCode(...crypto.getRandomValues(new Uint8Array(16)))).replaceAll("+", "-").replaceAll("/", "_").slice(0, 22);
const isId = (value) => typeof value === "string" && ID.test(value);
const isWhole = (value, least, most) => Number.isInteger(value) && value >= least && value <= most;
const isNumber = (value) => Number.isFinite(value) && Math.abs(value) <= 100_000;
const isBool = (value) => typeof value === "boolean";
const isSpot = (m) => Array.isArray(m.position) && m.position.length === 3 && m.position.every(isNumber) && isNumber(m.rotation)
  && Array.isArray(m.legs) && m.legs.length === 4 && m.legs.every((l) => isNumber(l) && l >= 0 && l <= 1);
const isPile = (chips) => Array.isArray(chips) && chips.length === VALUES.length && chips.every((count) => isWhole(count, 0, MOST_ON_SPOT))
  && worth(chips) > 0 && worth(chips) <= MOST_ON_SPOT;
const isBets = (bets, game) => bets !== null && typeof bets === "object" && !Array.isArray(bets)
  && Object.entries(bets).every(([name, chips]) => (game === "roulette" ? BETS.has(name) : name === blackjack.SPOT) && isPile(chips));
const amounts = (bets) => Object.fromEntries(Object.entries(bets).map(([name, chips]) => [name, worth(chips)]));
const total = (bets) => Object.values(bets).reduce((sum, chips) => sum + worth(chips), 0);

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

// One per place. Each connection remembers who it is: { player, watch, table, asked: [times] }, where table is the one it sits at
export class Place extends DurableObject {
  tables = new Map();
  speed = new WeakMap();

  constructor(ctx, env) {
    super(ctx, env);
    this.speedup = Number(env.SPEEDUP) || 1; // only the tests set this
    ctx.setWebSocketAutoResponse(new WebSocketRequestResponsePair("ping", "pong"));
    ctx.blockConcurrencyWhile(async () => {
      for (const [key, value] of await ctx.storage.list({ prefix: "table6:" })) this.tables.set(key.slice(7), value);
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
    this.checkSeats(socket);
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
    this.ctx.storage.put(`table6:${id}`, table);
  }

  // Saves a table and shows it to everyone who may see it. listed: something changed that people who can't watch see too
  changed(id, table, listed = false) {
    this.save(id, table);
    for (const [socket, me] of this.people())
      if (me.table === id || (me.watch && (table.visible || listed))) send(socket, this.view(id, table, me));
  }

  // For what only the host may notice
  tellHost(id, table) {
    this.save(id, table);
    for (const [socket, me] of this.people()) if (me.table === id && me.player === table.host) send(socket, this.view(id, table, me));
  }

  // For what is between the host and one player
  tellBoth(id, table, player) {
    this.tellHost(id, table);
    for (const [socket, me] of this.people()) if (me.table === id && me.player === player && player !== table.host) send(socket, this.view(id, table, me));
  }

  // What this one person may know. The dealer's hidden card and what is left of the cards must never be in here.
  view(id, table, me) {
    const seated = me.table === id, host = seated && me.player === table.host, watching = seated || table.visible;
    const forTheTwo = (byPlayer) => Object.fromEntries(Object.entries(byPlayer).filter(([player]) => host || (seated && player === me.player)));
    return {
      type: "table", id, host: table.host, game: table.game, kind: table.kind, style: table.style, low: table.low, high: table.high, visible: table.visible,
      position: table.position, rotation: table.rotation, legs: table.legs, seated,
      phase: watching ? table.phase : "open", elapsed: watching ? Math.max(0, Math.round((Date.now() - table.since) * this.speedup)) : 0,
      result: watching ? table.result : null, last: watching ? table.last : [],
      players: !watching ? [] : Object.entries(table.players).map(([player, { seat, bets, won, hands, chips, count }]) =>
        ({ player, seat, bets, won, hands: hands.map(({ cards, bet, result }) => ({ cards, bet, result })), ...(seated && player === me.player ? { chips, count } : {}) })),
      dealer: watching && table.dealer ? { cards: table.shown ? table.dealer : table.dealer.slice(0, 1), hidden: !table.shown } : null,
      turn: watching && table.turn ? { ...table.turn, can: seated && me.player === table.turn.player ? blackjack.can(table) : [] } : null,
      owed: forTheTwo(table.owed),
      claims: Object.fromEntries(Object.entries(forTheTwo(table.claims)).map(([player, { by, amount }]) => [player, { by, amount }])),
      asks: host ? Object.entries(table.asks).filter(([, ask]) => !ask.dead).map(([player]) => player) : [],
    };
  }

  remove(id) {
    const table = this.tables.get(id);
    this.tables.delete(id);
    this.ctx.storage.delete(`table6:${id}`);
    for (const player of Object.keys(table.asks)) this.unanswered(id, player);
    for (const [socket, me] of this.people()) {
      if (me.table === id) socket.serializeAttachment({ ...me, table: null });
      else if (!me.watch) continue;
      send(socket, { type: "gone", table: id });
    }
  }

  // Gives a player a seat. The total from an earlier visit is still there.
  seat(id, table, player, key, sockets) {
    const taken = Object.values(table.players).map((p) => p.seat);
    table.players[player] = { key, seat: [...Array(SEATS[table.game]).keys()].find((n) => !taken.includes(n)), chips: START_CHIPS[table.style], bets: {}, hands: [], count: 0, won: null, away: null };
    this.sitDown(id, key, sockets);
  }

  sitDown(id, key, sockets) {
    for (const socket of sockets) {
      socket.serializeAttachment({ ...socket.deserializeAttachment(), table: id });
      send(socket, { type: "seat", table: id, key });
    }
  }

  // The total stays, in case they come back
  standUp(id, table, player) {
    delete table.players[player];
    delete table.claims[player];
    for (const [socket, me] of this.people()) {
      if (me.table !== id || me.player !== player) continue;
      socket.serializeAttachment({ ...me, table: null });
      send(socket, { type: "left", table: id });
      if (me.watch) send(socket, this.view(id, table, { ...me, table: null }));
    }
    this.changed(id, table);
  }

  unanswered(id, player) {
    for (const [socket, me] of this.people()) if (me.player === player) send(socket, { type: "unanswered", table: id });
  }

  hasSeat(player) {
    return [...this.tables.values()].some((t) => t.host === player || Object.hasOwn(t.players, player));
  }

  // Notes who left their seat and who came back, and drops the requests of those who went away
  checkSeats(leaving) {
    const people = this.people(leaving).map(([, me]) => me);
    const here = new Set(people.map((me) => `${me.table} ${me.player}`)), connected = new Set(people.map((me) => me.player));
    const awayNow = (player, id, before) => (here.has(`${id} ${player}`) ? null : before ?? Date.now());
    for (const [id, table] of this.tables) {
      const before = JSON.stringify(table);
      table.away = awayNow(table.host, id, table.away);
      for (const [player, p] of Object.entries(table.players)) p.away = awayNow(player, id, p.away);
      const asks = Object.keys(table.asks).length;
      for (const player of Object.keys(table.asks)) if (!connected.has(player)) delete table.asks[player];
      if (Object.keys(table.asks).length !== asks) this.tellHost(id, table);
      else if (JSON.stringify(table) !== before) this.save(id, table);
    }
  }

  // The table a message is about, for someone who sits there
  at(me, message) {
    need(isId(message.table), "message");
    const table = this.tables.get(message.table);
    need(table, "table");
    need(me.table === message.table, "seat");
    this.advance(message.table, table);
    return [message.table, table];
  }

  hosted(me, message) {
    const [id, table] = this.at(me, message);
    need(table.host === me.player, "host");
    return [id, table];
  }

  // The player whose total a message is about: one of the two has to be asking
  account(me, message) {
    const [id, table] = this.at(me, message);
    need(isId(message.player) && isWhole(message.amount, 1, MAX_BET), "message");
    need(table.host === me.player || message.player === me.player, "host");
    need(Object.hasOwn(table.players, message.player), "seat");
    return [id, table, message.player];
  }

  // Time

  phaseEnds(table) {
    if (table.lasts === null) return null;
    const ends = table.since + table.lasts / this.speedup, away = table.turn && table.players[table.turn.player].away;
    // Nobody waits long for someone who isn't there
    return away ? Math.min(ends, Math.max(away, table.since) + AWAY_TURN / this.speedup) : ends;
  }

  // lasts: null when it goes on until someone does something
  begin(table, phase, lasts = null) { [table.phase, table.since, table.lasts] = [phase, Date.now(), lasts]; }

  // Goes on to the next part of the round when it is time
  advance(id, table) {
    const ends = this.phaseEnds(table);
    if (ends === null || ends > Date.now()) return;
    if (table.phase === "paying") this.nextRound(table);
    else if (table.game === "blackjack") this.goOn(table);
    else if (table.phase === "closing") {
      table.result = draw(); // only now that nobody can bet any more
      this.begin(table, "rolling", ROLLING);
    } else {
      for (const [player, p] of Object.entries(table.players)) {
        const won = settle(amounts(p.bets), table.result);
        this.pay(table, player, won, total(p.bets));
      }
      table.last = [table.result, ...table.last].slice(0, REMEMBERED);
      table.result = null;
      this.begin(table, "paying", PAYING.roulette);
    }
    this.changed(id, table);
  }

  pay(table, player, won, bet) {
    const p = table.players[player], gain = won.back - bet;
    p.won = won;
    if (table.kind === "chips") p.chips += gain;
    else if (gain !== 0) table.owed[player] = (table.owed[player] ?? 0) + gain;
  }

  nextRound(table) {
    for (const p of Object.values(table.players)) [p.bets, p.hands, p.won] = [{}, [], null];
    [table.dealer, table.shoe, table.turn, table.shown] = [null, null, null, false];
    this.begin(table, "open");
  }

  // Blackjack: bets, cards for everyone, decisions one after the other, the dealer's cards, and paying
  goOn(table) {
    if (table.phase === "closing") {
      const playing = Object.values(table.players).filter((p) => total(p.bets) > 0).length;
      if (playing === 0) return this.nextRound(table);
      blackjack.deal(table);
      this.begin(table, "dealing", 2 * (playing + 1) * CARD + 900);
    } else if (table.phase === "dealer") {
      for (const [player, p] of Object.entries(table.players)) {
        const back = blackjack.settle(p, table.dealer);
        this.pay(table, player, { back, bets: [] }, blackjack.staked(p));
      }
      this.begin(table, "paying", PAYING.blackjack);
    } else {
      if (table.phase === "playing") blackjack.act(table, "stand"); // the time is up
      this.askNext(table);
    }
  }

  askNext(table) {
    // With a blackjack the dealer doesn't let anyone play
    if (!blackjack.dealerHasBlackjack(table) && blackjack.nextTurn(table)) return this.begin(table, "playing", TURN);
    table.turn = null;
    this.begin(table, "dealer", 1700 + blackjack.playDealer(table) * DRAWN);
  }

  // One alarm covers whatever is due first
  setTimer() {
    const due = [];
    for (const t of this.tables.values()) {
      due.push(Date.now() + CHECK_TIME / this.speedup, ...Object.values(t.asks).map((ask) => ask.until));
      const ends = this.phaseEnds(t);
      // A round that has started is finished before anyone loses a seat
      if (ends !== null) due.push(ends);
      else due.push(...[t, ...Object.values(t.players)].filter((x) => x.away !== null).map((x) => x.away + AWAY_TIME / this.speedup));
    }
    if (due.length) this.ctx.storage.setAlarm(Math.ceil(Math.min(...due)));
    else this.ctx.storage.deleteAlarm();
  }

  alarm() {
    this.checkSeats();
    const now = Date.now(), tooLong = (x) => x.away !== null && x.away + AWAY_TIME / this.speedup <= now;
    for (const [id, table] of this.tables) {
      this.advance(id, table);
      for (const [player, ask] of Object.entries(table.asks)) {
        if (ask.until > now) continue;
        delete table.asks[player];
        this.unanswered(id, player);
        this.tellHost(id, table);
      }
      if (table.phase !== "open") continue;
      if (tooLong(table)) this.remove(id);
      else for (const [player, p] of Object.entries(table.players)) if (player !== table.host && tooLong(p)) this.standUp(id, table, player);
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
    need(isId(m.player) && isBool(m.watch), "message");
    socket.serializeAttachment(me = { player: m.player, watch: m.watch, table: null, asked: [] });
    this.checkSeats(); // in case a server restart cut people off unnoticed
    send(socket, { type: "welcome" });
    if (me.watch) for (const [id, table] of this.tables) send(socket, this.view(id, table, me));
  },

  open(socket, m, me) {
    const gil = m.kind === "gil";
    need(isSpot(m) && isBool(m.visible) && typeof m.game === "string" && Object.hasOwn(SEATS, m.game) && (gil || m.kind === "chips") && Object.hasOwn(LOWEST, m.style), "message");
    need(!gil || (VALUES.includes(m.low) && m.low >= LOWEST[m.style] && m.low <= HIGHEST[m.style] && isWhole(m.high, m.low, MAX_BET)), "message");
    need(!this.hasSeat(me.player), "playing");
    need(this.tables.size < MAX_TABLES, "full");
    const [id, key] = [newId(), newId()];
    const table = {
      host: me.player, key, game: m.game, kind: m.kind, style: m.style, low: gil ? m.low : LOWEST[m.style], high: gil ? m.high : null, visible: m.visible,
      position: m.position, rotation: m.rotation, legs: m.legs,
      phase: "open", since: Date.now(), lasts: null, result: null, last: [], dealer: null, shown: false, shoe: null, turn: null, steps: 0, away: null, players: {}, owed: {}, claims: {}, asks: {},
    };
    // At a gil table the host is the bank, so they don't play
    if (gil) this.sitDown(id, key, [socket]);
    else this.seat(id, table, me.player, key, [socket]);
    this.changed(id, table, true);
  },

  sit(socket, m, me) {
    need(isId(m.table) && isId(m.key), "message");
    const table = this.tables.get(m.table);
    need(table, "table");
    const key = table.host === me.player ? table.key : Object.hasOwn(table.players, me.player) ? table.players[me.player].key : null;
    need(key === m.key, "seat");
    socket.serializeAttachment(me = { ...me, table: m.table });
    this.checkSeats();
    this.advance(m.table, table);
    send(socket, this.view(m.table, table, me));
  },

  join(socket, m, me) {
    need(isId(m.table), "message");
    const table = this.tables.get(m.table);
    need(table, "table");
    need(!this.hasSeat(me.player), "playing");
    need(Object.keys(table.players).length < SEATS[table.game], "full");
    const minuteAgo = Date.now() - MINUTE;
    me.asked = me.asked.filter((t) => t > minuteAgo);
    need(me.asked.length < MAX_ASKS_PER_MINUTE, "slow");
    me.asked.push(Date.now());
    socket.serializeAttachment(me);
    // Asking again after a no looks the same as the first time, but the host isn't bothered twice in a minute
    if (!Object.hasOwn(table.asks, me.player)) {
      for (const [id, other] of this.tables)
        if (Object.hasOwn(other.asks, me.player)) {
          delete other.asks[me.player];
          this.tellHost(id, other);
        }
      table.asks[me.player] = { until: Date.now() + ASK_TIME / this.speedup, dead: false };
      this.tellHost(m.table, table);
    }
    send(socket, { type: "asked", table: m.table });
  },

  answer(socket, m, me) {
    const [id, table] = this.hosted(me, m);
    need(isId(m.player) && isBool(m.accept), "message");
    need(Object.hasOwn(table.asks, m.player) && !table.asks[m.player].dead, "ask");
    if (!m.accept) {
      table.asks[m.player].dead = true; // it only runs out, so the other can't tell
      return this.tellHost(id, table);
    }
    need(Object.keys(table.players).length < SEATS[table.game], "full");
    const sockets = this.people().filter(([, who]) => who.player === m.player && who.table === null).map(([s]) => s);
    delete table.asks[m.player];
    if (sockets.length && !this.hasSeat(m.player)) this.seat(id, table, m.player, newId(), sockets);
    this.changed(id, table);
  },

  leave(socket, m, me) {
    const [id, table] = this.at(me, m);
    need(table.host !== me.player, "host");
    need(table.phase === "open", "closed");
    this.standUp(id, table, me.player);
  },

  remove(socket, m, me) {
    const [id, table] = this.hosted(me, m);
    need(isId(m.player), "message");
    need(m.player !== table.host, "host");
    need(Object.hasOwn(table.players, m.player), "seat");
    need(table.phase === "open", "closed");
    this.standUp(id, table, m.player);
  },

  move(socket, m, me) {
    const [id, table] = this.hosted(me, m);
    need(isSpot(m), "message");
    need(table.phase === "open", "closed");
    [table.position, table.rotation, table.legs] = [m.position, m.rotation, m.legs];
    this.changed(id, table, true);
  },

  bet(socket, m, me) {
    const [id, table] = this.at(me, m);
    need(Object.hasOwn(table.players, me.player), "seat");
    const player = table.players[me.player];
    need(isBets(m.bets, table.game) && Number.isSafeInteger(m.count), "message");
    need(table.phase === "open" || table.phase === "closing", "closed");
    need(Object.values(m.bets).every((chips) => chips.every((count, i) => count === 0 || (VALUES[i] >= table.low && VALUES[i] <= HIGHEST[table.style]))), "limits");
    if (table.kind === "gil") need(total(m.bets) <= table.high, "limits");
    else need(total(m.bets) <= player.chips, "chips");
    [player.bets, player.count] = [m.bets, m.count];
    this.changed(id, table);
  },

  spin(socket, m, me) {
    const [id, table] = this.hosted(me, m);
    need(table.game === "roulette", "message");
    need(table.phase === "open", "closed");
    this.begin(table, "closing", CLOSING);
    this.changed(id, table);
  },

  deal(socket, m, me) {
    const [id, table] = this.hosted(me, m);
    need(table.game === "blackjack", "message");
    need(table.phase === "open", "closed");
    const players = Object.values(table.players);
    need(players.some((p) => total(p.bets) > 0), "bets");
    // Alone at the table, there is nobody to wait for
    this.begin(table, "closing", players.length === 1 && Object.hasOwn(table.players, table.host) ? 0 : CLOSING);
    if (table.lasts === 0) this.advance(id, table);
    else this.changed(id, table);
  },

  act(socket, m, me) {
    const [id, table] = this.at(me, m);
    need(typeof m.do === "string" && Number.isSafeInteger(m.step), "message");
    need(table.turn?.player === me.player && table.turn.step === m.step, "turn");
    need(blackjack.can(table).includes(m.do), "turn");
    blackjack.act(table, m.do);
    this.askNext(table);
    this.changed(id, table);
  },

  paid(socket, m, me) {
    const [id, table, player] = this.account(me, m);
    const owed = table.owed[player] ?? 0;
    need(m.amount <= Math.abs(owed), "amount");
    need((table.claims[player]?.by ?? me.player) === me.player, "claim");
    // The change is fixed now, because more rounds can be played before the other one answers
    table.claims[player] = { by: me.player, amount: m.amount, change: owed > 0 ? -m.amount : m.amount };
    this.tellBoth(id, table, player);
  },

  confirm(socket, m, me) {
    const [id, table, player] = this.account(me, m);
    need(isBool(m.yes), "message");
    const claim = table.claims[player];
    need(claim?.amount === m.amount, "amount");
    need(!m.yes || claim.by !== me.player, "claim");
    if (m.yes) table.owed[player] += claim.change;
    delete table.claims[player];
    this.tellBoth(id, table, player);
  },

  close(socket, m, me) {
    const [id, table] = this.hosted(me, m);
    // Otherwise a host could see the number and leave without paying
    need(table.phase === "open", "closed");
    this.remove(id);
  },
};
