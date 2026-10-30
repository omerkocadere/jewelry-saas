// What every price-screen load tool needs before it measures anything: a TenantAdmin session, a TV
// paired to the tenant's first store, and a way to remove that screen again. Shared so the tools pair
// exactly the way a real TV does, and so a change to the pairing flow is made once.

/** The TenantAdmin's credentials from the environment (see CLAUDE.md), or exit. Never printed. */
export function adminCredentials() {
  const email = process.env.KUYUMSMART_TENANTADMIN_EMAIL;
  const password = process.env.KUYUMSMART_SHARED_PASSWORD;
  if (!email || !password) {
    console.error('Set KUYUMSMART_TENANTADMIN_EMAIL and KUYUMSMART_SHARED_PASSWORD.');
    process.exit(2);
  }
  return { email, password };
}

/** Cookies by hand: the auth cookies are Secure, and a local backend is plain http. */
export function jar() {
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

/**
 * How long one JSON call may take, body included. A backend that accepts and never answers otherwise
 * holds a tool open for good. The SSE streams are opened with their own fetch and have no such limit —
 * they are meant to stay open.
 */
const CALL_TIMEOUT_MS = 20_000;

/** One JSON call under a cookie jar. */
export async function call(base, cookies, method, path, body) {
  let response;
  let text;
  try {
    response = await fetch(base + path, {
      method,
      headers: { 'content-type': 'application/json', cookie: cookies.header() },
      body: body === undefined ? undefined : JSON.stringify(body),
      signal: AbortSignal.timeout(CALL_TIMEOUT_MS),
    });
    cookies.take(response);
    text = await response.text();
  } catch (error) {
    if (error.name === 'TimeoutError')
      throw new Error(`${method} ${path} got no answer within ${CALL_TIMEOUT_MS / 1000} s`, { cause: error });
    throw error;
  }
  let parsed = null;
  try {
    parsed = text ? JSON.parse(text) : null;
  } catch {
    parsed = text;
  }
  return { status: response.status, body: parsed };
}

async function login(base, admin, { email, password }) {
  const response = await call(base, admin, 'POST', '/api/Users/login', { email, password });
  if (response.status >= 300) throw new Error(`login failed: ${response.status}`);
}

/**
 * Pairs one TV the way a real one pairs: it opens a code, the admin claims it for the tenant's first
 * store, the TV collects its cookie.
 * @returns {{ screenId: number, tv: ReturnType<typeof jar> }}
 */
export async function pairScreen(base, credentials, name) {
  const admin = jar();
  const tv = jar();

  await login(base, admin, credentials);
  const stores = await call(base, admin, 'GET', '/api/Stores');
  const ticket = await call(base, tv, 'POST', '/api/PriceScreens/screen/pairing');
  if (ticket.status !== 200) throw new Error(`opening a code failed: ${ticket.status}`);

  const paired = await call(base, admin, 'POST', '/api/PriceScreens', {
    code: ticket.body.code,
    storeId: stores.body[0].id,
    name,
  });
  if (paired.status !== 201) throw new Error(`pairing failed: ${paired.status}`);

  const collected = await call(base, tv, 'POST', '/api/PriceScreens/screen/pairing/complete', {
    code: ticket.body.code,
    secret: ticket.body.secret,
  });
  if (collected.body?.paired !== true) throw new Error(`collecting the cookie failed: ${collected.status}`);

  return { screenId: paired.body, tv };
}

/**
 * Removes the screen under a fresh login: the account allows one session, so any login during the run
 * (a person checking the admin screen) has ended the one the run started with.
 */
export async function removeScreen(base, credentials, screenId) {
  const admin = jar();
  await login(base, admin, credentials);
  const removed = await call(base, admin, 'DELETE', `/api/PriceScreens/${screenId}`);
  console.log(
    removed.status < 300
      ? `removed screen ${screenId}`
      : `could NOT remove screen ${screenId} (${removed.status}) — remove it from /admin/price-screens`,
  );
  return removed.status < 300;
}

/**
 * Reads a server-sent-event response, calling `onEvent(type, data, receivedAt)` per frame with the
 * frame's arrival on the high-resolution clock.
 */
export async function readEvents(response, onEvent) {
  const decoder = new TextDecoder();
  let buffer = '';
  for await (const chunk of response.body) {
    const receivedAt = performance.now();
    buffer += decoder.decode(chunk, { stream: true });
    let end;
    while ((end = buffer.indexOf('\n\n')) >= 0) {
      const frame = buffer.slice(0, end);
      buffer = buffer.slice(end + 2);
      const type = /^event: ?(.*)$/m.exec(frame)?.[1];
      const data = [...frame.matchAll(/^data: ?(.*)$/gm)].map((m) => m[1]).join('\n');
      onEvent(type, data, receivedAt);
    }
  }
}
