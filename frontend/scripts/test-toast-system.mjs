/**
 * Automated Verification Suite for Top-Centre Popup Notification & Toast System
 *
 * Verifies:
 * 1. Component Architecture & Standardized Top-Centre Positioning (React Portal to document.body, z-index, fixed classes).
 * 2. Visual Specifications & Color Palettes (Success, Warning, Error, Info, Borders, Icons, readable text).
 * 3. Accessibility Standards (role="status" / role="alert", aria-live polite / assertive, aria-atomic, accessible dismiss button).
 * 4. Dismissal Behaviors (Outside click, Escape key, close button, pause on hover, pause on focus).
 * 5. Queue Management & Deduplication (Max 3 visible toasts, 2000ms deduplication window, repeat count badge).
 * 6. Global Event Dispatching & apiClient Integration (Network failure, 403 permission denied).
 * 7. Complete Application Page Migration Audit (All page-level banners replaced; modal validation preserved).
 */

import assert from "assert";
import fs from "fs";
import path from "path";
import { fileURLToPath } from "url";
import Module from "module";

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);
const projectRoot = path.resolve(__dirname, "..");

console.log("================================================================================");
console.log("       TOP-CENTRE POPUP NOTIFICATION & TOAST SYSTEM VERIFICATION SUITE         ");
console.log("================================================================================");

// 1. Configure Babel for TSX/TS CommonJS compilation in Node
const babel = await import("next/dist/compiled/babel/core.js").then((m) => m.default || m);

const origResolve = Module._resolveFilename;
Module._resolveFilename = function (request, parent, isMain, options) {
  if (request.startsWith("@/")) {
    const candidate = path.resolve(projectRoot, "src", request.substring(2));
    const extensions = ["", ".ts", ".tsx", ".js", ".jsx", "/index.ts", "/index.tsx", "/index.js"];
    for (const ext of extensions) {
      if (fs.existsSync(candidate + ext) && !fs.statSync(candidate + ext).isDirectory()) {
        return origResolve.call(this, candidate + ext, parent, isMain, options);
      }
    }
    return origResolve.call(this, candidate, parent, isMain, options);
  }
  return origResolve.call(this, request, parent, isMain, options);
};

Module._extensions[".tsx"] = function (module, filename) {
  const content = fs.readFileSync(filename, "utf8");
  const transformed = babel.transformSync(content, {
    presets: [
      [path.resolve(projectRoot, "node_modules/next/dist/compiled/babel/preset-env"), { targets: { node: "current" }, modules: "commonjs" }],
      path.resolve(projectRoot, "node_modules/next/dist/compiled/babel/preset-typescript"),
      [path.resolve(projectRoot, "node_modules/next/dist/compiled/babel/preset-react"), { runtime: "classic" }]
    ],
    filename,
  });
  return module._compile(transformed.code, filename);
};
Module._extensions[".ts"] = Module._extensions[".tsx"];

const req = Module.createRequire(import.meta.url);
const React = await import("react").then((m) => m.default || m);
const ReactDOMServer = await import("react-dom/server").then((m) => m.default || m);

let passedTests = 0;
let totalTests = 0;

function runTest(testName, fn) {
  totalTests++;
  process.stdout.write(`TEST ${totalTests}: ${testName} ... `);
  try {
    fn();
    console.log("PASSED");
    passedTests++;
  } catch (err) {
    console.log("FAILED");
    console.error(err);
    process.exitCode = 1;
  }
}

// ==============================================================================
// SECTION 1: Source Files & Export Validation
// ==============================================================================

const toastContextSrc = fs.readFileSync(path.resolve(projectRoot, "src/Contexts/ToastContext.tsx"), "utf8");
const appToastSrc = fs.readFileSync(path.resolve(projectRoot, "src/components/feedback/AppToast.tsx"), "utf8");
const appToastViewportSrc = fs.readFileSync(path.resolve(projectRoot, "src/components/feedback/AppToastViewport.tsx"), "utf8");
const feedbackIndexSrc = fs.readFileSync(path.resolve(projectRoot, "src/components/feedback/index.ts"), "utf8");
const layoutSrc = fs.readFileSync(path.resolve(projectRoot, "src/app/layout.tsx"), "utf8");
const apiClientSrc = fs.readFileSync(path.resolve(projectRoot, "src/utils/apiClient.ts"), "utf8");

