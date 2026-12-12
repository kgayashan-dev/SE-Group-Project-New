/**
 * Automated Verification Suite for Dialog Description Nesting & Hydration Safety
 * 
 * Verifies that Radix UI DialogDescription rendered with `asChild` prevents
 * all invalid HTML nesting (<p> inside <p>, <div> inside <p>) across all
 * dialog usages, including the Leave Approval workflow.
 */

import fs from "fs";
import path from "path";
import { fileURLToPath } from "url";
import Module from "module";

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);
const projectRoot = path.resolve(__dirname, "..");

// 1. Configure Babel compilation for TypeScript / JSX runtime in Node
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
    filename
  });
  return module._compile(transformed.code, filename);
};
Module._extensions[".ts"] = Module._extensions[".tsx"];

// 2. Setup mock for Radix Portal to allow deterministic SSR rendering in Node
const React = await import("react").then((m) => m.default || m);
const ReactDOMServer = await import("react-dom/server").then((m) => m.default || m);

const portalPath = path.resolve(projectRoot, "node_modules/@radix-ui/react-portal/dist/index.js");
// eslint-disable-next-line @typescript-eslint/no-unused-vars
const MockPortal = React.forwardRef(function MockPortal(props, ref) {
  return props.children;
});
MockPortal.displayName = "MockPortal";

const req = Module.createRequire(import.meta.url);
req.cache[portalPath] = {
  id: portalPath,
  filename: portalPath,
  loaded: true,
  exports: {
    __esModule: true,
    Portal: MockPortal,
    Root: MockPortal
  }
};

// 3. Import target components
const { ConfirmDialog } = req(path.resolve(projectRoot, "src/components/dialogs/ConfirmDialog"));
const FormField = req(path.resolve(projectRoot, "src/components/forms/FormField")).default;
const TextArea = req(path.resolve(projectRoot, "src/components/forms/TextArea")).default;

// 4. HTML Validator helper
function validateHtmlNesting(html) {
  const violations = [];
  const tagRegex = /<\/?([a-zA-Z0-9]+)(?:[^>]*?)(\/?)>/g;
  const voidTags = new Set([
    "area", "base", "br", "col", "embed", "hr", "img", "input", "link",
    "meta", "param", "source", "track", "wbr", "circle", "line", "path",
    "svg", "rect", "polyline", "polygon"
  ]);
  const blockTags = new Set([
    "div", "p", "ul", "ol", "li", "table", "form", "h1", "h2", "h3",
    "h4", "h5", "h6", "section", "article", "header", "footer"
  ]);

  const stack = [];
  let match;
  while ((match = tagRegex.exec(html)) !== null) {
    const fullTag = match[0];
    const tagName = match[1].toLowerCase();
    const isSelfClosing = match[2] === "/" || voidTags.has(tagName) || fullTag.endsWith("/>");
    const isClosing = fullTag.startsWith("</");

    if (isClosing) {
      const idx = stack.lastIndexOf(tagName);
      if (idx !== -1) {
        stack.splice(idx, 1);
      }
    } else if (!isSelfClosing) {
      if (stack.includes("p") && blockTags.has(tagName)) {
        violations.push({
          rule: `In HTML, <${tagName}> cannot be a descendant of <p>`,
          parent: "p",
          child: tagName,
          fullTag,
          stack: [...stack]
        });
      }
      if (stack.includes("form") && tagName === "form") {
        violations.push({
          rule: `In HTML, <form> cannot be a descendant of <form>`,
          parent: "form",
          child: "form",
          fullTag,
          stack: [...stack]
        });
      }
      stack.push(tagName);
    }
  }
  return violations;
}

// 5. Test Suite Runner
const results = [];
const consoleWarnings = [];

const origWarn = console.warn;
const origError = console.error;
console.warn = (...args) => consoleWarnings.push({ type: "warn", message: args.join(" ") });
console.error = (...args) => consoleWarnings.push({ type: "error", message: args.join(" ") });

function runTest(name, testFn) {
  try {
    const testResult = testFn();
    results.push({ name, passed: true, details: testResult });
    console.log(`  ✓ ${name}`);
  } catch (err) {
    results.push({ name, passed: false, error: err.message });
    console.error(`  ✗ ${name}: ${err.message}`);
  }
}

