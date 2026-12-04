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
    console
  });
  return command;
}

test('canonical seed preserves reconciled major windows and all later races', () => {
  const command = run([]);
  assert.equal(command.argv.at(-1), '--seed-races');
  assert.equal(command.input.length, 85);
  for (const expected of windows) {
    const race = command.input.find(item => item.id === expected.id);
    for (const field of ['entryOpensAt', 'entryClosesAt', 'resultsDate', 'lastVerified'])
      assert.equal(race[field], expected[field], `${expected.id}: ${field}`);
  }
  for (const expected of verified) {
    const { distanceClasses, ...race } = command.input.find(item => item.id === expected.id);
    assert.deepEqual(race, expected);
    assert.ok(Array.isArray(distanceClasses));
  }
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
  assert.deepEqual(command.input.map(item => item.id), verified.map(item => item.id));
});

test('major window updates come from the canonical seed', () => {
  const command = run(['--update-majors']);
  assert.equal(command.argv.at(-1), '--update-major-windows');
  assert.equal(command.input.length, 7);
  for (const expected of windows) {
    assert.deepEqual(command.input.find(item => item.id === expected.id), expected);
  }
});
