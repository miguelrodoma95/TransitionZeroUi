import assert from "node:assert/strict";
import { test } from "node:test";
import { build } from "esbuild";

const compiled = await build({
  entryPoints: ["src/services/raceDates.ts"],
  bundle: true,
  write: false,
  platform: "node",
  format: "esm",
});
const dates = await import(`data:text/javascript;base64,${Buffer.from(compiled.outputFiles[0].text).toString("base64")}`);

test("entry windows format calendar dates without timezone conversion", () => {
  assert.equal(dates.formatEntryWindow("2026-09-14T00:00:00+00:00", "2026-09-18T00:00:00+00:00"), "Sep 14–18, 2026");
  assert.equal(dates.formatEntryWindow("2026-10-08T00:00:00+00:00", "2026-10-29T00:00:00+00:00", true), "Oct 8 – Oct 29, 2026");
  assert.equal(dates.formatEntryWindow("2026-04-24T00:00:00+00:00", "2026-05-01T00:00:00+00:00"), "Apr 24 – May 1, 2026");
  assert.equal(dates.formatEntryWindow("2026-12-28T00:00:00+11:00", "2027-01-05T00:00:00+11:00"), "Dec 28, 2026 – Jan 5, 2027");
  assert.equal(dates.formatResultsDate("2026-12-08"), "Dec 8");
});