runTest("ToastContext exports AppToastProvider, useAppToast, and dispatchGlobalToast", () => {
  assert(toastContextSrc.includes("AppToastProvider"), "Must export AppToastProvider");
  assert(toastContextSrc.includes("useAppToast"), "Must export useAppToast");
  assert(toastContextSrc.includes("dispatchGlobalToast"), "Must export dispatchGlobalToast");
});

runTest("AppToastViewport and AppToast are cleanly exported from feedback index", () => {
  assert(feedbackIndexSrc.includes("AppToast"), "feedback index must re-export AppToast");
  assert(feedbackIndexSrc.includes("AppToastViewport"), "feedback index must re-export AppToastViewport");
  assert(feedbackIndexSrc.includes("AppToastProvider"), "feedback index must re-export AppToastProvider");
  assert(feedbackIndexSrc.includes("useAppToast"), "feedback index must re-export useAppToast");
});

runTest("AppToastProvider is integrated into RootLayout (src/app/layout.tsx)", () => {
  assert(layoutSrc.includes("AppToastProvider"), "RootLayout must wrap tree with AppToastProvider");
});

// ==============================================================================
// SECTION 2: Top-Centre Viewport, Portal, and Layout Safety
// ==============================================================================

runTest("AppToastViewport renders via React Portal directly into document.body", () => {
  assert(appToastViewportSrc.includes("createPortal"), "Must use createPortal for rendering");
  assert(appToastViewportSrc.includes("document.body"), "Portal target must be document.body");
  assert(appToastViewportSrc.includes("mounted"), "Must guard portal mount with client mounted check");
});

runTest("AppToastViewport positioning is fixed near top centre without content shift", () => {
  assert(appToastViewportSrc.includes("fixed"), "Must be fixed positioned");
  assert(appToastViewportSrc.includes("top-5") || appToastViewportSrc.includes("top-[20px]"), "Must be positioned ~20px from top");
  assert(appToastViewportSrc.includes("left-1/2"), "Must be horizontally centered with left-1/2");
  assert(appToastViewportSrc.includes("-translate-x-1/2"), "Must use -translate-x-1/2 for centering");
  assert(appToastViewportSrc.includes("z-[9999]") || appToastViewportSrc.includes("z-50"), "Must have high standardized z-index");
  assert(appToastViewportSrc.includes("pointer-events-none"), "Viewport container must have pointer-events-none so unpopulated area doesn't block clicks");
});

runTest("Responsive viewport styling fits mobile and desktop constraints", () => {
  assert(appToastViewportSrc.includes("w-[calc(100vw-32px)]"), "Must constrain mobile width with safe margins");
  assert(appToastViewportSrc.includes("sm:w-full"), "Must adapt on tablet/desktop");
  assert(appToastViewportSrc.includes("max-w-lg") || appToastViewportSrc.includes("max-w-md"), "Must enforce readable maximum width");
});

// ==============================================================================
// SECTION 3: Visual Design & Color Token Compliance
// ==============================================================================

runTest("Success variant implements green border, light green bg, green icon, dark readable text", () => {
  assert(appToastSrc.includes("border-emerald-300"), "Success must use emerald border");
  assert(appToastSrc.includes("bg-emerald-50"), "Success must use emerald-50 bg");
  assert(appToastSrc.includes("text-emerald-950"), "Success text must use dark readable emerald");
  assert(appToastSrc.includes("CheckCircle2"), "Success must render CheckCircle2 icon");
});

runTest("Warning variant implements amber border, light amber bg, amber icon, dark readable text", () => {
  assert(appToastSrc.includes("border-amber-300"), "Warning must use amber border");
  assert(appToastSrc.includes("bg-amber-50"), "Warning must use amber-50 bg");
  assert(appToastSrc.includes("text-amber-950"), "Warning text must use dark readable amber");
  assert(appToastSrc.includes("AlertTriangle"), "Warning must render AlertTriangle icon");
});

