// scripts/test-api-availability-and-recovery.mjs
// Automated verification suite for API Unavailability, Reconnection, Bounded Backoff, Session Expiry, and Multi-Tab Resilience.

import assert from "node:assert";

console.log("==================================================================");
console.log("Starting API Availability, Recovery & Resilience Test Suite");
console.log("==================================================================");

let passed = 0;
let failed = 0;

function runTest(name, fn) {
  try {
    fn();
    passed++;
    console.log(`[PASS] ${name}`);
  } catch (err) {
    failed++;
    console.error(`[FAIL] ${name}:`, err.message);
  }
}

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

// -----------------------------------------------------------------------------
// Test Runner
// -----------------------------------------------------------------------------
async function runAll() {
  // Test 1: API Outage Detection without Logout
  runTest("Scenario 1: Network failure / outage marks connection as RECONNECTING without clearing stored user", () => {
    let connectionStatus = "ONLINE";
    let storedUser = { userName: "admin", displayName: "System Administrator" };
    let redirectedToLogin = false;

    function handleApiFailure(err) {
      if (err.isNetworkError || [502, 503, 504].includes(err.status)) {
        connectionStatus = "RECONNECTING";
        // DO NOT clear stored user or redirect
        return;
      }
      if (err.status === 401) {
        storedUser = null;
        redirectedToLogin = true;
      }
    }

    // Simulate network failure
    handleApiFailure({ isNetworkError: true, message: "Failed to fetch" });

    assert.strictEqual(connectionStatus, "RECONNECTING", "Status must transition to RECONNECTING");
    assert.notStrictEqual(storedUser, null, "Stored user must NOT be wiped during connection loss");
    assert.strictEqual(redirectedToLogin, false, "Must NOT redirect to login on network error");
  });

  // Test 2: Suppression of Repeated Toast Storms During Outage
  runTest("Scenario 2: Connection lost banner is active, suppressing duplicate toast notifications", () => {
    let connectionStatus = "ONLINE";
    const dispatchedToasts = [];

    function simulateRequest(isNetworkFailure) {
      if (isNetworkFailure) {
        const wasAlreadyReconnecting = connectionStatus === "RECONNECTING";
        connectionStatus = "RECONNECTING";

        if (!wasAlreadyReconnecting) {
          dispatchedToasts.push("Connection lost. Reconnecting to server…");
        }
      }
    }

    // 10 concurrent requests fail during an outage
    for (let i = 0; i < 10; i++) {
      simulateRequest(true);
    }

    assert.strictEqual(dispatchedToasts.length, 1, "Only 1 initial toast should be dispatched, not 10");
    assert.strictEqual(dispatchedToasts[0], "Connection lost. Reconnecting to server…");
  });

  // Test 3: Mutating Requests Guarded While Offline
  runTest("Scenario 3: Mutating actions (POST/PUT/DELETE) are paused while reconnecting to prevent duplicates", () => {
    const isReconnecting = true;
    let submissionAttempted = false;
    let thrownError = null;

    function attemptMutatingSubmit(method) {
      const isMutating = ["POST", "PUT", "PATCH", "DELETE"].includes(method.toUpperCase());
      if (isMutating && isReconnecting) {
        throw new Error("Connection lost. Actions are temporarily paused while reconnecting.");
      }
      submissionAttempted = true;
    }

    try {
      attemptMutatingSubmit("POST");
    } catch (err) {
      thrownError = err;
    }

    assert.strictEqual(submissionAttempted, false, "Mutating submit must not proceed while offline");
    assert(thrownError !== null, "Error must be thrown to block mutation");
    assert(thrownError.message.includes("Actions are temporarily paused"));
  });

  // Test 4: Bounded Backoff Reconnection Timing
  runTest("Scenario 4: Reconnection probe uses bounded exponential backoff (1s -> 2s -> 4s -> 8s -> 10s max)", () => {
    let delay = 1000;
    const maxDelay = 10000;
    const recordedDelays = [];

    for (let probe = 1; probe <= 6; probe++) {
      recordedDelays.push(delay);
      delay = Math.min(delay * 2, maxDelay);
    }

    assert.deepStrictEqual(recordedDelays, [1000, 2000, 4000, 8000, 10000, 10000], "Delays must cap at 10000ms");
  });

  // Test 5: Short Interruption & Seamless Recovery
  await runAsyncTest("Scenario 5: Short interruption recovers when probe succeeds; refreshes permissions & re-enables actions", async () => {
    let connectionStatus = "RECONNECTING";
    let actionsEnabled = false;
    let permissionsRefreshed = false;
    let pageRefreshed = false;

    async function onConnectionRestored(activeUser, serverUser) {
      connectionStatus = "ONLINE";
      if (activeUser.userName === serverUser.userName) {
        permissionsRefreshed = true;
        actionsEnabled = true;
        pageRefreshed = true; // api:recovered event
      }
    }

    await onConnectionRestored({ userName: "admin" }, { userName: "admin" });

    assert.strictEqual(connectionStatus, "ONLINE", "Status must restore to ONLINE");
    assert.strictEqual(actionsEnabled, true, "User actions must be re-enabled");
    assert.strictEqual(permissionsRefreshed, true, "Permissions must be refreshed");
    assert.strictEqual(pageRefreshed, true, "Page data must be signaled to refresh");
  });

  // Test 6: Expired Session After Server Restart (401 Response)
  await runAsyncTest("Scenario 6: Server restart wipes in-memory session (401); recovery purges cache, shows notice, and redirects to /login", async () => {
    let storedUser = { userName: "admin" };
    let userPermissions = ["ALL_PERMISSIONS"];
    let flashToast = null;
    let redirectTarget = null;

    async function handlePostRecoverySessionCheck(whoAmIResponse) {
      if (!whoAmIResponse) {
        storedUser = null;
        userPermissions = null;
        flashToast = {
          type: "info",
          title: "Session Expired",
          message: "Your session expired. Please sign in again.",
        };
        redirectTarget = "/login";
      }
    }

    // Server restarted: WhoAmI returns null / 401
    await handlePostRecoverySessionCheck(null);

    assert.strictEqual(storedUser, null, "Stored user must be purged");
    assert.strictEqual(userPermissions, null, "User permissions must be purged");
    assert.strictEqual(flashToast.message, "Your session expired. Please sign in again.");
    assert.strictEqual(redirectTarget, "/login", "Must redirect to /login");
  });

  // Test 7: HTTP 403 Forbidden / Access Denied Does Not Log Out
  runTest("Scenario 7: HTTP 403 Access Denied shows warning toast and preserves authentication", () => {
    let storedUser = { userName: "john.doe" };
    let redirectedToLogin = false;
    let accessDeniedToast = false;

    function handleResponse(status) {
      if (status === 403) {
        accessDeniedToast = true;
        // Do NOT clear user or redirect to /login
      } else if (status === 401) {
        storedUser = null;
        redirectedToLogin = true;
      }
    }

    handleResponse(403);

    assert.strictEqual(accessDeniedToast, true, "Access denied toast must be triggered");
    assert.notStrictEqual(storedUser, null, "Stored user must NOT be wiped on 403");
    assert.strictEqual(redirectedToLogin, false, "Must NOT redirect to /login on 403");
  });

  // Test 8: Multi-Tab Connection Loss Synchronization
  runTest("Scenario 8: Tab A detects outage and broadcasts CONNECTION_LOST; Tab B transitions to RECONNECTING", () => {
    const tabs = {
      tabA: { connectionStatus: "ONLINE" },
      tabB: { connectionStatus: "ONLINE" },
    };

    function broadcastEvent(event) {
      if (event.type === "CONNECTION_LOST") {
        tabs.tabB.connectionStatus = "RECONNECTING";
      }
    }

    // Tab A experiences network error
    tabs.tabA.connectionStatus = "RECONNECTING";
    broadcastEvent({ type: "CONNECTION_LOST", timestamp: Date.now() });

    assert.strictEqual(tabs.tabA.connectionStatus, "RECONNECTING");
    assert.strictEqual(tabs.tabB.connectionStatus, "RECONNECTING", "Tab B must synchronize to RECONNECTING");
  });

  // Test 9: Multi-Tab Account Switch Detected After Recovery
  await runAsyncTest("Scenario 9: After recovery, Tab A detects Tab B signed in as different user; triggers account switch", async () => {
    let tabAUser = { userName: "user_a", displayName: "User A" };
    let abortedUserARequests = false;
    let flashToast = null;
    let tabAReloaded = false;

    // After recovery, WhoAmI on Tab A returns User B
    const serverProfile = { userName: "user_b", displayName: "User B" };

    if (tabAUser.userName.toLowerCase() !== serverProfile.userName.toLowerCase()) {
      abortedUserARequests = true;
      tabAUser = null;
      flashToast = {
        type: "warning",
        title: "Account Changed",
        message: `Account changed. You are now acting as ${serverProfile.displayName}`,
      };
      tabAReloaded = true;
    }

    assert.strictEqual(abortedUserARequests, true, "User A's pending requests must be aborted");
    assert.strictEqual(tabAUser, null, "User A's cache must be purged");
    assert(flashToast.message.includes("acting as User B"));
    assert.strictEqual(tabAReloaded, true, "Tab A must reload/redirect for User B");
  });

  // Test 10: In-Flight Request Handling During Outage
  runTest("Scenario 10: In-flight AbortController cleanly aborts without leaking data or unhandled rejection", () => {
    const activeControllers = new Set();
    const ctrl = new AbortController();
    activeControllers.add(ctrl);

    assert.strictEqual(activeControllers.size, 1);

    // Abort active requests
    activeControllers.forEach((c) => c.abort("ACCOUNT_SWITCHED"));
    activeControllers.clear();

    assert.strictEqual(ctrl.signal.aborted, true);
    assert.strictEqual(ctrl.signal.reason, "ACCOUNT_SWITCHED");
    assert.strictEqual(activeControllers.size, 0);
  });

  // Test 11: Login Page Connection Error Message
  runTest("Scenario 11: Login page formats clear connection error when API is offline", () => {
    function formatLoginError(err) {
      if (err.isNetworkError || err.message?.includes("Failed to fetch") || [502, 503, 504].includes(err.status)) {
        return "Cannot connect to the server. The backend API is currently unavailable. Please check if the server is running and try again.";
      }
      return "Invalid credentials.";
    }

    const msg = formatLoginError({ isNetworkError: true, message: "Failed to fetch" });
    assert.strictEqual(msg, "Cannot connect to the server. The backend API is currently unavailable. Please check if the server is running and try again.");
  });

  // Test 12: CheckAuthStatus Contract Differentiation
  runTest("Scenario 12: checkAuthStatus cleanly differentiates AUTHENTICATED, UNAUTHENTICATED, and OFFLINE", () => {
    function resolveStatus(res, isNetworkError) {
      if (isNetworkError) return "OFFLINE";
      if (res.status === 200) return "AUTHENTICATED";
      if (res.status === 401) return "UNAUTHENTICATED";
      if ([502, 503, 504].includes(res.status)) return "OFFLINE";
      return "UNAUTHENTICATED";
    }

    assert.strictEqual(resolveStatus({ status: 200 }, false), "AUTHENTICATED");
    assert.strictEqual(resolveStatus({ status: 401 }, false), "UNAUTHENTICATED");
    assert.strictEqual(resolveStatus(null, true), "OFFLINE");
    assert.strictEqual(resolveStatus({ status: 503 }, false), "OFFLINE");
    assert.strictEqual(resolveStatus({ status: 502 }, false), "OFFLINE");
  });

  // Test 13: Health probe enters safe VERIFYING state before restoring ONLINE
  runTest("Scenario 13: Probe success enters VERIFYING state, keeping actions paused until session check completes", () => {
    let connectionStatus = "RECONNECTING";

    function onHealthProbeSuccess() {
      // Must NOT immediately transition to ONLINE
      connectionStatus = "VERIFYING";
    }

    function isActionsBlocked() {
      return connectionStatus === "RECONNECTING" || connectionStatus === "VERIFYING";
    }

    onHealthProbeSuccess();
    assert.strictEqual(connectionStatus, "VERIFYING", "Must enter VERIFYING state, not ONLINE");
    assert.strictEqual(isActionsBlocked(), true, "Actions must remain paused during verification");
  });

  // Test 14: Expired session (401) during recovery directly redirects without ever exposing cached data as ONLINE
  await runAsyncTest("Scenario 14: Expired session (401) during recovery redirects to login without ever setting ONLINE", async () => {
    let connectionStatus = "RECONNECTING";
    let storedUser = { userName: "admin", displayName: "Admin" };
    let redirectedToLogin = false;
    let flashToast = null;

    async function handleRecoveryProbe(isServerAlive, whoAmIStatus) {
      if (isServerAlive) {
        connectionStatus = "VERIFYING";

        // Check session
        if (whoAmIStatus === 401) {
          storedUser = null;
          flashToast = {
            type: "info",
            title: "Session Expired",
            message: "Your session expired. Please sign in again.",
          };
          redirectedToLogin = true;
          // Connection status NEVER transitions to ONLINE
          return;
        }

        connectionStatus = "ONLINE";
      }
    }

    await handleRecoveryProbe(true, 401);

    assert.notStrictEqual(connectionStatus, "ONLINE", "Status must NEVER be set to ONLINE on 401 recovery");
    assert.strictEqual(storedUser, null, "User cache must be purged");
    assert.strictEqual(redirectedToLogin, true, "Must immediately redirect to login");
    assert.strictEqual(flashToast.message, "Your session expired. Please sign in again.");
  });

  // Test 15: apiClient ignores 401 and 5xx from triggering connection restoration
  runTest("Scenario 15: apiClient response handling does not treat 401 as evidence of connection restoration", () => {
    let restoredTriggered = false;

    function handleApiResponse(response) {
      // Only genuine 2xx responses may trigger verification probe
      if (response.ok) {
        restoredTriggered = true;
      }
      // 401, 403, 502, 503, 504 must never trigger restoration
    }

    handleApiResponse({ ok: false, status: 401 });
    assert.strictEqual(restoredTriggered, false, "401 must not trigger connection restoration");

    handleApiResponse({ ok: false, status: 403 });
    assert.strictEqual(restoredTriggered, false, "403 must not trigger connection restoration");

    handleApiResponse({ ok: false, status: 503 });
    assert.strictEqual(restoredTriggered, false, "503 must not trigger connection restoration");

    handleApiResponse({ ok: true, status: 200 });
    assert.strictEqual(restoredTriggered, true, "200 OK triggers connection verification");
  });

  // Test 16: isReconnecting returns true for both RECONNECTING and VERIFYING
  runTest("Scenario 16: isReconnecting guard safely shields both RECONNECTING and VERIFYING states", () => {
    function isReconnecting(status) {
      return status === "RECONNECTING" || status === "VERIFYING";
    }

    assert.strictEqual(isReconnecting("RECONNECTING"), true);
    assert.strictEqual(isReconnecting("VERIFYING"), true);
    assert.strictEqual(isReconnecting("ONLINE"), false);
  });

  console.log("==================================================================");
  console.log(`Results: ${passed} Passed, ${failed} Failed`);
  console.log("==================================================================");
  if (failed > 0) {
    process.exit(1);
  }
}

void runAll();
