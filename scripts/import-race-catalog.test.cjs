const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const { test } = require('node:test');
const windows = require('./major-entry-windows.json');
const verified = require('./verified-races-2026-12-03.json');

test('original catalog import mapping includes the checked-in major window seed', () => {
  const ids = [
    ...windows.map(r => r.id), 'run-paris-marathon',
    'tri-kona-world-championship', 'tri-703-world-championship-chattanooga',
    'hyrox-world-championship-hong-kong', 'swim-great-north-swim',
    'bike-gran-fondo-worlds', 'swim-bosphorus'
  ];
  while (ids.length < 74) ids.push(`fixture-${ids.length}`);
  const categories = [...Array(14).fill('run'), ...Array(20).fill('triathlon'),
    ...Array(18).fill('hyrox'), ...Array(12).fill('bike'), ...Array(10).fill('swim')];
  const entryTypes = [...Array(10).fill('Ballot'), 'Qualifying time',
    ...Array(4).fill('Qualification only'), ...Array(59).fill('Open entry')];
  const fixture = ids.map((id, i) => ({
    id, name: id, category: categories[i], entry: entryTypes[i], city: 'Test',
    country: 'Test', distanceLabel: 'Test', typicalMonth: 1,
    source: 'curated', lastVerified: '2026-11-25', nextDate: i < 52 ? '2027-01-01' : null
  }));
  const source = `export const RACE_CATALOG: RaceCatalogItem[] = ${JSON.stringify(fixture).slice(0, -1)}\n];`;
  let imported;
  const script = fs.readFileSync(path.join(__dirname, 'import-race-catalog.cjs'), 'utf8');
  vm.runInNewContext(script, {
    __dirname,
    require(name) {
      if (name === 'node:fs') return { readFileSync: () => source };
      if (name === './major-entry-windows.json') return windows;
      if (name === './verified-races-2026-12-03.json') return verified;
      if (name === 'node:child_process') return { spawnSync: (_command, _args, options) => {
        imported = JSON.parse(options.input);
        return { status: 0 };
      } };
      return require(name);
    },
    process: { argv: ['node', 'import-race-catalog.cjs', 'fixture.ts'], env: {}, exit: () => { throw new Error('Unexpected exit'); } },
    console
  });
  for (const expected of windows) {
    const race = imported.find(item => item.id === expected.id);
    for (const field of ['entryOpensAt', 'entryClosesAt', 'resultsDate', 'lastVerified'])
      assert.equal(race[field], expected[field], `${expected.id}: ${field}`);
  }
  const paris = imported.find(item => item.id === 'run-paris-marathon');
  assert.equal(imported.length, 85);
  assert.deepEqual(imported.slice(74), verified);
  assert.equal(paris.entryOpensAt, null);
  assert.equal(paris.entryClosesAt, null);
  assert.equal(paris.resultsDate, null);
  assert.equal(paris.lastVerified, '2026-11-25');
});

test('insert-missing sends only the verified seed to the guarded API command', () => {
  let command;
  const script = fs.readFileSync(path.join(__dirname, 'import-race-catalog.cjs'), 'utf8');
  assert.throws(() => vm.runInNewContext(script, {
    __dirname,
    require(name) {
      if (name === 'node:child_process') return { spawnSync: (program, args, options) => {
        command = { program, args, input: JSON.parse(options.input) };
        return { status: 0 };
      } };
      return require(name);
    },
    process: { argv: ['node', 'import-race-catalog.cjs', '--insert-missing'], env: {},
      exit: () => { throw new Error('exit'); } },
    console
  }), /exit/);
  assert.equal(command.program, 'dotnet');
  assert.equal(command.args.at(-1), '--insert-missing-races');
  assert.deepEqual(command.input, verified);
});