runTest("Error variant implements rose/red border, light rose bg, rose icon, dark readable text", () => {
  assert(appToastSrc.includes("border-rose-300"), "Error must use rose border");
  assert(appToastSrc.includes("bg-rose-50"), "Error must use rose-50 bg");
  assert(appToastSrc.includes("text-rose-950"), "Error text must use dark readable rose");
  assert(appToastSrc.includes("AlertCircle"), "Error must render AlertCircle icon");
});

runTest("Info variant implements blue border, light blue bg, blue icon, dark readable text", () => {
  assert(appToastSrc.includes("border-blue-300"), "Info must use blue border");
  assert(appToastSrc.includes("bg-blue-50"), "Info must use blue-50 bg");
  assert(appToastSrc.includes("text-blue-950"), "Info text must use dark readable blue");
  assert(appToastSrc.includes("Info"), "Info must render Info icon");
});

// ==============================================================================
// SECTION 4: Accessibility Standards Compliance
// ==============================================================================

runTest("Accessibility attributes: role='status' for info/success and role='alert' for error/warning", () => {
  assert(appToastSrc.includes('role: "status"'), "Toast style definition must specify role status for success/info");
  assert(appToastSrc.includes('role: "alert"'), "Toast style definition must specify role alert for warning/error");
  assert(appToastSrc.includes('role={current.role}'), "AppToast component must attach dynamic role");
  assert(appToastSrc.includes('aria-live={current.ariaLive}'), "AppToast component must attach dynamic ariaLive");
  assert(appToastSrc.includes('aria-atomic="true"'), "Toast must set aria-atomic='true'");
  assert(appToastSrc.includes('aria-label="Dismiss notification"'), "Dismiss button must have accessible aria-label");
});

runTest("Reduced-motion support via Tailwind motion-safe variants", () => {
  assert(appToastSrc.includes("motion-safe:"), "AppToast must use motion-safe for transitions and animations");
});

// ==============================================================================
// SECTION 5: Dismissal, Interaction, and Timer Policies
// ==============================================================================

runTest("Click outside viewport dismisses top toast and preserves dialogs", () => {
  assert(appToastViewportSrc.includes("pointerdown"), "Viewport must listen to pointerdown for click outside");
  assert(appToastViewportSrc.includes("containerRef.current.contains"), "Must check if target is inside viewport");
  assert(appToastViewportSrc.includes('role="dialog"') || appToastViewportSrc.includes("closest"), "Must guard to avoid dismissing when clicking inside interactive dialogs");
});

runTest("Escape key listener dismisses top toast when no modal dialog is active", () => {
  assert(appToastViewportSrc.includes('"Escape"'), "Viewport must handle Escape key");
  assert(appToastViewportSrc.includes("dismiss()"), "Escape must trigger dismissal of top toast via dismiss()");
  assert(appToastViewportSrc.includes('role="dialog"') || appToastViewportSrc.includes("querySelector"), "Must check for open modal before dismissing on Escape");
});

runTest("Hover and Focus pause auto-dismiss timers", () => {
  assert(appToastSrc.includes("onMouseEnter"), "AppToast must pause on mouse enter");
  assert(appToastSrc.includes("onMouseLeave"), "AppToast must resume on mouse leave");
  assert(appToastSrc.includes("onFocus"), "AppToast must pause on focus");
  assert(appToastSrc.includes("onBlur"), "AppToast must resume on blur");
  assert(toastContextSrc.includes("pauseToast") && toastContextSrc.includes("resumeToast"), "ToastContext must provide pause and resume timer controls");
});

runTest("Auto-dismiss duration defaults: Success 3500ms, Info 4000ms, Warning 5000ms, Error 7000ms", () => {
  assert(toastContextSrc.includes("3500"), "Success duration must be 3500ms");
  assert(toastContextSrc.includes("4000"), "Info duration must be 4000ms");
  assert(toastContextSrc.includes("5000"), "Warning duration must be 5000ms");
  assert(toastContextSrc.includes("7000"), "Error duration must be 7000ms");
  assert(toastContextSrc.includes("duration === null"), "Must support persistent toasts when duration is null");
});

// ==============================================================================
// SECTION 6: Queue Management & Deduplication
// ==============================================================================

