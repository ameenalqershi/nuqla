// What the live tests prove on each of the 188 original screens, and a ratchet that keeps it.
//
// tools/live-tests.sh writes one line for each event of a live test (build/live-coverage.jsonl):
// a screen seen, a button pressed on it, the server's answer to the operations bound to that
// screen, and a refusal the test checked on purpose. From them each screen gets three marks:
//   seen     a live test reached the screen in the real app;
//   success  a press on it got a successful answer from an operation bound to the screen,
//            or, for a screen bound to no operation, a press on it was made;
//   error    a command bound to it was refused (4xx), or the app refused a wrong input the test typed.
// docs/quality/live-screen-coverage.json holds the marks of the last full run. A mark may never be
// lost; a new one is reported, and written down with --write, so the list of gaps only ever shrinks.
//
// Usage: node tools/verify-live-screens.mjs                   checks the recorded list itself
//        node tools/verify-live-screens.mjs FILE.jsonl        checks a full live run against it
//        node tools/verify-live-screens.mjs FILE.jsonl --write  records that run's marks
import fs from 'node:fs';
import assert from 'node:assert/strict';

const recorded = 'docs/quality/live-screen-coverage.json';
const spec = JSON.parse(fs.readFileSync('docs/contracts/openapi.v1.json'));
const audit = JSON.parse(fs.readFileSync('docs/contracts/screen-field-action-audit.json'));
assert.equal(audit.screens.length, 188);
const screens = new Map(audit.screens.map(s => [s.screen, s]));

const routes = Object.entries(spec.paths).flatMap(([path, methods]) => Object.entries(methods).map(([method, op]) => ({
  method: method.toUpperCase(), id: op.operationId,
  pattern: new RegExp('^' + path.replace(/\{[^}]+\}/g, '[^/]+') + '$'),
  holes: (path.match(/\{/g) ?? []).length,
}))).sort((a, b) => a.holes - b.holes);
// A literal path wins over a template that also matches it: /captains/locations is not /captains/{id}.
const operation = (method, path) => routes.find(r => r.method === method && r.pattern.test(path))?.id;

function marks(lines) {
  const found = new Map([...screens.keys()].map(s => [s, { seen: [], success: [], error: [], failure: [] }]));
  const add = (screen, mark, test) => {
    const m = found.get(screen);
    if (m && !m[mark].includes(test)) m[mark].push(test);
  };
  for (const line of lines) {
    const e = JSON.parse(line);
    const test = `${e.file}: ${e.test}`;
    const screen = screens.get(e.screen);
    if (!screen) continue;
    const bound = screen.screenOperationIds;
    if (e.event === 'see') add(e.screen, 'seen', test);
    if (e.event === 'press') {
      add(e.screen, 'seen', test);
      if (bound.length === 0) add(e.screen, 'success', test);
    }
    if (e.event === 'answer' && bound.includes(operation(e.method, e.path))) {
      // A refused read is often only a page polling at a bad moment; a refused command was asked for.
      if (e.status >= 500) add(e.screen, 'failure', test);
      else if (e.status < 400) add(e.screen, 'success', test);
      else if (e.method !== 'GET') add(e.screen, 'error', test);
    }
    if (e.event === 'refusal') add(e.screen, 'error', test);
  }
  for (const m of found.values()) for (const list of Object.values(m)) list.sort();
  return found;
}

const summary = found => {
  const count = mark => [...found.values()].filter(m => m[mark].length > 0).length;
  return { seen: count('seen'), success: count('success'), error: count('error'),
    complete: [...found.values()].filter(m => m.seen.length && m.success.length && m.error.length).length };
};

const [file, flag] = process.argv.slice(2);
const empty = { screens: Object.fromEntries([...screens.keys()].map(s => [s, { seen: [], success: [], error: [] }])) };
empty.summary = { seen: 0, success: 0, error: 0, complete: 0 };
// The first --write starts the record from nothing.
const before = fs.existsSync(recorded) || flag !== '--write' ? JSON.parse(fs.readFileSync(recorded)) : empty;
assert.deepEqual(Object.keys(before.screens).sort(), [...screens.keys()].sort(), 'every original screen, and only those');
for (const [name, m] of Object.entries(before.screens)) {
  for (const mark of ['seen', 'success', 'error']) assert(Array.isArray(m[mark]), `${name} ${mark}`);
  if (m.success.length || m.error.length) assert(m.seen.length, `${name} has marks without being seen`);
}
assert.deepEqual(before.summary, summary(new Map(Object.entries(before.screens))), 'the summary is stale');

if (!file) {
  const s = before.summary;
  console.log(`PASS live screen coverage (recorded): ${s.seen} seen, ${s.success} with success, ${s.error} with an error case, ${s.complete} of 188 complete.`);
  process.exit(0);
}

const now = marks(fs.readFileSync(file, 'utf8').split('\n').filter(Boolean));
const lost = [], gained = [];
for (const [name, m] of now) {
  for (const mark of ['seen', 'success', 'error']) {
    const had = before.screens[name][mark].length > 0, has = m[mark].length > 0;
    if (had && !has) lost.push(`${name} ${mark} (was: ${before.screens[name][mark].join('; ')})`);
    if (!had && has) gained.push(`${name} ${mark}`);
  }
}
if (flag === '--write') {
  if (lost.length) { console.error('Not written: marks were lost.\n  ' + lost.join('\n  ')); process.exit(1); }
  const screensOut = Object.fromEntries([...now].sort(([a], [b]) => a.localeCompare(b)).map(([n, m]) =>
    [n, { seen: m.seen, success: m.success, error: m.error }]));
  const out = { note: 'Written by tools/verify-live-screens.mjs from a full run of tools/live-tests.sh. Do not edit by hand.',
    summary: summary(new Map(Object.entries(screensOut))), screens: screensOut };
  fs.writeFileSync(recorded, JSON.stringify(out, null, 1) + '\n');
  console.log('Written:', out.summary, gained.length ? `\nNew: ${gained.join(', ')}` : '');
  process.exit(0);
}
const failures = [...now].filter(([, m]) => m.failure?.length).map(([n, m]) => `${n}: ${m.failure.join('; ')}`);
if (lost.length) console.error('Live coverage lost:\n  ' + lost.join('\n  '));
if (gained.length) console.log('New live coverage, to record with --write:\n  ' + gained.join('\n  '));
if (lost.length) process.exit(1);
const s = summary(now);
console.log(`PASS live screen coverage: ${s.seen} seen, ${s.success} with success, ${s.error} with an error case, ${s.complete} of 188 complete.`);
if (failures.length) console.log('Server errors (5xx) seen during the run:\n  ' + failures.join('\n  '));
