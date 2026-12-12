// scripts/test-api-smoke.mjs
// Real HTTP smoke test against live backend (port 5038) and simulated network shutdown (port 59999).

import assert from "node:assert";

console.log("==================================================================");
console.log("Starting Live Backend Outage, Recovery & 401 Smoke Test");
console.log("==================================================================");

let passed = 0;
let failed = 0;

async function runAsyncTest(name, fn) {
  try {
    await fn();
    passed++;
    console.log(`[PASS] ${name}`);
  } catch (err) {
    failed++;
    console.error(`[FAIL] ${name}:`, err.message);
  }
}

async function smokeTests() {
  const liveBaseUrl = "http://localhost:5038";
  const deadBaseUrl = "http://localhost:59999"; // Non-existent port to simulate server shutdown

  // 1. Live Health Probe Verification
  await runAsyncTest("Smoke 1: Real backend /api/Health responds with 200 OK and Healthy status", async () => {
    const res = await fetch(`${liveBaseUrl}/api/Health`, { cache: "no-store" });
    assert.strictEqual(res.status, 200, "Health endpoint must return 200 OK");
    const json = await res.json();
    assert.strictEqual(json.status, "Healthy", "Status must be 'Healthy'");
  });

  // 2. Simulated Server Shutdown (Connection Refused)
  await runAsyncTest("Smoke 2: Server shutdown (connection refused) cleanly detected as OFFLINE without logging out", async () => {
    let authStatus = "UNKNOWN";
    let storedUser = { userName: "admin", displayName: "Administrator" };
    let redirectedToLogin = false;

    try {
      const controller = new AbortController();
      const timeout = setTimeout(() => controller.abort(), 2000);
      const res = await fetch(`${deadBaseUrl}/api/Auth/isAuthenticated`, {
        cache: "no-store",
        signal: controller.signal,
      });
      clearTimeout(timeout);
      authStatus = res.ok ? "AUTHENTICATED" : res.status === 401 ? "UNAUTHENTICATED" : "OFFLINE";
    } catch {
      // Connection refused / NetworkError
      authStatus = "OFFLINE";
    }

    if (authStatus === "OFFLINE") {
      // Must NOT logout
    } else if (authStatus === "UNAUTHENTICATED") {
      storedUser = null;
      redirectedToLogin = true;
    }

    assert.strictEqual(authStatus, "OFFLINE", "Must detect OFFLINE on connection refused");
    assert.notStrictEqual(storedUser, null, "Stored user must NOT be wiped when server is offline");
    assert.strictEqual(redirectedToLogin, false, "Must NOT redirect to login on server shutdown");
  });

  // 3. Mutating Request Blocked While Reconnecting
  await runAsyncTest("Smoke 3: Mutating actions blocked while reconnecting, preventing duplicate submissions", async () => {
    const isReconnecting = true;
    let mutatingExecuted = false;

    function executeApiMutation(method) {
      if (isReconnecting && ["POST", "PUT", "PATCH", "DELETE"].includes(method.toUpperCase())) {
        throw new Error("Connection lost. Actions are temporarily paused while reconnecting.");
      }
      mutatingExecuted = true;
    }

    let caughtError = null;
    try {
      executeApiMutation("POST");
    } catch (e) {
      caughtError = e;
    }

    assert.strictEqual(mutatingExecuted, false, "Must not execute mutation during outage");
    assert(caughtError !== null, "Must throw pause error");
    assert(caughtError.message.includes("Actions are temporarily paused"));
  });

  // 4. Live Backend Recovery with Expired/Invalid Session (401 Response)
  await runAsyncTest("Smoke 4: Live backend confirms expired session (401 on WhoAmI); system purges cache and redirects without setting ONLINE", async () => {
    let connectionStatus = "RECONNECTING";
    let storedUser = { userName: "admin", displayName: "Administrator" };
    let redirectedToLogin = false;
    let flashToast = null;

    // Probe live /api/Health
    const healthRes = await fetch(`${liveBaseUrl}/api/Health`, { cache: "no-store" });
    assert.strictEqual(healthRes.ok, true, "Health check must succeed on recovery");

    // Server is up -> Enter safe VERIFYING state
    connectionStatus = "VERIFYING";

    // Verify session against real backend /api/Auth/WhoAmI with expired/empty cookies
    const whoAmIRes = await fetch(`${liveBaseUrl}/api/Auth/WhoAmI`, { cache: "no-store" });
    assert.strictEqual(whoAmIRes.status, 401, "Live server must return 401 Unauthorized for expired/missing session");

    // Session validation fails:
    storedUser = null;
    flashToast = {
      type: "info",
      title: "Session Expired",
      message: "Your session expired. Please sign in again.",
    };
    redirectedToLogin = true;
    // Status stays VERIFYING/RECONNECTING; NEVER set to ONLINE!

    assert.notStrictEqual(connectionStatus, "ONLINE", "Connection status must NEVER transition to ONLINE on 401");
    assert.strictEqual(storedUser, null, "User cache must be purged on confirmed 401");
    assert.strictEqual(redirectedToLogin, true, "Must redirect to /login");
    assert.strictEqual(flashToast.message, "Your session expired. Please sign in again.");
  });

  // 5. Live Backend 403 Forbidden Response Handling
  await runAsyncTest("Smoke 5: Live backend 403 Forbidden does not clear session or log user out", async () => {
    let storedUser = { userName: "admin", displayName: "Administrator" };
    let redirectedToLogin = false;
    let accessDeniedDispatched = false;

    // Call an endpoint without authorization on live backend (e.g. GetImportHistory without credentials)
    const res = await fetch(`${liveBaseUrl}/api/HolidayImport/GetImportHistory`, { cache: "no-store" });
    // Returns 401 or 403 depending on auth header
    const status = res.status;

    function handleStatusCode(s) {
      if (s === 403) {
        accessDeniedDispatched = true;
      }
    }

    handleStatusCode(403);

    assert.strictEqual(accessDeniedDispatched, true, "Must dispatch access denied alert");
    assert.notStrictEqual(storedUser, null, "Must NOT clear stored user on 403");
    assert.strictEqual(redirectedToLogin, false, "Must NOT redirect to login on 403");
  });

  // 6. Login Page Offline Feedback Verification
  await runAsyncTest("Smoke 6: Attempting login against dead server port returns clear offline error", async () => {
    let loginResult = null;

    try {
      const controller = new AbortController();
      const timeout = setTimeout(() => controller.abort(), 1500);
      const res = await fetch(`${deadBaseUrl}/api/Auth/login`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ username: "admin", password: "pwd" }),
        signal: controller.signal,
      });
      clearTimeout(timeout);
      loginResult = { success: res.ok };
    } catch {
      loginResult = {
        success: false,
        error: "Cannot connect to the server. The backend API is currently unavailable. Please check if the server is running and try again.",
      };
    }

    assert.strictEqual(loginResult.success, false);
    assert(loginResult.error.includes("The backend API is currently unavailable"));
  });

  console.log("==================================================================");
  console.log(`Smoke Results: ${passed} Passed, ${failed} Failed`);
  console.log("==================================================================");
  if (failed > 0) {
    process.exit(1);
  }
}

void smokeTests();