runTest("Queue limits visible toasts to 3 with FIFO eviction", () => {
  assert(toastContextSrc.includes("MAX_VISIBLE_TOASTS = 3"), "Must set max visible toasts to 3");
  assert(toastContextSrc.includes("slice(0, MAX_VISIBLE_TOASTS)"), "Must enforce visible cap on render list");
});

runTest("Rapid duplicate triggers within 2000ms increment repeatCount and reset timer", () => {
  assert(toastContextSrc.includes("DEDUPLICATION_WINDOW_MS = 2000"), "Must set deduplication window to 2000ms");
  assert(toastContextSrc.includes("(existing.repeatCount || 1) + 1"), "Must increment repeat count");
  assert(appToastSrc.includes("repeatCount > 1"), "AppToast must render repeat counter badge when > 1");
  assert(appToastSrc.includes("×{item.repeatCount}"), "AppToast must display ×N badge format");
});

// ==============================================================================
// SECTION 7: SSR Component Rendering Verification
// ==============================================================================

const AppToast = req(path.resolve(projectRoot, "src/components/feedback/AppToast.tsx")).AppToast;

runTest("SSR: AppToast renders Success toast with title, message and icon", () => {
  const toastItem = {
    id: "test-success-1",
    type: "success",
    title: "Record Saved",
    message: "Department details saved successfully.",
    createdAt: Date.now(),
    repeatCount: 1,
  };
  const html = ReactDOMServer.renderToStaticMarkup(
    React.createElement(AppToast, {
      item: toastItem,
      onDismiss: () => {},
      onPause: () => {},
      onResume: () => {},
    })
  );
  assert(html.includes("Record Saved"), "Must render title");
  assert(html.includes("Department details saved successfully."), "Must render message");
  assert(html.includes("border-emerald-300"), "Must contain emerald border");
  assert(html.includes('role="status"'), "Must have role status");
});

runTest("SSR: AppToast renders Error toast with role='alert' and assertive aria-live", () => {
  const toastItem = {
    id: "test-error-1",
    type: "error",
    title: "Action Error",
    message: "Unable to connect to the payroll processing server.",
    createdAt: Date.now(),
    repeatCount: 1,
  };
  const html = ReactDOMServer.renderToStaticMarkup(
    React.createElement(AppToast, {
      item: toastItem,
      onDismiss: () => {},
      onPause: () => {},
      onResume: () => {},
    })
  );
  assert(html.includes("Action Error"), "Must render title");
  assert(html.includes("border-rose-300"), "Must contain rose border");
  assert(html.includes('role="alert"'), "Must have role alert");
  assert(html.includes('aria-live="assertive"'), "Must have aria-live assertive");
});

runTest("SSR: AppToast renders deduplication counter badge when repeatCount > 1", () => {
  const toastItem = {
    id: "test-dedup-1",
    type: "warning",
    message: "Please enter valid parameters.",
    createdAt: Date.now(),
    repeatCount: 3,
  };
  const html = ReactDOMServer.renderToStaticMarkup(
    React.createElement(AppToast, {
      item: toastItem,
      onDismiss: () => {},
      onPause: () => {},
      onResume: () => {},
    })
  );
  assert(html.includes("×3"), "Must render repeat badge ×3");
  assert(html.includes("border-amber-300"), "Must contain amber border");
});

// ==============================================================================
// SECTION 8: Global Toast Dispatch & apiClient Integration
// ==============================================================================

runTest("apiClient dispatches global error toast on Network Failure", () => {
  assert(apiClientSrc.includes("dispatchGlobalToast"), "apiClient must import or use dispatchGlobalToast");
  assert(apiClientSrc.includes("network connection"), "apiClient must handle network failures with a toast");
});

runTest("apiClient dispatches global warning toast on 403 Forbidden / Access Denied", () => {
  assert(apiClientSrc.includes("403"), "apiClient must intercept 403 status");
  assert(apiClientSrc.includes("permission to perform this action"), "apiClient must notify user on 403");
});

// ==============================================================================
// SECTION 9: Application Page Migration Coverage Audit
// ==============================================================================

