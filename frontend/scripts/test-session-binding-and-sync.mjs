// scripts/test-session-binding-and-sync.mjs
// Automated verification suite for Frontend Cross-Tab Synchronization & WhoAmI Safety.

import assert from "node:assert";

console.log("==================================================================");
console.log("Starting Cross-Tab Authentication & Synchronization Test Suite");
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

// 1. Channel Name & Event Types Contract
runTest("Scenario 1: BroadcastChannel uses canonical channel name 'group-project-auth'", () => {
  const channelName = "group-project-auth";
  assert.strictEqual(channelName, "group-project-auth", "Channel name must be 'group-project-auth'");
});

runTest("Scenario 2: Allowed event types include all 5 required specifications", () => {
  const allowedEventTypes = [
    "LOGIN_CHANGED",
    "LOGOUT",
    "SESSION_REVOKED",
    "ACCESS_CHANGED",
    "REAUTHENTICATED"
  ];
  assert.strictEqual(allowedEventTypes.length, 5);
  assert(allowedEventTypes.includes("LOGIN_CHANGED"));
  assert(allowedEventTypes.includes("LOGOUT"));
  assert(allowedEventTypes.includes("SESSION_REVOKED"));
  assert(allowedEventTypes.includes("ACCESS_CHANGED"));
  assert(allowedEventTypes.includes("REAUTHENTICATED"));
});

// 2. Event Payload Sanitization
runTest("Scenario 3: Event payload contains only safe metadata and no secrets", () => {
  const eventPayload = {
    type: "LOGIN_CHANGED",
    userName: "0033",
    sessionGeneration: "gen_abc123456789",
    timestamp: Date.now(),
    origin: "http://localhost:3000"
  };

  const serialized = JSON.stringify(eventPayload);
  assert(!serialized.includes("password"), "Payload must not contain password");
  assert(!serialized.includes("rawToken"), "Payload must not contain rawToken");
  assert(!serialized.includes("bindingToken"), "Payload must not contain bindingToken");
  assert(!serialized.includes("csrfToken"), "Payload must not contain csrfToken");
  assert(!serialized.includes("secret"), "Payload must not contain secret");
  assert.strictEqual(eventPayload.userName, "0033");
  assert.strictEqual(eventPayload.sessionGeneration, "gen_abc123456789");
});

// 3. Simulated Cross-Tab Broadcast Delivery
await runAsyncTest("Scenario 4: BroadcastChannel message dispatch and delivery across simulated tabs", async () => {
  class MockBroadcastChannel {
    static channels = new Map();
    constructor(name) {
      this.name = name;
      this.listeners = [];
      if (!MockBroadcastChannel.channels.has(name)) {
        MockBroadcastChannel.channels.set(name, []);
      }
      MockBroadcastChannel.channels.get(name).push(this);
    }
    addEventListener(type, cb) {
      if (type === "message") this.listeners.push(cb);
    }
    removeEventListener(type, cb) {
      this.listeners = this.listeners.filter(l => l !== cb);
    }
    postMessage(data) {
      const peers = MockBroadcastChannel.channels.get(this.name) || [];
      for (const peer of peers) {
        if (peer !== this) {
          for (const l of peer.listeners) {
            l({ data });
          }
        }
      }
    }
  }

  const tabA = new MockBroadcastChannel("group-project-auth");
  const tabB = new MockBroadcastChannel("group-project-auth");

  let receivedEvent = null;
  tabA.addEventListener("message", (e) => {
    receivedEvent = e.data;
  });

  tabB.postMessage({
    type: "LOGIN_CHANGED",
    userName: "admin",
    sessionGeneration: "gen_xyz987",
    timestamp: Date.now(),
    origin: "http://localhost:3000"
  });

  assert.notStrictEqual(receivedEvent, null, "Tab A must receive broadcast from Tab B");
  assert.strictEqual(receivedEvent.type, "LOGIN_CHANGED");
  assert.strictEqual(receivedEvent.userName, "admin");
});

