const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const { test } = require('node:test');
const seed = require('./race-catalog.json');
const windows = require('./major-entry-windows.json');
const verified = require('./verified-races-2026-12-03.json');
const script = fs.readFileSync(path.join(__dirname, 'import-race-catalog.cjs'), 'utf8');

function run(args, races = seed) {
  let command;
  vm.runInNewContext(script, {
    __dirname,
    require(name) {
      if (name === './race-catalog.json') return races;
      if (name === 'node:child_process') return { spawnSync: (program, argv, options) => {
        command = { program, argv, input: JSON.parse(options.input) };
        return { status: 0 };
      } };
      return require(name);
    },
    process: { argv: ['node', 'import-race-catalog.cjs', ...args], env: {} },
    console, URL
  });
  return command;
}

test('canonical seed preserves reconciled major windows and all later races', () => {
  const command = run([]);
  assert.equal(command.argv.at(-1), '--seed-races');
  assert.equal(command.input.length, 88);
  for (const expected of windows) {
    const race = command.input.find(item => item.id === expected.id);
    for (const field of ['entryOpensAt', 'entryClosesAt', 'resultsDate', 'lastVerified'])
      assert.equal(race[field], expected[field], `${expected.id}: ${field}`);
  }
  for (const expected of verified) {
    const { distanceClasses, ...race } = command.input.find(item => item.id === expected.id);
    assert.deepEqual(race, expected.id === 'tri-703-victoria'
      ? { ...expected, distanceLabel: 'Half · 1.9 / 90 / 21.1 km' } : expected);
    assert.ok(Array.isArray(distanceClasses));
  }
});

test('catalog sync and audit use the full seed including metadata for new rows', () => {
  for (const [mode, expected] of [['--sync', '--sync-race-catalog'], ['--audit', '--audit-race-catalog']]) {
    const command = run([mode]);
    assert.equal(command.argv.at(-1), expected);
    assert.equal(command.input.length, 88);
    const race = command.input.find(item => item.id === 'swim-usms-ownc-medford');
    assert.equal(race.nextDate, null);
    assert.equal(race.source, new URL(race.officialUrl).hostname);
    assert.equal(race.lastVerified, '2026-12-05');
  }
});

test('standardized catalog has the intended additions, removals and verified dates', () => {
  const ids = new Set(seed.map(race => race.id));
  for (const id of ['hyrox-berlin', 'swim-escape-alcatraz', 'swim-uss-midwinter'])
    assert.equal(ids.has(id), false);
  for (const id of ['swim-alcatraz-sharkfest', 'tri-escape-from-alcatraz',
    'swim-usms-ownc-sarasota', 'swim-usms-ownc-napa',
    'swim-usms-ownc-charlottesville', 'swim-usms-ownc-medford'])
    assert.equal(ids.has(id), true);
  for (const race of seed) {
    assert.ok(['http:', 'https:'].includes(new URL(race.officialUrl).protocol), race.id);
    assert.ok(!race.nextDate || race.nextDate >= '2026-12-05', race.id);
  }
  for (const id of ['swim-usms-ownc-charlottesville', 'swim-usms-ownc-medford'])
    assert.equal(seed.find(race => race.id === id).nextDate, null);
});

test('sync passes canonical sets to the guarded API and rejects invalid sets', () => {
  const command = run(['--sync-distances']);
  assert.equal(command.argv.at(-1), '--sync-race-distances');
  assert.deepEqual(command.input.find(item => item.id === 'run-eugene-marathon').distanceClasses, ['half', 'marathon']);
  const invalid = structuredClone(seed);
  invalid.find(item => item.id === 'run-eugene-marathon').distanceClasses = ['marathon', 'half'];
  assert.throws(() => run([], invalid), /Invalid or unordered distance classes/);
  invalid.find(item => item.id === 'run-eugene-marathon').distanceClasses = null;
  assert.throws(() => run([], invalid), /Invalid or unordered distance classes/);
});

test('insert-missing sends the eleven canonical records to the guarded API', () => {
  const command = run(['--insert-missing']);
  assert.equal(command.argv.at(-1), '--insert-missing-races');
  assert.deepEqual(command.input.map(item => item.id).sort(), verified.map(item => item.id).sort());
});

test('major window updates come from the canonical seed', () => {
  const command = run(['--update-majors']);
  assert.equal(command.argv.at(-1), '--update-major-windows');
  assert.equal(command.input.length, 7);
  for (const expected of windows) {
    assert.deepEqual(command.input.find(item => item.id === expected.id), expected);
  }
});