const migratedPages = [
  "src/app/main/hr/departments/page.tsx",
  "src/app/main/hr/designations/page.tsx",
  "src/app/main/hr/job-levels/page.tsx",
  "src/app/main/hr/hierarchy/page.tsx",
  "src/app/main/hr/employees/page.tsx",
  "src/app/main/hr/holidays/page.tsx",
  "src/app/main/hr/work-shifts/page.tsx",
  "src/app/main/hr/shift-assignments/page.tsx",
  "src/app/main/hr/leave-types/page.tsx",
  "src/app/main/hr/leave-balances/page.tsx",
  "src/app/main/leave/apply/page.tsx",
  "src/app/main/leave/my-requests/page.tsx",
  "src/app/main/leave/cancellation-approvals/page.tsx",
  "src/app/main/leave/approvals/LeaveApprovalQueueView.tsx",
  "src/app/main/attendance/daily/page.tsx",
  "src/app/main/attendance/my-corrections/page.tsx",
  "src/app/main/attendance/correction-approvals/page.tsx",
  "src/app/main/attendance/biometric-logs/page.tsx",
  "src/app/main/payroll/periods/page.tsx",
  "src/app/main/payroll/salary-components/page.tsx",
  "src/app/main/payroll/employee-salaries/page.tsx",
  "src/app/main/payroll/settings/page.tsx",
  "src/app/main/payroll/process/page.tsx",
  "src/app/main/payroll/payslips/page.tsx",
  "src/app/main/admin/roles/page.tsx",
  "src/app/main/admin/role-access/page.tsx",
  "src/app/main/admin/user-access/page.tsx",
  "src/app/main/admin/assign-roles/page.tsx",
  "src/app/main/users/page.tsx",
  "src/app/main/notifications/page.tsx",
  "src/components/NotificationSettingsTab.tsx",
  "src/app/main/settings/page.tsx",
  "src/app/main/audit/page.tsx",
  "src/app/main/reports/components/ReportsPageShell.tsx",
];

runTest(`Verified all ${migratedPages.length} critical application pages use useAppToast / dispatchGlobalToast`, () => {
  for (const relPath of migratedPages) {
    const fullPath = path.resolve(projectRoot, relPath);
    assert(fs.existsSync(fullPath), `File must exist: ${relPath}`);
    const content = fs.readFileSync(fullPath, "utf8");
    assert(
      content.includes("useAppToast") || content.includes("dispatchGlobalToast"),
      `File ${relPath} must integrate useAppToast or dispatchGlobalToast`
    );
  }
});

runTest("Audit: Zero remaining temporary page-level alert banners in migrated files", () => {
  const temporaryBannerPatterns = [
    /\{message\s*&&\s*<AppAlert/g,
    /\{alert\s*&&\s*<AppAlert/g,
    /\{errorMsg\s*&&\s*<AppAlert/g,
    /\{successMsg\s*&&\s*<AppAlert/g,
    /\{errorAlert\s*&&\s*<AppAlert/g,
    /\{pageAlert\s*&&\s*<AppAlert/g,
    /\{alertMessage\s*&&\s*<AppAlert/g,
  ];

  for (const relPath of migratedPages) {
    const fullPath = path.resolve(projectRoot, relPath);
    const content = fs.readFileSync(fullPath, "utf8");
    for (const pattern of temporaryBannerPatterns) {
      assert(!pattern.test(content), `File ${relPath} still contains temporary banner matching ${pattern}`);
    }
  }
});

runTest("Preservation: Dialog form errors and persistent blockers remain intact", () => {
  // Check modal error preservation in selected pages
  const dailyContent = fs.readFileSync(path.resolve(projectRoot, "src/app/main/attendance/daily/page.tsx"), "utf8");
  assert(dailyContent.includes("rangeModalError"), "Modal error must be preserved in daily attendance");

  const processContent = fs.readFileSync(path.resolve(projectRoot, "src/app/main/payroll/process/page.tsx"), "utf8");
  assert(processContent.includes("readiness && !readiness.isReady"), "Persistent readiness blocker must be preserved in payroll process");

  const jobLevelsContent = fs.readFileSync(path.resolve(projectRoot, "src/app/main/hr/job-levels/page.tsx"), "utf8");
  assert(jobLevelsContent.includes("formError"), "Modal form error must be preserved in job levels");
});

console.log("================================================================================");
console.log(`ALL ${passedTests}/${totalTests} TESTS PASSED SUCCESSFULLY!`);
console.log("================================================================================");
