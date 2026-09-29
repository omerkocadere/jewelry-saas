#!/usr/bin/env node
// Measures how long a new exchange-rate row takes to reach a TV: from the INSERT to the first board
// the screen's stream sends that includes it.
//
//   node tools/load-tests/price-screen-latency.mjs --samples 20 --gap 6 --jitter 1
//
// Pairs one screen as the TenantAdmin, opens its stream, then per sample writes one Provider-1
// HAS_ALTIN row to the LOCAL TEST database — the latest row's buy and sell moved by ±0.50 TL, up and
// down in turn, stamped RateDate = QueryDate = SYSDATETIMEOFFSET() — and times the first board whose
// PricesAsOf is that row's QueryDate or newer. At the end it deletes every row it wrote (by Id) and
// removes the screen. See README.md beside this file.
//
// It writes only to KuyumSmartTest: the connection comes from ConnectionStrings__TestConnection in
// src/backend/Api/.env, is never printed, and the tool exits if its database is anything else.

import { spawn } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { adminCredentials, pairScreen, readEvents, removeScreen } from './price-screen-session.mjs';

const args = Object.fromEntries(
  process.argv.slice(2).reduce((pairs, arg, i, all) => {
    if (arg.startsWith('--')) pairs.push([arg.slice(2), all[i + 1]]);
    return pairs;
  }, []),
);

const base = args.base ?? 'http://localhost:5122';
const samples = Number(args.samples ?? 20);
const gapMs = Number(args.gap ?? 6) * 1000;
// A sample's wait is anchored on the board before it, and that board lands just after a watcher tick —
// so with a fixed gap every INSERT also lands just after one and waits out nearly the whole second:
// the worst case, twenty times. A random extra of up to one tick spreads the INSERTs across the tick.
// `--jitter 0` keeps the fixed gap, and so measures that worst case on purpose.
const jitterMs = Number(args.jitter ?? 1) * 1000;
const timeoutMs = Number(args.timeout ?? 15) * 1000;
const targetP95Ms = Number(args.target ?? 1500);

/** ±0.50 TL: a move the anomaly check (5 %) never questions. */
const STEP = 0.5;

// ---------------------------------------------------------------------------------------------------
// The test database, and only the test database
// ---------------------------------------------------------------------------------------------------

