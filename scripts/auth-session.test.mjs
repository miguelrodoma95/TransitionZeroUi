import assert from "node:assert/strict";
import { test } from "node:test";
import { build } from "esbuild";

const compiled = await build({
  entryPoints: ["src/services/authService.ts"],
  bundle: true,
  write: false,
  platform: "node",
  format: "esm",
  define: { "import.meta.env.VITE_API_BASE_URL": '"https://api.test"' },
});
let moduleId = 0;
const prefix = "transitionzero.auth.";

async function setup(expiresAt = Date.now() - 1) {
  const values = new Map([
    [prefix + "access-token", "old-access"],
    [prefix + "refresh-token", "old-refresh"],
    [prefix + "email", "athlete@example.com"],
    [prefix + "expires-at", String(expiresAt)],
  ]);
  const window = new EventTarget();
  window.localStorage = {
    getItem: (key) => values.get(key) ?? null,
    setItem: (key, value) => values.set(key, String(value)),
    removeItem: (key) => values.delete(key),
  };
  globalThis.window = window;
  Object.defineProperty(globalThis, "navigator", { value: {}, configurable: true });
  const url = `data:text/javascript;base64,${Buffer.from(compiled.outputFiles[0].text).toString("base64")}#${moduleId++}`;
  return { auth: await import(url), values, window };
}

function json(body, status = 200) {
  return new Response(JSON.stringify(body), { status, headers: { "content-type": "application/json" } });
}

const tokens = { accessToken: "new-access", refreshToken: "new-refresh", expiresIn: 3600, tokenType: "Bearer" };

test("duplicate-trip problem preserves its existing trip ID", async () => {
  const { auth } = await setup(Date.now() + 600_000);
  globalThis.fetch = async () => json({ title: "You already have a trip for this race", existingTripId: "trip-123" }, 409);
  await assert.rejects(auth.request("/api/trips", {}, true), (error) =>
    error instanceof auth.AuthApiError && error.status === 409 && error.existingTripId === "trip-123");
});

test("expired access is refreshed once before parallel data requests", async () => {
  const { auth, values } = await setup();
  const calls = [];
  globalThis.fetch = async (url, options) => {
    calls.push([url, new Headers(options.headers).get("Authorization")]);
    if (url.endsWith("/api/auth/refresh")) {
      assert.equal(JSON.parse(options.body).refreshToken, "old-refresh");
      await new Promise((resolve) => setTimeout(resolve, 10));
      return json(tokens);
    }
    return json({ ok: true });
  };
  await Promise.all([auth.request("/one", {}, true), auth.request("/two", {}, true)]);
  assert.deepEqual(calls.map(([url]) => url), ["https://api.test/api/auth/refresh", "https://api.test/one", "https://api.test/two"]);
  assert.deepEqual(calls.slice(1).map(([, authorization]) => authorization), ["Bearer new-access", "Bearer new-access"]);
  assert.equal(values.get(prefix + "refresh-token"), "new-refresh");
  assert.ok(Number(values.get(prefix + "expires-at")) > Date.now() + 3_500_000);
});

test("parallel and late 401 responses share one refresh and retry with the new token", async () => {
  const { auth } = await setup(Date.now() + 600_000);
  let refreshes = 0;
  let oldRequests = 0;
  let retries = 0;
  globalThis.fetch = async (url, options) => {
    if (url.endsWith("/api/auth/refresh")) {
      refreshes++;
      await new Promise((resolve) => setTimeout(resolve, 10));
      return json(tokens);
    }
    if (new Headers(options.headers).get("Authorization") === "Bearer old-access") {
      oldRequests++;
      if (url.endsWith("/late")) await new Promise((resolve) => setTimeout(resolve, 40));
      return json({}, 401);
    }
    retries++;
    return json({ ok: true });
  };
  await Promise.all(["/one", "/two", "/late"].map((path) => auth.request(path, {}, true)));
  assert.equal(oldRequests, 3);
  assert.equal(refreshes, 1);
  assert.equal(retries, 3);
});

