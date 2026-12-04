import assert from "node:assert/strict";
import { createRequire } from "node:module";
import { test } from "node:test";
import React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { build } from "esbuild";

const compiled = await build({
  entryPoints: ["src/components/RacePicker/OfficialSiteLink.tsx"],
  bundle: true,
  write: false,
  platform: "node",
  format: "cjs",
  external: ["react", "react/jsx-runtime"],
});
const module = { exports: {} };
new Function("require", "module", "exports", compiled.outputFiles[0].text)(
  createRequire(import.meta.url), module, module.exports,
);
const { OfficialSiteLink } = module.exports;

test("official URL renders a text link opening in a new tab", () => {
  const html = renderToStaticMarkup(React.createElement(OfficialSiteLink, {
    url: "https://example.com/race",
    className: "race-link",
  }));
  assert.match(html, /href="https:\/\/example\.com\/race"/);
  assert.match(html, /target="_blank"/);
  assert.match(html, /rel="noopener noreferrer"/);
  assert.match(html, />Official site ↗<\/a>$/);
});

test("a missing official URL renders nothing", () => {
  assert.equal(renderToStaticMarkup(React.createElement(OfficialSiteLink, {
    url: null,
    className: "race-link",
  })), "");
});