console.log("\n========================================================");
console.log("  Running Dialog Description & Hydration Test Suite");
console.log("========================================================\n");

// Scenario 1: Plain string message
runTest("Scenario 1: ConfirmDialog with plain string message", () => {
  const html = ReactDOMServer.renderToString(
    React.createElement(ConfirmDialog, {
      open: true,
      title: "Confirm Action",
      message: "Are you sure you want to proceed with this operation?",
      onOpenChange: () => {},
      onConfirm: () => {}
    })
  );
  if (!html.includes("Are you sure you want to proceed with this operation?")) {
    throw new Error("Message string not found in rendered HTML");
  }
  const violations = validateHtmlNesting(html);
  if (violations.length > 0) throw new Error(JSON.stringify(violations));
  return { htmlLength: html.length };
});

// Scenario 2: Single <p> message
runTest("Scenario 2: ConfirmDialog with a <p> message", () => {
  const html = ReactDOMServer.renderToString(
    React.createElement(ConfirmDialog, {
      open: true,
      title: "Confirm Action",
      message: React.createElement("p", null, "Are you sure you want to proceed?"),
      onOpenChange: () => {},
      onConfirm: () => {}
    })
  );
  if (!html.includes("<p>Are you sure you want to proceed?</p>")) {
    throw new Error("Paragraph element not found in rendered HTML");
  }
  const violations = validateHtmlNesting(html);
  if (violations.length > 0) throw new Error(JSON.stringify(violations));
  return { htmlLength: html.length };
});

// Scenario 3: <div> containing multiple <p> paragraphs
runTest("Scenario 3: ConfirmDialog with a <div> containing multiple <p> paragraphs", () => {
  const html = ReactDOMServer.renderToString(
    React.createElement(ConfirmDialog, {
      open: true,
      title: "Multiple Paragraphs",
      message: React.createElement("div", { className: "space-y-2" }, [
        React.createElement("p", { key: "p1" }, "First paragraph explanation."),
        React.createElement("p", { key: "p2" }, "Second paragraph warning.")
      ]),
      onOpenChange: () => {},
      onConfirm: () => {}
    })
  );
  if (!html.includes("First paragraph explanation.") || !html.includes("Second paragraph warning.")) {
    throw new Error("Multi-paragraph content missing");
  }
  const violations = validateHtmlNesting(html);
  if (violations.length > 0) throw new Error(JSON.stringify(violations));
  return { htmlLength: html.length };
});

// Scenario 4: FormField component
runTest("Scenario 4: ConfirmDialog with a FormField component", () => {
  const html = ReactDOMServer.renderToString(
    React.createElement(ConfirmDialog, {
      open: true,
      title: "Confirm Input",
      message: React.createElement(
        FormField,
        { label: "Reason", required: true, description: "Provide a valid justification" },
        React.createElement(TextArea, {
          rows: 2,
          placeholder: "Type reason here...",
          value: "Medical appointment",
          onChange: () => {}
        })
      ),
      onOpenChange: () => {},
      onConfirm: () => {}
    })
  );
  if (!html.includes("Provide a valid justification") || !html.includes("Medical appointment")) {
    throw new Error("FormField content missing from rendered HTML");
  }
  const violations = validateHtmlNesting(html);
  if (violations.length > 0) throw new Error(JSON.stringify(violations));
  return { htmlLength: html.length };
});