test("separate tabs coordinate refresh through the browser lock", async () => {
  const first = await setup();
  const second = await setup();
  globalThis.window = first.window;
  let queue = Promise.resolve();
  Object.defineProperty(globalThis, "navigator", {
    configurable: true,
    value: { locks: { request: (_name, callback) => {
      const result = queue.then(callback);
      queue = result.then(() => undefined, () => undefined);
      return result;
    } } },
  });
  let refreshes = 0;
  globalThis.fetch = async (url) => {
    if (url.endsWith("/api/auth/refresh")) {
      refreshes++;
      await new Promise((resolve) => setTimeout(resolve, 10));
      return json(tokens);
    }
    return json({ ok: true });
  };
  await Promise.all([first.auth.request("/one", {}, true), second.auth.request("/two", {}, true)]);
  assert.equal(refreshes, 1);
  assert.equal(first.values.get(prefix + "refresh-token"), "new-refresh");
});

test("sign-in stores expiry and refresh starts inside the two-minute window", async () => {
  const { auth, values } = await setup();
  let refreshes = 0;
  globalThis.fetch = async (url) => {
    if (url.endsWith("/api/auth/refresh")) refreshes++;
    return json(tokens);
  };
  await auth.login(" Athlete@Example.com ", "password");
  assert.equal(values.get(prefix + "email"), "athlete@example.com");
  assert.ok(Number(values.get(prefix + "expires-at")) > Date.now() + 3_500_000);
  values.set(prefix + "expires-at", String(Date.now() + 121_000));
  await auth.refreshIfNeeded();
  assert.equal(refreshes, 0);
  values.set(prefix + "expires-at", String(Date.now() + 119_000));
  await auth.refreshIfNeeded();
  assert.equal(refreshes, 1);
});

test("rejected refresh clears session and emits expiry; transient failure preserves it", async () => {
  const { auth, values, window } = await setup();
  let expired = 0;
  window.addEventListener(auth.SESSION_EXPIRED_EVENT, () => expired++);
  globalThis.fetch = async () => json({}, 503);
  await assert.rejects(auth.request("/data", {}, true), auth.AuthApiError);
  assert.equal(values.get(prefix + "refresh-token"), "old-refresh");
  assert.equal(expired, 0);
  globalThis.fetch = async () => json({}, 401);
  await assert.rejects(auth.request("/data", {}, true), auth.SessionExpiredError);
  assert.equal(expired, 1);
  for (const key of ["access-token", "refresh-token", "expires-at", "email"]) assert.equal(values.has(prefix + key), false);
});

test("a second 401 is not retried again", async () => {
  const { auth } = await setup(Date.now() + 600_000);
  let refreshes = 0;
  let requests = 0;
  globalThis.fetch = async (url) => {
    if (url.endsWith("/api/auth/refresh")) {
      refreshes++;
      return json(tokens);
    }
    requests++;
    return json({}, 401);
  };
  await assert.rejects(auth.request("/data", {}, true), auth.AuthApiError);
  assert.equal(refreshes, 1);
  assert.equal(requests, 2);
});

test("a refresh completing after sign-out cannot restore the session", async () => {
  const { auth, values } = await setup();
  let finishRefresh;
  globalThis.fetch = () => new Promise((resolve) => { finishRefresh = resolve; });
  const pending = auth.refresh();
  auth.clearSession();
  finishRefresh(json(tokens));
  await assert.rejects(pending, auth.SessionExpiredError);
  assert.equal(values.has(prefix + "access-token"), false);
  assert.equal(values.has(prefix + "refresh-token"), false);
});

test("only login credential failures use credential-specific copy", async () => {
  const { auth } = await setup();
  globalThis.fetch = async () => json({}, 401);
  await assert.rejects(auth.login("athlete@example.com", "password"), auth.InvalidCredentialsError);
  assert.notEqual(auth.getAuthErrorMessage(new auth.AuthApiError("Unauthorized", 401)), "Invalid email or password.");
});