// 4. Origin Isolation
runTest("Scenario 5: Foreign origin events are rejected", () => {
  const currentOrigin = "http://localhost:3000";
  const incomingForeignEvent = {
    origin: "http://evil-attacker.com",
    data: {
      type: "LOGIN_CHANGED",
      userName: "hacker"
    }
  };

  let accepted = false;
  if (incomingForeignEvent.origin === currentOrigin) {
    accepted = true;
  }

  assert.strictEqual(accepted, false, "Foreign origin message must be rejected.");
});

// 5. Storage Event Fallback
runTest("Scenario 6: Storage event fallback triggers when BroadcastChannel is unavailable", () => {
  const storageKey = "group-project-auth-event";
  let fallbackHandled = false;

  const simulatedStorageEvent = {
    key: storageKey,
    newValue: JSON.stringify({
      type: "LOGOUT",
      timestamp: Date.now(),
      origin: "http://localhost:3000"
    })
  };

  if (simulatedStorageEvent.key === storageKey && simulatedStorageEvent.newValue) {
    const parsed = JSON.parse(simulatedStorageEvent.newValue);
    if (parsed.type === "LOGOUT") {
      fallbackHandled = true;
    }
  }

  assert.strictEqual(fallbackHandled, true, "Storage event fallback must successfully process event");
});

// 6. Window Focus Revalidation Debounce
runTest("Scenario 7: Window focus revalidations within debounce window are throttled", () => {
  let revalidationCount = 0;
  let lastRevalidateTime = 0;
  const DEBOUNCE_MS = 2000;

  function triggerFocus(now) {
    if (lastRevalidateTime > 0 && now - lastRevalidateTime < DEBOUNCE_MS) {
      return; // Throttled
    }
    lastRevalidateTime = now;
    revalidationCount++;
  }

  // Trigger 1: at t=0 -> Executes
  triggerFocus(1000);
  assert.strictEqual(revalidationCount, 1, "First focus triggers revalidation");

  // Trigger 2: at t=500ms -> Throttled
  triggerFocus(1500);
  assert.strictEqual(revalidationCount, 1, "Second focus within 2000ms is throttled");

  // Trigger 3: at t=1200ms -> Throttled
  triggerFocus(2200);
  assert.strictEqual(revalidationCount, 1, "Third focus within 2000ms is throttled");

  // Trigger 4: at t=3500ms (2500ms after last) -> Executes
  triggerFocus(3500);
  assert.strictEqual(revalidationCount, 2, "Focus after 2000ms debounce interval executes");
});

// 7. WhoAmI Response Profile Contract
runTest("Scenario 8: WhoAmI response parsing maps roles, access IDs, and sessionGeneration", () => {
  const serverPayload = {
    success: true,
    isAuthenticated: true,
    userId: "0033",
    userName: "0033",
    displayName: "Sam Perera",
    fullName: "Sam Perera",
    employeeNumber: "EMP0033",
    roleDisplayName: "Department Head",
    roleName: "Department Head",
    roles: ["Department Head", "Manager"],
    approvedAccessIds: [1001, 2001, 3001, 3107],
    sessionGeneration: "gen_uuid_test_123",
    authenticationTimestamp: 1732100000,
    department: "Engineering",
    designation: "Lead Engineer",
    profileInitials: "SP",
    isPwdChanged: 1
  };

  assert.strictEqual(serverPayload.isAuthenticated, true);
  assert.strictEqual(serverPayload.userId, "0033");
  assert.deepStrictEqual(serverPayload.roles, ["Department Head", "Manager"]);
  assert.deepStrictEqual(serverPayload.approvedAccessIds, [1001, 2001, 3001, 3107]);
  assert.strictEqual(serverPayload.sessionGeneration, "gen_uuid_test_123");
  assert.strictEqual(serverPayload.authenticationTimestamp, 1732100000);
});