function testConnection() {
  const envPath = fileURLToPath(new URL('../../src/backend/Api/.env', import.meta.url));
  const line = /^ConnectionStrings__TestConnection=(.*)$/m.exec(readFileSync(envPath, 'utf8'))?.[1];
  if (!line) {
    console.error('ConnectionStrings__TestConnection is not in src/backend/Api/.env.');
    process.exit(2);
  }

  const parts = Object.fromEntries(
    line
      .trim()
      .replace(/^["']|["']$/g, '')
      .split(';')
      .filter((part) => part.includes('='))
      .map((part) => {
        const at = part.indexOf('=');
        return [part.slice(0, at).trim().toLowerCase(), part.slice(at + 1).trim()];
      }),
  );

  const database = parts['database'] ?? parts['initial catalog'];
  if (database !== 'KuyumSmartTest') {
    console.error('The test connection does not name KuyumSmartTest — refusing to write.');
    process.exit(2);
  }

  return {
    server: parts['server'] ?? parts['data source'] ?? parts['address'],
    database,
    user: parts['user id'] ?? parts['uid'] ?? parts['user'],
    password: parts['password'] ?? parts['pwd'],
  };
}

/**
 * One sqlcmd session held open for the whole run, so a sample's INSERT is one round trip rather than
 * a process start and a login. The password travels in SQLCMDPASSWORD, never on a command line.
 */
function openSql(connection) {
  const login = connection.user ? ['-U', connection.user] : ['-E'];
  const child = spawn(
    'sqlcmd',
    ['-S', connection.server, '-d', connection.database, ...login, '-C', '-b', '-W', '-h', '-1', '-s', '|'],
    { env: { ...process.env, SQLCMDPASSWORD: connection.password ?? '' } },
  );

  let output = '';
  let batch = 0;
  let pending = null;
  // Batches run one after another: Ctrl+C's DELETE may arrive while a sample's INSERT is still out.
  let tail = Promise.resolve();
  // Set once the session is gone — sqlcmd missing, exited on an error (-b), or its pipe broken. From
  // then on every batch fails at once with the reason, rather than hanging or throwing out of a stream.
  let dead = null;

  // sqlcmd's own messages can name the server or the login, and the tool never prints the connection.
  // Whole tokens only — a short login must not blank every matching letter — and the host on its own,
  // since sqlcmd writes it `host:port` or bare, never as the connection string's `host,port`.
  const secrets = [connection.server, connection.server?.split(/[,:\\]/)[0], connection.user, connection.password];
  const redact = (text) =>
    secrets
      .filter(Boolean)
      .map((secret) => new RegExp(`(?<![\\w.-])${secret.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}(?![\\w.-])`, 'g'))
      .reduce((clean, pattern) => clean.replace(pattern, '***'), text);

  const die = (reason) => {
    if (dead) return;
    dead = new Error(redact(reason));
    pending?.reject(dead);
    pending = null;
  };

  const settle = () => {
    if (!pending) return;
    const marker = `@@done:${pending.batch}`;
    const at = output.indexOf(marker);
    if (at < 0) return;
    const lines = output
      .slice(0, at)
      .split(/\r?\n/)
      .map((l) => l.trim())
      .filter(Boolean);
    output = output.slice(at + marker.length);
    const { resolve } = pending;
    pending = null;
    resolve({ lines, answeredAt: performance.now() });
  };

  child.stdout.on('data', (data) => {
    output += data;
    settle();
  });
  child.stderr.on('data', (data) => (output += data));
  child.on('error', (error) => die(`sqlcmd could not run: ${error.message}`));
  child.stdin.on('error', (error) => die(`sqlcmd's input closed: ${error.message}`));
  child.on('exit', (code, signal) =>
    die(`sqlcmd exited (${signal ?? code})${output.trim() ? `: ${output.trim()}` : ''}`),
  );

  return {
    /** Runs one batch; resolves with its output lines and the moment they arrived. */
    run(statements) {
      const result = tail.then(
        () =>
          new Promise((resolve, reject) => {
            if (dead) return reject(dead);
            batch++;
            pending = { batch, resolve, reject };
            child.stdin.write(`SET NOCOUNT ON;\n${statements}\nSELECT N'@@done:${batch}';\nGO\n`);
          }),
      );
      tail = result.catch(() => {});
      return result;
    },
    close() {
      if (!dead && child.stdin.writable) child.stdin.end('EXIT\n');
    },
  };
}

/** A datetimeoffset as 100-ns ticks since the epoch — precise enough to match a row's QueryDate exactly. */
function ticks(iso) {
  const match = /^(.*T\d\d:\d\d:\d\d)(?:\.(\d+))?(Z|[+-]\d\d:\d\d)$/.exec(iso);
  if (!match) throw new Error(`not an ISO timestamp: ${iso}`);
  const [, seconds, fraction = '', zone] = match;
  return BigInt(Date.parse(seconds + zone)) * 10_000n + BigInt((fraction + '0000000').slice(0, 7));
}

// ---------------------------------------------------------------------------------------------------
// The run
// ---------------------------------------------------------------------------------------------------

const credentials = adminCredentials();
const sql = openSql(testConnection());
const inserted = [];
/** The INSERT whose answer has not come back yet. */
let insertInFlight = null;
let screenId = null;
let streamAbort = null;

/** The newest Provider-1 HAS_ALTIN row, by the order the rate store picks the latest by. */
async function latestHas() {
  const { lines } = await sql.run(
    `SELECT TOP 1 BuyingPrice, SellingPrice FROM dbo.ExchangeRates
     WHERE Provider = 1 AND CurrencyCode = N'HAS_ALTIN' ORDER BY QueryDate DESC, Id DESC;`,
  );
  if (lines.length === 0) return null;
  const [buy, sell] = lines[0].split('|').map(Number);
  return { buy, sell };
}

/** Writes one HAS_ALTIN row; returns its Id, its QueryDate, and when the INSERT was sent and answered. */
async function insertHas(buy, sell) {
  const sentAt = performance.now();
  insertInFlight = sql.run(
    `DECLARE @now datetimeoffset(7) = SYSDATETIMEOFFSET();
     INSERT INTO dbo.ExchangeRates (Provider, CurrencyCode, BuyingPrice, SellingPrice, RateDate, QueryDate, SourceSymbol)
     OUTPUT INSERTED.Id, CONVERT(varchar(40), INSERTED.QueryDate, 127)
     VALUES (1, N'HAS_ALTIN', ${buy.toFixed(3)}, ${sell.toFixed(3)}, @now, @now, N'ALTIN');`,
  );
  // Left set if this rejects: the row's fate is then unknown, and the cleanup says so.
  const { lines, answeredAt } = await insertInFlight;
  const [id, queryDate] = lines[0].split('|');
  inserted.push(Number(id));
  insertInFlight = null;
  return { id: Number(id), queryDate: ticks(queryDate), sentAt, answeredAt };
}

/** How long a cleanup step waits on a session that neither answers nor dies — a dropped network. */
const CLEANUP_WAIT_MS = 30_000;

function within(ms, promise, what) {
  let timer;
  const timeout = new Promise((_, reject) => {
    timer = setTimeout(() => reject(new Error(`${what} got no answer within ${ms / 1000} s`)), ms);
  });
  return Promise.race([promise, timeout]).finally(() => clearTimeout(timer));
}

/** Deletes the rows the run wrote. Never throws: a failure prints the ids, for a hand to remove. */
async function deleteRows() {
  // An INSERT still out lands before the list is taken, so its row is in it.
  const lastLanded = await within(CLEANUP_WAIT_MS, insertInFlight ?? Promise.resolve(), 'the last INSERT').then(
    () => true,
    () => false,
  );
  if (!lastLanded)
    console.error(
      'rows: the last INSERT got no answer — if it landed, its row is in no list here: look for the newest ' +
        "Provider 1 HAS_ALTIN row with SourceSymbol 'ALTIN' and RateDate = QueryDate",
    );

  if (inserted.length === 0) {
    console.log('rows: none written');
    return lastLanded;
  }

  const ids = [...inserted];
  try {
    const { lines } = await within(
      CLEANUP_WAIT_MS,
      sql.run(
        `DELETE FROM dbo.ExchangeRates
         WHERE Id IN (${ids.join(',')}) AND Provider = 1 AND CurrencyCode = N'HAS_ALTIN' AND SourceSymbol = N'ALTIN';
         SELECT @@ROWCOUNT;`,
      ),
      'the DELETE',
    );
    console.log(`rows: deleted ${lines[0]} of ${ids.length} written (ids ${ids.join(', ')})`);
    inserted.length = 0;
    return lastLanded;
  } catch (error) {
    console.error(`rows: could NOT delete the ${ids.length} written — ${error.message}`);
    console.error(`rows: remove them from KuyumSmartTest dbo.ExchangeRates by hand: Id IN (${ids.join(', ')})`);
    return false;
  }
}

/** Removes the run's screen. Never throws: a failure says where to remove it by hand. */
async function removeOwnScreen() {
  if (screenId === null) return true;
  try {
    // A backend that takes the request and never answers must not hold the cleanup open either.
    if (!(await within(CLEANUP_WAIT_MS, removeScreen(base, credentials, screenId), 'screen removal'))) return false;
    screenId = null;
    return true;
  } catch (error) {
    console.error(`could NOT remove screen ${screenId} (${error.message}) — remove it from /admin/price-screens`);
    return false;
  }
}

let cleaning = null;

/**
 * Deletes the rows and removes the screen — side by side and each on its own, so a dead database
 * session never keeps the screen and a failed removal never keeps the rows. Runs once, however many
 * times it is asked (Ctrl+C during the final cleanup). Resolves true when both are gone.
 */
function cleanUp() {
  cleaning ??= (async () => {
    streamAbort?.abort();
    const [rows, screen] = await Promise.all([deleteRows(), removeOwnScreen()]);
    sql.close();
    return rows && screen;
  })();
  return cleaning;
}

process.on('SIGINT', () => {
  console.log('interrupted — cleaning up');
  cleanUp().finally(() => process.exit(130));
});

// Every board the stream sends, with its PricesAsOf in ticks and its arrival time.
const boards = [];
let boardArrived = () => {};

function percentile(sorted, p) {
  // Nearest rank: the smallest value at or above p of the samples.
  return sorted[Math.max(0, Math.ceil((p / 100) * sorted.length) - 1)];
}

const results = [];
let cleaned = false;
let stopped = null;

try {
  const paired = await pairScreen(base, credentials, 'latency-test');
  screenId = paired.screenId;
  console.log(`paired screen ${screenId}`);

  streamAbort = new AbortController();
  const response = await fetch(`${base}/api/PriceScreens/screen/stream`, {
    headers: { cookie: paired.tv.header(), accept: 'text/event-stream' },
    signal: streamAbort.signal,
  });
  if (response.status !== 200) throw new Error(`stream refused: ${response.status}`);

  readEvents(response, (type, data, receivedAt) => {
    if (type !== 'board') return;
    const board = JSON.parse(data);
    boards.push({ asOf: board.pricesAsOf ? ticks(board.pricesAsOf) : null, receivedAt });
    boardArrived();
  }).catch((error) => {
    if (error.name !== 'AbortError') console.error(`stream failed: ${error.message}`);
  });

  // The first board comes on connect.
  while (boards.length === 0) await new Promise((resolve) => (boardArrived = resolve));

  if ((await latestHas()) === null) {
    // An empty table: one base row to move from, deleted at the end with the rest.
    await insertHas(4000, 4020);
    console.log('no HAS_ALTIN row — wrote a base row');
  }

  for (let i = 1; i <= samples; i++) {
    await new Promise((resolve) => setTimeout(resolve, gapMs + Math.random() * jitterMs));

    const latest = await latestHas();
    const step = i % 2 === 1 ? STEP : -STEP;
    const seen = boards.length;
    const row = await insertHas(latest.buy + step, latest.sell + step);

    // The first board after the INSERT that shows this row — or a newer one the feed wrote meanwhile,
    // which the screen could only show once it had caught up past ours.
    const deadline = row.sentAt + timeoutMs;
    let hit = null;
    while (!hit && performance.now() < deadline) {
      hit = boards.slice(seen).find((board) => board.asOf !== null && board.asOf >= row.queryDate) ?? null;
      if (!hit)
        await Promise.race([
          new Promise((resolve) => (boardArrived = resolve)),
          new Promise((resolve) => setTimeout(resolve, deadline - performance.now())),
        ]);
    }

    const result = hit
      ? {
          sample: i,
          id: row.id,
          fromSentMs: Math.round(hit.receivedAt - row.sentAt),
          fromAnsweredMs: Math.round(hit.receivedAt - row.answeredAt),
          insertRoundTripMs: Math.round(row.answeredAt - row.sentAt),
          board: hit.asOf === row.queryDate ? 'ours' : 'newer (feed)',
        }
      : { sample: i, id: row.id, fromSentMs: null, board: 'none within timeout' };
    results.push(result);
    console.log(JSON.stringify(result));
  }
} catch (error) {
  // The reason, once and plainly — the samples so far still reach the summary below.
  stopped = error.message;
  console.error(`run stopped: ${stopped}`);
} finally {
  cleaned = await cleanUp();
}

const measured = results.filter((r) => r.fromSentMs !== null).map((r) => r.fromSentMs);
const sorted = [...measured].sort((a, b) => a - b);
const summary = {
  samples: results.length,
  measured: measured.length,
  missed: results.length - measured.length,
  ours: results.filter((r) => r.board === 'ours').length,
  p50Ms: sorted.length ? percentile(sorted, 50) : null,
  p95Ms: sorted.length ? percentile(sorted, 95) : null,
  maxMs: sorted.length ? sorted.at(-1) : null,
  minMs: sorted.length ? sorted[0] : null,
  targetP95Ms,
  gapMs,
  jitterMs,
  cleaned,
  stopped,
};
console.log(`SUMMARY ${JSON.stringify(summary)}`);
process.exit(cleaned && !stopped && summary.missed === 0 && summary.p95Ms !== null && summary.p95Ms <= targetP95Ms ? 0 : 1);
