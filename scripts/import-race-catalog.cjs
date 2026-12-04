const path = require('node:path');
const { spawnSync } = require('node:child_process');
const races = require('./race-catalog.json');

const majorIds = [
  'run-london-marathon', 'run-tokyo-marathon', 'run-boston-marathon',
  'run-sydney-marathon', 'run-berlin-marathon', 'run-chicago-marathon', 'run-nyc-marathon'
];
const addedIds = [
  'run-eugene-marathon', 'tri-703-victoria', 'run-seattle-marathon-summer-events',
  'tri-lake-wilderness-triathlon', 'run-runx-seattle', 'tri-seafair-triathlon',
  'swim-fat-salmon', 'tri-lake-meridian-triathlon', 'run-seattle-marathon',
  'tri-chelanathon', 'run-monterrey-marathon'
];
const classes = {
  run: ['5k', '10k', 'half', 'marathon', 'ultra'],
  triathlon: ['sprint', 'olympic', '70.3', 'full'],
  swim: ['1k', '2k', '5k', '10k-plus'],
  cycling: ['under-100k', '100k-plus', '160k-plus'],
  hyrox: []
};
if (races.length !== 85 || new Set(races.map(r => r.id)).size !== 85)
  throw new Error('The seed must contain 85 distinct race IDs.');
for (const race of races) {
  const allowed = classes[race.discipline];
  if (!allowed || !Array.isArray(race.distanceClasses) ||
      JSON.stringify(race.distanceClasses) !== JSON.stringify(allowed.filter(value => race.distanceClasses.includes(value))))
    throw new Error(`Invalid or unordered distance classes for ${race.id}.`);
}
if ([...majorIds, ...addedIds].some(id => !races.some(race => race.id === id)))
  throw new Error('The seed is missing a required race.');

const modes = ['--update-majors', '--insert-missing', '--sync-distances', '--validate-only'].filter(mode => process.argv.includes(mode));
if (modes.length > 1 || process.argv.slice(2).some(arg => !modes.includes(arg)))
  throw new Error('Choose at most one supported import mode.');
if (modes[0] === '--validate-only') {
  console.log('Seed validated: 85 races with canonical distance class sets.');
  process.exit(0);
}
let command = '--seed-races';
let input = races;
if (modes[0] === '--update-majors') {
  command = '--update-major-windows';
  input = races.filter(race => majorIds.includes(race.id))
    .map(({ id, entryOpensAt, entryClosesAt, resultsDate, lastVerified }) =>
      ({ id, entryOpensAt, entryClosesAt, resultsDate, lastVerified }));
} else if (modes[0] === '--insert-missing') {
  command = '--insert-missing-races';
  input = races.filter(race => addedIds.includes(race.id));
} else if (modes[0] === '--sync-distances') {
  command = '--sync-race-distances';
}
const root = path.resolve(__dirname, '..');
const result = spawnSync('dotnet', ['run', '--project', path.join(root, 'api', 'TransitionZero.Api'),
  '--configuration', 'Release', '--no-launch-profile', '--', command], {
  cwd: root, input: JSON.stringify(input), stdio: ['pipe', 'inherit', 'inherit'],
  env: { ...process.env, ASPNETCORE_ENVIRONMENT: 'Development' }
});
if (result.error) throw result.error;
if (result.status !== 0) process.exit(result.status ?? 1);