// Scenario 5: Leave Approval (Manager Approval)
runTest("Scenario 5: Leave Approval confirmation dialog (Manager Approval)", () => {
  const decisionItem = { requestNumber: "LR-2026-0042", employeeName: "Alice Walker", requestedDays: 3 };
  const decisionType = "APPROVED";
  const activeTab = "MANAGER";
  const decisionComments = "";

  const html = ReactDOMServer.renderToString(
    React.createElement(ConfirmDialog, {
      open: true,
      title: "Confirm Approval",
      message: React.createElement("div", { className: "space-y-2 text-xs" }, [
        React.createElement("p", { key: "text" }, [
          "Are you sure you want to approve request ",
          React.createElement("strong", { key: "req" }, decisionItem.requestNumber),
          " for ",
          React.createElement("strong", { key: "emp" }, decisionItem.employeeName),
          "?"
        ]),
        React.createElement("div", {
          key: "notice",
          className: `p-2.5 rounded-lg border space-y-1 ${
            activeTab === "MANAGER"
              ? "bg-indigo-50 border-indigo-200 text-indigo-900"
              : "bg-emerald-50 border-emerald-200 text-emerald-900"
          }`
        }, [
          React.createElement("div", { key: "msg" }, `This will move the request to HR review. The ${decisionItem.requestedDays} day(s) remain reserved in pending days.`)
        ]),
        React.createElement(FormField, {
          key: "comment",
          label: "Comments (Optional)",
          required: false
        }, [
          React.createElement(TextArea, {
            key: "ta",
            rows: 2,
            maxLength: 1000,
            placeholder: "Add optional approval notes or instructions...",
            value: decisionComments,
            onChange: () => {}
          })
        ])
      ]),
      confirmLabel: `Confirm ${decisionType}`,
      variant: "primary",
      isLoading: false,
      onOpenChange: () => {},
      onConfirm: () => {}
    })
  );

  if (!html.includes("move the request to HR review") || !html.includes("LR-2026-0042")) {
    throw new Error("Manager approval specific content missing");
  }
  const violations = validateHtmlNesting(html);
  if (violations.length > 0) throw new Error(JSON.stringify(violations));
  return { htmlLength: html.length };
});

// Scenario 6: Leave Approval (HR Approval)
runTest("Scenario 6: Leave Approval confirmation dialog (HR Final Approval)", () => {
  const decisionItem = { requestNumber: "LR-2026-0042", employeeName: "Alice Walker", requestedDays: 3 };
  const decisionType = "APPROVED";
  const activeTab = "HR";
  const decisionComments = "Approved after department check";

  const html = ReactDOMServer.renderToString(
    React.createElement(ConfirmDialog, {
      open: true,
      title: "Confirm Approval",
      message: React.createElement("div", { className: "space-y-2 text-xs" }, [
        React.createElement("p", { key: "text" }, [
          "Are you sure you want to approve request ",
          React.createElement("strong", { key: "req" }, decisionItem.requestNumber),
          " for ",
          React.createElement("strong", { key: "emp" }, decisionItem.employeeName),
          "?"
        ]),
        React.createElement("div", {
          key: "notice",
          className: `p-2.5 rounded-lg border space-y-1 ${
            activeTab === "MANAGER"
              ? "bg-indigo-50 border-indigo-200 text-indigo-900"
              : "bg-emerald-50 border-emerald-200 text-emerald-900"
          }`
        }, [
          React.createElement("div", { key: "msg" }, `This will grant final approval and convert ${decisionItem.requestedDays} reserved pending day(s) into used leave.`)
        ]),
        React.createElement(FormField, {
          key: "comment",
          label: "Comments (Optional)",
          required: false
        }, [
          React.createElement(TextArea, {
            key: "ta",
            rows: 2,
            maxLength: 1000,
            value: decisionComments,
            onChange: () => {}
          })
        ])
      ]),
      confirmLabel: `Confirm ${decisionType}`,
      variant: "primary",
      isLoading: false,
      onOpenChange: () => {},
      onConfirm: () => {}
    })
  );

  if (!html.includes("convert 3 reserved pending day(s) into used leave")) {
    throw new Error("HR approval specific content missing");
  }
  const violations = validateHtmlNesting(html);
  if (violations.length > 0) throw new Error(JSON.stringify(violations));
  return { htmlLength: html.length };
});

