const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const { spawnSync } = require('node:child_process');

const majorWindows = require('./major-entry-windows.json');
const verifiedRaces = require('./verified-races-2026-12-03.json');
const updateMajors = process.argv.includes('--update-majors');
const insertMissing = process.argv.includes('--insert-missing');
if (updateMajors && insertMissing) throw new Error('Choose only one update mode.');
if (updateMajors || insertMissing) {
  const root = path.resolve(__dirname, '..');
  const result = spawnSync('dotnet', ['run', '--project', path.join(root, 'api', 'TransitionZero.Api'),
    '--configuration', 'Release', '--no-launch-profile', '--', updateMajors ? '--update-major-windows' : '--insert-missing-races'], {
    cwd: root, input: JSON.stringify(updateMajors ? majorWindows : verifiedRaces), stdio: ['pipe', 'inherit', 'inherit'],
    env: { ...process.env, ASPNETCORE_ENVIRONMENT: 'Development' }
  });
  if (result.error) throw result.error;
  if (result.status !== 0) process.exit(result.status ?? 1);
  process.exit(0);
}

const seedPath = process.argv[2];
if (!seedPath) throw new Error('Provide the path to transitionzero-race-catalog-seed.ts.');
const source = fs.readFileSync(seedPath, 'utf8');
const match = source.match(/export const RACE_CATALOG:\s*RaceCatalogItem\[\]\s*=\s*(\[[\s\S]*?\n\]);/);
if (!match) throw new Error('Cannot locate the race catalog array in the seed.');
const input = vm.runInNewContext(`(${match[1]})`, {}, { timeout: 1000 });
if (!Array.isArray(input)) throw new Error('Seed does not export RACE_CATALOG.');

const entries = {
  'Open entry': 'open', Ballot: 'ballot', Lottery: 'ballot',
  'Qualifying time': 'qualifying-time', 'Qualification only': 'qualification-only'
};
const ranks = [
  'run-london-marathon', 'run-boston-marathon', 'run-berlin-marathon',
  'run-chicago-marathon', 'run-nyc-marathon', 'run-tokyo-marathon',
  'tri-kona-world-championship', 'hyrox-world-championship-hong-kong',
  'bike-gran-fondo-worlds', 'swim-bosphorus'
];
const endDates = {
  'run-london-marathon': '2027-04-25',
  'tri-703-world-championship-chattanooga': '2027-08-29',
  'hyrox-world-championship-hong-kong': '2027-06-13',
  'swim-great-north-swim': '2027-06-13',
  'bike-gran-fondo-worlds': '2027-08-24'
};
const disciplines = { run: 'run', triathlon: 'triathlon', hyrox: 'hyrox', bike: 'cycling', swim: 'swim' };
const windowsById = new Map(majorWindows.map(({ id, ...values }) => [id, values]));
if (windowsById.size !== 7 || majorWindows.some(r => !input.some(item => item.id === r.id)))
  throw new Error('Major entry window seed IDs do not match the catalog.');
const races = input.map(r => {
  if (!Object.hasOwn(disciplines, r.category) || !Object.hasOwn(entries, r.entry))
    throw new Error(`Unknown category or entry type for ${r.id}.`);
  if (r.source !== 'curated' || r.lastVerified !== '2026-11-25' ||
      !Number.isInteger(r.typicalMonth) || r.typicalMonth < 1 || r.typicalMonth > 12)
    throw new Error(`Invalid source, verification date, or month for ${r.id}.`);
  return {
    id: r.id, name: r.name, discipline: disciplines[r.category], series: r.series ?? null,
    city: r.city, country: r.country, distanceLabel: r.distanceLabel, entryType: entries[r.entry],
    nextDate: r.nextDate ?? null, nextEndDate: endDates[r.id] ?? null,
    typicalMonth: r.typicalMonth, entryOpensAt: null, entryClosesAt: null, resultsDate: null, officialUrl: null,
    featuredRank: ranks.includes(r.id) ? ranks.indexOf(r.id) + 1 : null,
    source: r.source, lastVerified: r.lastVerified, ...windowsById.get(r.id)
  };
});
const count = (predicate) => races.filter(predicate).length;
for (const [discipline, expected] of Object.entries({ run: 14, triathlon: 20, hyrox: 18, cycling: 12, swim: 10 })) {
  if (count(r => r.discipline === discipline) !== expected) throw new Error(`Unexpected ${discipline} count.`);
}
for (const [entryType, expected] of Object.entries({ open: 59, ballot: 10, 'qualifying-time': 1, 'qualification-only': 4 })) {
  if (count(r => r.entryType === entryType) !== expected) throw new Error(`Unexpected ${entryType} count.`);
}
if (races.length !== 74 || count(r => r.nextDate !== null) !== 52 ||
    count(r => r.featuredRank !== null) !== 10 || count(r => r.nextEndDate !== null) !== 5)
  throw new Error('Seed counts do not match the expected catalog.');
if (verifiedRaces.length !== 11 || new Set([...races, ...verifiedRaces].map(r => r.id)).size !== 85)
  throw new Error('Verified race IDs must be distinct from the original catalog.');
races.push(...verifiedRaces);

if (process.argv.includes('--validate-only')) {
  console.log('Seed mapping validated: 85 races, 61 dates, 10 featured, 5 end dates.');
  process.exit(0);
}
const root = path.resolve(__dirname, '..');
const result = spawnSync('dotnet', ['run', '--project', path.join(root, 'api', 'TransitionZero.Api'),
  '--configuration', 'Release', '--no-launch-profile', '--', '--seed-races'], {
  cwd: root, input: JSON.stringify(races), stdio: ['pipe', 'inherit', 'inherit'],
  env: { ...process.env, ASPNETCORE_ENVIRONMENT: 'Development' }
});
if (result.error) throw result.error;
if (result.status !== 0) process.exit(result.status ?? 1);
