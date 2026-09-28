#!/usr/bin/env node
// Holds N price-screen SSE streams open against a running backend and reports what they receive.
//
//   node tools/load-tests/price-screen-streams.mjs --count 300 --minutes 30
//
// Pairs one screen as the TenantAdmin (KUYUMSMART_TENANTADMIN_EMAIL / KUYUMSMART_SHARED_PASSWORD),
// opens `count` streams under that screen's cookie over `ramp` seconds, prints a line a minute, and
// removes the screen at the end. One screen is the point, not a shortcut: every stream of one shop
// shares one cached price-up per tick, so the database load must not grow with the stream count.
// See README.md beside this file for what to watch on the server while it runs.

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

const email = process.env.KUYUMSMART_TENANTADMIN_EMAIL;
const password = process.env.KUYUMSMART_SHARED_PASSWORD;
if (!email || !password) {
  console.error('Set KUYUMSMART_TENANTADMIN_EMAIL and KUYUMSMART_SHARED_PASSWORD.');
  process.exit(2);
}

/** Cookies by hand: the auth cookies are Secure, and a local backend is plain http. */
function jar() {
  const cookies = new Map();
  return {
    header: () => [...cookies].map(([k, v]) => `${k}=${v}`).join('; '),
    take(response) {
      for (const line of response.headers.getSetCookie()) {
        const [pair] = line.split(';');
        const [name, value] = pair.split('=');
        if (value) cookies.set(name, value);
        else cookies.delete(name);
      }
    },
  };
}

async function call(cookies, method, path, body) {
  const response = await fetch(base + path, {
    method,
    headers: { 'content-type': 'application/json', cookie: cookies.header() },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  cookies.take(response);
  const text = await response.text();
  return { status: response.status, body: text ? JSON.parse(text) : null };
}

const admin = jar();
const tv = jar();

const login = await call(admin, 'POST', '/api/Users/login', { email, password });
if (login.status >= 300) throw new Error(`login failed: ${login.status}`);
const stores = await call(admin, 'GET', '/api/Stores');
const ticket = await call(tv, 'POST', '/api/PriceScreens/screen/pairing');
const paired = await call(admin, 'POST', '/api/PriceScreens', {
  code: ticket.body.code,
  storeId: stores.body[0].id,
  name: 'load-test',
});
if (paired.status !== 201) throw new Error(`pairing failed: ${paired.status}`);
const screenId = paired.body;
await call(tv, 'POST', '/api/PriceScreens/screen/pairing/complete', { code: ticket.body.code, secret: ticket.body.secret });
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
    const decoder = new TextDecoder();
    let buffer = '';
    for await (const chunk of response.body) {
      buffer += decoder.decode(chunk, { stream: true });
      let end;
      while ((end = buffer.indexOf('\n\n')) >= 0) {
        const frame = buffer.slice(0, end);
        buffer = buffer.slice(end + 2);
        const event = /^event: ?(.*)$/m.exec(frame)?.[1];
        if (event === 'board') stats.boards++;
        else if (event === 'ping') stats.pings++;
      }
    }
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
// A fresh login: the account allows one session, so any login during the run (a person checking the
// admin screen) has ended the one the run started with.
await call(admin, 'POST', '/api/Users/login', { email, password });
const removed = await call(admin, 'DELETE', `/api/PriceScreens/${screenId}`);
console.log(
  removed.status < 300
    ? `removed screen ${screenId}`
    : `could NOT remove screen ${screenId} (${removed.status}) — remove it from /admin/price-screens`,
);
console.log(`SUMMARY ${JSON.stringify({ count, minutes, ...stats })}`);
process.exit(stats.errors || stats.refused || stats.opened < count ? 1 : 0);