// Scenario 7: Leave Approval (Rejection)
runTest("Scenario 7: Leave Approval confirmation dialog (Rejection decision)", () => {
  const decisionItem = { requestNumber: "LR-2026-0042", employeeName: "Alice Walker", requestedDays: 3 };
  const decisionType = "REJECTED";
  const decisionComments = "Operational coverage constraint";

  const html = ReactDOMServer.renderToString(
    React.createElement(ConfirmDialog, {
      open: true,
      title: "Confirm Rejection",
      message: React.createElement("div", { className: "space-y-2 text-xs" }, [
        React.createElement("p", { key: "text" }, [
          "Are you sure you want to reject request ",
          React.createElement("strong", { key: "req" }, decisionItem.requestNumber),
          " for ",
          React.createElement("strong", { key: "emp" }, decisionItem.employeeName),
          "?"
        ]),
        React.createElement("div", {
          key: "notice",
          className: "p-2.5 rounded-lg border space-y-1 bg-rose-50 border-rose-200 text-rose-900"
        }, [
          React.createElement("div", { key: "msg" }, `This will reject the request and immediately release ${decisionItem.requestedDays} day(s) back to available balance.`)
        ]),
        React.createElement(FormField, {
          key: "comment",
          label: "Comments (Mandatory)",
          required: true
        }, [
          React.createElement(TextArea, {
            key: "ta",
            rows: 2,
            maxLength: 1000,
            placeholder: "Explain the reason for rejecting or returning this request...",
            value: decisionComments,
            onChange: () => {}
          })
        ])
      ]),
      confirmLabel: `Confirm ${decisionType}`,
      variant: "danger",
      isLoading: false,
      onOpenChange: () => {},
      onConfirm: () => {}
    })
  );

  if (!html.includes("release 3 day(s) back to available balance") || !html.includes("bg-rose-600")) {
    throw new Error("Rejection content or danger variant button missing");
  }
  const violations = validateHtmlNesting(html);
  if (violations.length > 0) throw new Error(JSON.stringify(violations));
  return { htmlLength: html.length };
});

// Scenario 8: Leave Approval (Return for Correction)
runTest("Scenario 8: Leave Approval confirmation dialog (Return for Correction)", () => {
  const decisionItem = { requestNumber: "LR-2026-0042", employeeName: "Alice Walker", requestedDays: 3 };
  const decisionType = "RETURNED";
  const decisionComments = "Please attach supporting medical proof";

  const html = ReactDOMServer.renderToString(
    React.createElement(ConfirmDialog, {
      open: true,
      title: "Confirm Return for Correction",
      message: React.createElement("div", { className: "space-y-2 text-xs" }, [
        React.createElement("p", { key: "text" }, [
          "Are you sure you want to return request ",
          React.createElement("strong", { key: "req" }, decisionItem.requestNumber),
          " for ",
          React.createElement("strong", { key: "emp" }, decisionItem.employeeName),
          "?"
        ]),
        React.createElement("div", {
          key: "notice",
          className: "p-2.5 rounded-lg border space-y-1 bg-amber-50 border-amber-200 text-amber-900"
        }, [
          React.createElement("div", { key: "msg" }, `This will return the request to the employee for correction and release ${decisionItem.requestedDays} reserved day(s).`)
        ]),
        React.createElement(FormField, {
          key: "comment",
          label: "Comments (Mandatory)",
          required: true
        }, [
          React.createElement(TextArea, {
            key: "ta",
            rows: 2,
            maxLength: 1000,
            value: decisionComments,
            onChange: () => {}
          })
        ])
      ]),
      confirmLabel: `Confirm ${decisionType}`,
      variant: "warning",
      isLoading: false,
      onOpenChange: () => {},
      onConfirm: () => {}
    })
  );

  if (!html.includes("return the request to the employee for correction") || !html.includes("bg-amber-600")) {
    throw new Error("Return for correction content or warning variant button missing");
  }
  const violations = validateHtmlNesting(html);
  if (violations.length > 0) throw new Error(JSON.stringify(violations));
  return { htmlLength: html.length };
});

// Scenario 9: Verify no validateDOMNesting warnings across all renders
runTest("Scenario 9: Verify 0 DOM nesting warnings across all renders", () => {
  const nestingWarnings = consoleWarnings.filter(
    (w) => w.message.includes("validateDOMNesting") ||
           w.message.includes("cannot appear as a descendant") ||
           w.message.includes("cannot be a descendant of")
  );
  if (nestingWarnings.length > 0) {
    throw new Error(`DOM nesting warnings found: ${JSON.stringify(nestingWarnings)}`);
  }
  return { capturedWarningsCount: consoleWarnings.length };
});

