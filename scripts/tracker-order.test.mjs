import assert from "node:assert/strict";
import { test } from "node:test";
import { build } from "esbuild";

const compiled = await build({
  entryPoints: ["src/services/trackerOrder.ts"],
  bundle: true,
  write: false,
  platform: "node",
  format: "esm",
});
const { orderTrackerEntries, nextTrackerEvent } = await import(`data:text/javascript;base64,${Buffer.from(compiled.outputFiles[0].text).toString("base64")}`);
const today = "2026-12-04";
const entry = (raceName, status, fields = {}) => ({
  raceName, status, raceStartDate: null, entryOpensAt: null, resultsDate: null, typicalMonth: 6, ...fields,
});

test("groups and dates follow the next event with explicit fallback ranks", () => {
  const entries = [
    entry("Old loss", "didnt-get-in", { raceStartDate: "2025-01-01" }),
    entry("Month May", "watching", { typicalMonth: 5 }),
    entry("Fallback early", "entered", { raceStartDate: "2026-01-01" }),
    entry("Window later", "watching", { entryOpensAt: "2027-02-01T10:00:00-05:00" }),
    entry("New win", "got-in", { raceStartDate: "2028-01-01" }),
    entry("Result later", "entered", { resultsDate: "2027-02-01" }),
    entry("Window A", "watching", { entryOpensAt: "2027-01-01T00:00:00Z" }),
    entry("Window B", "watching", { entryOpensAt: "2027-01-01T00:00:00Z" }),
    entry("Month January", "watching", { typicalMonth: 1 }),
    entry("Race fallback", "watching", { raceStartDate: "2028-01-01" }),
    entry("New loss", "didnt-get-in", { raceStartDate: "2026-01-01" }),
    entry("Result early", "entered", { resultsDate: "2026-12-05" }),
    entry("Old win", "got-in", { raceStartDate: "2027-01-01" }),
    entry("Unknown loss", "didnt-get-in"),
  ];
  assert.deepEqual(orderTrackerEntries(entries, today).map((e) => e.raceName), [
    "Window A", "Window B", "Window later", "Race fallback", "Month January", "Month May",
    "Result early", "Result later", "Fallback early", "Old win", "New win",
    "New loss", "Old loss", "Unknown loss",
  ]);
  assert.equal(entries[0].raceName, "Old loss");
});

test("next event compares upcoming live events and breaks ties by race name", () => {
  const entries = [
    entry("Past", "watching", { entryOpensAt: "2026-12-03T23:00:00Z" }),
    entry("Berlin", "watching", { entryOpensAt: "2026-12-12T00:00:00Z" }),
    entry("Chicago", "entered", { resultsDate: "2026-12-05" }),
    entry("Archive", "didnt-get-in", { resultsDate: "2026-12-04" }),
  ];
  const next = nextTrackerEvent(entries, today);
  assert.deepEqual([next.entry.raceName, next.label, next.date], ["Chicago", "Result expected", "2026-12-05"]);
  entries.push(entry("Athens", "watching", { entryOpensAt: "2026-12-05T23:00:00+11:00" }));
  assert.deepEqual([nextTrackerEvent(entries, today).entry.raceName, nextTrackerEvent(entries, today).label], ["Athens", "Ballot opens"]);
  assert.equal(nextTrackerEvent([entries[0], entries[3]], today), null);
});
