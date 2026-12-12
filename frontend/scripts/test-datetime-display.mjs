import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import Module from "node:module";

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);
const projectRoot = path.resolve(__dirname, "..");

const babel = await import("next/dist/compiled/babel/core.js").then((m) => m.default || m);

const origResolve = Module._resolveFilename;
Module._resolveFilename = function (request, parent, isMain, options) {
  if (request.startsWith("@/")) {
    const candidate = path.resolve(projectRoot, "src", request.substring(2));
    const extensions = ["", ".ts", ".tsx", ".js", ".jsx"];
    for (const ext of extensions) {
      if (fs.existsSync(candidate + ext) && !fs.statSync(candidate + ext).isDirectory()) {
        return origResolve.call(this, candidate + ext, parent, isMain, options);
      }
    }
    return origResolve.call(this, candidate, parent, isMain, options);
  }
  return origResolve.call(this, request, parent, isMain, options);
};

Module._extensions[".ts"] = function (module, filename) {
  const content = fs.readFileSync(filename, "utf8");
  const transformed = babel.transformSync(content, {
    presets: [
      [path.resolve(projectRoot, "node_modules/next/dist/compiled/babel/preset-env"), { targets: { node: "current" }, modules: "commonjs" }],
      path.resolve(projectRoot, "node_modules/next/dist/compiled/babel/preset-typescript"),
      [path.resolve(projectRoot, "node_modules/next/dist/compiled/babel/preset-react"), { runtime: "classic" }],
    ],
    filename,
  });
  return module._compile(transformed.code, filename);
};

const req = Module.createRequire(import.meta.url);
const {
  formatDisplayDate,
  formatDisplayDateTime,
  formatDisplayTime,
} = req(path.resolve(projectRoot, "src/utils/datetime.ts"));

// 1. Canonical Date & Time format ("10 Dec 2026, 8:23:34 AM") for timezone-free SQL timestamps
assert.equal(formatDisplayDateTime("2026-12-10T08:23:34.9155100"), "10 Dec 2026, 8:23:34 AM");
assert.equal(formatDisplayDateTime("2026-12-10 08:23:34"), "10 Dec 2026, 8:23:34 AM");
assert.equal(formatDisplayDateTime("2026-12-10T08:23:34.9155100", { includeSeconds: false }), "10 Dec 2026, 8:23 AM");
// Timezone-free value must NOT be guessed as UTC or labeled IST
assert.equal(
  formatDisplayDateTime("2026-12-10T08:23:34.9155100", { includeTimezoneLabel: true }),
  "10 Dec 2026, 8:23:34 AM"
);

// 2. Date-only format ("10 Dec 2026") — immune to timezone shift
assert.equal(formatDisplayDate("2026-12-10"), "10 Dec 2026");
assert.equal(formatDisplayDate("2026-12-10T00:00:00"), "10 Dec 2026");
assert.equal(formatDisplayDate("2026-01-01"), "1 Jan 2026");

// 3. Midnight and Noon (12-hour AM/PM boundaries)
assert.equal(formatDisplayDateTime("2026-12-10T00:00:00"), "10 Dec 2026, 12:00:00 AM");
assert.equal(formatDisplayDateTime("2026-12-10T12:00:00"), "10 Dec 2026, 12:00:00 PM");
assert.equal(formatDisplayDateTime("2026-12-10T23:59:59"), "10 Dec 2026, 11:59:59 PM");
assert.equal(formatDisplayTime("2026-12-10T00:00:00"), "12:00:00 AM");
assert.equal(formatDisplayTime("2026-12-10T12:00:00"), "12:00:00 PM");

// 4. Explicit-timezone timestamps convert accurately to Asia/Colombo (IST, UTC+05:30)
assert.equal(
  formatDisplayDateTime("2026-12-10T20:00:00Z", { includeTimezoneLabel: true }),
  "11 Dec 2026, 1:30:00 AM IST"
);
assert.equal(
  formatDisplayDateTime("2026-12-10T08:23:34+00:00", { includeTimezoneLabel: true }),
  "10 Dec 2026, 1:53:34 PM IST"
);
assert.equal(formatDisplayDate("2026-12-10T20:00:00Z"), "11 Dec 2026");

// 5. Missing or invalid values return fallback safely
assert.equal(formatDisplayDate(null), "—");
assert.equal(formatDisplayDate(undefined), "—");
assert.equal(formatDisplayDate(""), "—");
assert.equal(formatDisplayDate("not-a-date"), "—");
assert.equal(formatDisplayDate("2026-02-30"), "—");
assert.equal(formatDisplayDateTime(null), "—");
assert.equal(formatDisplayDateTime("invalid-ts"), "—");
assert.equal(formatDisplayTime(undefined, { fallback: "N/A" }), "N/A");

console.log("ALL DATETIME DISPLAY FORMAT & TIMEZONE TESTS PASSED (5/5 groups)");