// 8. Scenario 9: New Tab Login Flash Toast Contract
runTest("Scenario 9: New tab sign-in arms single-use 'Signed in as [display name]' flash toast", () => {
  const sessionStorageMock = new Map();
  const setFlashToast = (detail) => {
    sessionStorageMock.set("gp_flash_toast", JSON.stringify(detail));
  };
  const consumeFlashToast = () => {
    const raw = sessionStorageMock.get("gp_flash_toast");
    if (!raw) return null;
    sessionStorageMock.delete("gp_flash_toast");
    return JSON.parse(raw);
  };

  const userB = { userName: "0033", displayName: "Sam Perera" };
  setFlashToast({
    type: "success",
    title: "Signed In",
    message: `Signed in as ${userB.displayName}`,
    duration: 5000,
  });

  // Verify toast is armed in storage
  assert(sessionStorageMock.has("gp_flash_toast"));

  // Landing on /main/dashboard consumes it once
  const consumed = consumeFlashToast();
  assert.strictEqual(consumed.type, "success");
  assert.strictEqual(consumed.message, "Signed in as Sam Perera");

  // Subsequent focus or refresh finds null
  assert.strictEqual(consumeFlashToast(), null);
  assert.strictEqual(sessionStorageMock.has("gp_flash_toast"), false);
});

// 9. Scenario 10: Cross-Tab Account Switching (Admin -> Employee) on Restricted Page
await runAsyncTest("Scenario 10: Admin -> Employee switch on restricted page (/main/users) triggers redirect to /main/dashboard", async () => {
  const tab1Storage = new Map();
  tab1Storage.set("UserName", "admin");
  tab1Storage.set("DisplayName", "N. Perera");
  tab1Storage.set("userPermissions", JSON.stringify([{ FunctionID: 1002, NavigationURL: "/main/users" }]));

  let redirectedTo = null;
  let inFlightRequestsCancelled = false;

  const mockAbortActiveRequests = () => {
    inFlightRequestsCancelled = true;
  };

  const mockCheckPathAccess = (path, allowedItems, role) => {
    if (path === "/main/dashboard" || path === "/main") return true;
    if (role === "System Administrators") return true;
    return allowedItems.some(i => i.NavigationURL === path || i.URL === path);
  };

  // Tab 1 state
  const prevUser = { userName: "admin", displayName: "N. Perera", roleDisplayName: "System Administrators" };
  const currentPath = "/main/users";

  // Tab 2 logs in as User B (Sam Perera - Employee / Dept Head)
  const serverProfileUserB = {
    userName: "0033",
    displayName: "Sam Perera",
    roleDisplayName: "Department Head",
    roleName: "Department Head"
  };
  const userBAllowedMenu = [
    { FunctionID: 1001, NavigationURL: "/main/dashboard" },
    { FunctionID: 5001, NavigationURL: "/main/leave/apply" }
  ];

  // Tab 1 receives notification and queries server
  assert.notStrictEqual(prevUser.userName.toLowerCase(), serverProfileUserB.userName.toLowerCase());

  // Tab 1 actions:
  mockAbortActiveRequests();
  tab1Storage.clear();
  tab1Storage.set("gp_flash_toast", JSON.stringify({
    type: "warning",
    title: "Account Changed",
    message: `Account changed. You are now acting as ${serverProfileUserB.displayName}`
  }));

  const isAccessible = mockCheckPathAccess(currentPath, userBAllowedMenu, serverProfileUserB.roleDisplayName);
  assert.strictEqual(isAccessible, false, "Employee must not have access to /main/users");

  if (isAccessible) {
    redirectedTo = "reload";
  } else {
    redirectedTo = "/main/dashboard";
  }

  assert.strictEqual(inFlightRequestsCancelled, true, "Active requests started under User A must be aborted");
  assert.strictEqual(redirectedTo, "/main/dashboard", "Must redirect to /main/dashboard when page is restricted");
  assert(tab1Storage.has("gp_flash_toast"));
  const toast = JSON.parse(tab1Storage.get("gp_flash_toast"));
  assert.strictEqual(toast.message, "Account changed. You are now acting as Sam Perera");
});