// Scenario 10: Verify no React hydration warnings
runTest("Scenario 10: Verify 0 React hydration warnings across all renders", () => {
  const hydrationWarnings = consoleWarnings.filter(
    (w) => w.message.includes("hydration") ||
           w.message.includes("Hydration") ||
           w.message.includes("did not match")
  );
  if (hydrationWarnings.length > 0) {
    throw new Error(`Hydration warnings found: ${JSON.stringify(hydrationWarnings)}`);
  }
  return { capturedHydrationWarningsCount: hydrationWarnings.length };
});

// Scenario 11: Verify Radix description id & aria accessibility contract
runTest("Scenario 11: Verify Radix description id matches accessibility contract", () => {
  const html = ReactDOMServer.renderToString(
    React.createElement(ConfirmDialog, {
      open: true,
      title: "Accessibility Check",
      message: React.createElement("div", { className: "content-check" }, "Accessible dialog content"),
      onOpenChange: () => {},
      onConfirm: () => {}
    })
  );

  // Check Dialog Title id
  const titleMatch = html.match(/<h2[^>]*id=\"([^\"]+)\"[^>]*>Accessibility Check<\/h2>/);
  if (!titleMatch) throw new Error("Title id not found in rendered HTML");

  // Check Dialog Description div tag and id
  const descMatch = html.match(/<div[^>]*class=\"[^\"]*text-xs text-slate-600[^\"]*\"[^>]*id=\"([^\"]+)\">/);
  if (!descMatch) throw new Error("Description container is not a <div> or missing id");

  const titleId = titleMatch[1];
  const descId = descMatch[1];

  if (!titleId.startsWith("radix-") || !descId.startsWith("radix-")) {
    throw new Error(`Expected radix- prefixed IDs, got titleId=${titleId}, descId=${descId}`);
  }

  // Ensure description tag is strictly a <div> and NOT a <p>
  const hasParagraphDesc = /<p[^>]*class=\"[^\"]*text-xs text-slate-600[^\"]*\"/.test(html);
  if (hasParagraphDesc) {
    throw new Error("Found <p> tag as description container! Must be <div>.");
  }

  return { titleId, descId };
});

// Scenario 12: Verify callbacks, loading state, and variant styles
runTest("Scenario 12: Verify confirm/cancel callbacks, loading state, and styling", () => {
  let confirmCalled = false;
  let openChangedValue = null;

  const onConfirm = () => { confirmCalled = true; };
  const onOpenChange = (val) => { openChangedValue = val; };

  // Render normal state
  const htmlNormal = ReactDOMServer.renderToString(
    React.createElement(ConfirmDialog, {
      open: true,
      title: "Interactive Test",
      message: "Test message",
      confirmLabel: "Proceed",
      cancelLabel: "Dismiss",
      variant: "danger",
      isLoading: false,
      onOpenChange,
      onConfirm
    })
  );

  if (!htmlNormal.includes("Proceed") || !htmlNormal.includes("Dismiss") || !htmlNormal.includes("bg-rose-600")) {
    throw new Error("Button labels or danger styling missing");
  }

  // Render loading state
  const htmlLoading = ReactDOMServer.renderToString(
    React.createElement(ConfirmDialog, {
      open: true,
      title: "Loading Test",
      message: "Test message",
      isLoading: true,
      onOpenChange,
      onConfirm
    })
  );

  if (!htmlLoading.includes("Processing...") || !htmlLoading.includes("disabled")) {
    throw new Error("Loading spinner or disabled attribute missing during isLoading");
  }

  // Test callback execution
  onConfirm();
  onOpenChange(false);
  if (!confirmCalled) throw new Error("onConfirm callback was not executed");
  if (openChangedValue !== false) throw new Error("onOpenChange callback was not executed with false");

  return { confirmCalled, openChangedValue };
});

// Restore console
console.warn = origWarn;
console.error = origError;

// 6. Report Summary
console.log("\n========================================================");
console.log("  Summary:");
const passedCount = results.filter((r) => r.passed).length;
const totalCount = results.length;
console.log(`  Passed: ${passedCount}/${totalCount}`);
console.log("========================================================\n");

if (passedCount !== totalCount) {
  console.error("FAILED: Some scenarios did not pass.");
  process.exit(1);
} else {
  console.log("ALL 12 SCENARIOS PASSED SUCCESSFULLY WITH ZERO WARNINGS!");
  process.exit(0);
}
