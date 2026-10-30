#!/usr/bin/env node
// Holds N price-screen SSE streams open against a running backend and reports what they receive.
//
//   node tools/load-tests/price-screen-streams.mjs --count 300 --minutes 30
//
// Pairs one screen as the TenantAdmin (KUYUMSMART_TENANTADMIN_EMAIL / KUYUMSMART_SHARED_PASSWORD),
// opens `count` streams under that screen's cookie over `ramp` seconds, prints a line a minute, and
// removes the screen at the end. One screen is the point, not a shortcut: every stream of one tenant
// shares one cached board per rate copy, so the database load must not grow with the stream count.
// See README.md beside this file for what to watch on the server while it runs.

import { adminCredentials, pairScreen, readEvents, removeScreen } from './price-screen-session.mjs';

const args = Object.fromEntries(
  process.argv.slice(2).reduce((pairs, arg, i, all) => {
    if (arg.startsWith('--')) pairs.push([arg.slice(2), all[i + 1]]);
    return pairs;
  }, []),
);

const base = args.base ?? 'http://localhost:5122';
const count = Number(args.count ?? 300);
const minutes = Number(args.minutes ?? 30);
const rampSeconds = Number(args.ramp ?? 120);

const credentials = adminCredentials();
const { screenId, tv } = await pairScreen(base, credentials, 'load-test');
console.log(`paired screen ${screenId}; opening ${count} streams over ${rampSeconds}s for ${minutes} min`);

const stats = { open: 0, opened: 0, boards: 0, pings: 0, closed: 0, errors: 0, refused: 0 };
const controllers = [];

async function stream() {
  const controller = new AbortController();
  controllers.push(controller);
  try {
    const response = await fetch(`${base}/api/PriceScreens/screen/stream`, {
      headers: { cookie: tv.header(), accept: 'text/event-stream' },
      signal: controller.signal,
    });
    if (response.status !== 200) {
      stats.refused++;
      return;
    }
    stats.open++;
    stats.opened++;
    await readEvents(response, (type) => {
      if (type === 'board') stats.boards++;
      else if (type === 'ping') stats.pings++;
    });
    stats.closed++;
  } catch (error) {
    if (error.name !== 'AbortError') stats.errors++;
  } finally {
    if (stats.open > 0) stats.open--;
  }
}

const started = Date.now();
const running = [];
for (let i = 0; i < count; i++) {
  running.push(stream());
  await new Promise((resolve) => setTimeout(resolve, (rampSeconds * 1000) / count));
}

const report = () => {
  const minute = ((Date.now() - started) / 60_000).toFixed(1);
  console.log(`[${minute} min] ${JSON.stringify(stats)}`);
};
const ticker = setInterval(report, 60_000);

await new Promise((resolve) => setTimeout(resolve, Math.max(0, minutes * 60_000 - (Date.now() - started))));
clearInterval(ticker);
report();

for (const controller of controllers) controller.abort();
await Promise.allSettled(running);
await removeScreen(base, credentials, screenId);
console.log(`SUMMARY ${JSON.stringify({ count, minutes, ...stats })}`);
process.exit(stats.errors || stats.refused || stats.opened < count ? 1 : 0);
