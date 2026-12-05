import assert from "node:assert/strict";
import { test } from "node:test";
import { build } from "esbuild";

const compiled = await build({
  entryPoints: ["src/components/DateInput/dateAnchor.ts"],
  bundle: true,
  write: false,
  platform: "node",
  format: "esm",
});
const { dateAnchor, validDate } = await import(`data:text/javascript;base64,${Buffer.from(compiled.outputFiles[0].text).toString("base64")}`);
const today = "2026-12-04";
const anchor = (value, arrive, race, month, past = false) => dateAnchor(value, arrive, race, month, past, today);

test("existing value and trip dates take precedence over typical month", () => {
  assert.equal(anchor("2027-05-30T12:45", "2027-05-28", "2027-05-30", 5), "2027-05-30");
  assert.equal(anchor("", "2027-05-28", "2027-05-30", 5), "2027-05-28");
  assert.equal(anchor("", null, "2027-05-30", 5), "2027-05-30");
});

test("typical month uses the next or most recent first of the month", () => {
  assert.equal(anchor("", null, null, 5), "2027-05-01");
  assert.equal(anchor("", null, null, 5, true), "2026-05-01");
  assert.equal(anchor("", null, null, 12), "2027-12-01");
  assert.equal(anchor("", null, null, 12, true), "2026-12-01");
  assert.equal(dateAnchor("", null, null, 12, false, "2026-12-01"), "2026-12-01");
});

test("missing and partial anchors fall back safely", () => {
  assert.equal(anchor("", null, null, null), today);
  assert.equal(anchor("", "2027-0", null, 5), "2027-05-01");
  assert.equal(validDate("2028-02-29"), true);
  assert.equal(validDate("2027-02-29"), false);
});