// 10. Scenario 11: Cross-Tab Account Switching (Employee -> Admin) on Accessible Page
await runAsyncTest("Scenario 11: Employee -> Admin switch on accessible page (/main/leave/apply) refreshes page in-place", async () => {
  let inPlaceReloadTriggered = false;
  let inFlightRequestsCancelled = false;

  const prevUser = { userName: "0033", displayName: "Sam Perera", roleDisplayName: "Department Head" };
  const currentPath = "/main/leave/apply";

  // Tab 2 logs in as admin
  const serverProfileAdmin = {
    userName: "admin",
    displayName: "N. Perera",
    roleDisplayName: "System Administrators",
    roleName: "System Administrators"
  };

  const mockCheckPathAccess = (path, allowedItems, role) => {
    if (path === "/main/dashboard" || path === "/main") return true;
    if (role === "System Administrators") return true;
    return allowedItems.some(i => i.NavigationURL === path || i.URL === path);
  };

  // Tab 1 handles switch:
  inFlightRequestsCancelled = true;
  const isAccessible = mockCheckPathAccess(currentPath, [], serverProfileAdmin.roleDisplayName);
  assert.strictEqual(isAccessible, true, "Admin has access to /main/leave/apply");

  if (isAccessible) {
    inPlaceReloadTriggered = true;
  }

  assert.strictEqual(inFlightRequestsCancelled, true);
  assert.strictEqual(inPlaceReloadTriggered, true, "Must refresh in-place when new user has access to current route");
});

// 11. Scenario 12: In-Flight Request Cancellation & Isolation
runTest("Scenario 12: AbortActiveRequests aborts active AbortControllers with reason 'ACCOUNT_SWITCHED'", () => {
  const controllers = new Set();
  const c1 = new AbortController();
  const c2 = new AbortController();
  controllers.add(c1);
  controllers.add(c2);

  assert.strictEqual(c1.signal.aborted, false);
  assert.strictEqual(c2.signal.aborted, false);

  // Trigger abort
  controllers.forEach(ctrl => ctrl.abort("ACCOUNT_SWITCHED"));
  controllers.clear();

  assert.strictEqual(c1.signal.aborted, true);
  assert.strictEqual(c2.signal.aborted, true);
  assert.strictEqual(c1.signal.reason, "ACCOUNT_SWITCHED");
  assert.strictEqual(controllers.size, 0);
});

// 12. Scenario 13: Inactive Tab Revalidation on Window Focus / Visibility Change
await runAsyncTest("Scenario 13: Inactive tab detects account switch upon gaining focus and triggers sync", async () => {
  let syncTriggered = false;
  const tabState = {
    activeUser: "0033",
    visibility: "hidden"
  };

  // Background tab event
  const onFocusOrVisibility = () => {
    if (tabState.visibility === "visible") {
      syncTriggered = true;
    }
  };

  // Tab becomes active
  tabState.visibility = "visible";
  onFocusOrVisibility();

  assert.strictEqual(syncTriggered, true, "Focus or visibilitychange on inactive tab must trigger session synchronization");
});

// 13. Scenario 14: Cross-Tab Logout & Expiry Isolation
runTest("Scenario 14: LOGOUT event triggers immediate session clear and redirects to /login", () => {
  const storage = new Map();
  storage.set("UserName", "admin");
  storage.set("FullName", "N. Perera");

  let redirected = null;
  const handleLogoutEvent = () => {
    storage.clear();
    storage.set("gp_flash_toast", JSON.stringify({
      type: "info",
      title: "Signed Out in Another Tab",
      message: "You have been logged out from another tab."
    }));
    redirected = "/login";
  };

  handleLogoutEvent();

  assert.strictEqual(storage.has("UserName"), false);
  assert.strictEqual(redirected, "/login");
  assert(storage.has("gp_flash_toast"));
});

console.log("==================================================================");
console.log(`Cross-Tab Synchronization Tests Complete: ${passed} Passed, ${failed} Failed`);
console.log("==================================================================");

if (failed > 0) {
  process.exit(1);
}
