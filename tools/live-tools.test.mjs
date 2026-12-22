// Checks of the tools that split the live tests over runners and gather them again
// (tools/live-plan.mjs, tools/live-gather.mjs). Run by CI: node --test tools/live-tools.test.mjs
import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { spawnSync } from 'node:child_process';

const node = (args, env = {}) => spawnSync('node', args, { encoding: 'utf8', env: { ...process.env, ...env } });
const plan = (...args) => {
  const r = node(['tools/live-plan.mjs', ...args]);
  assert.equal(r.status, 0, r.stderr);
  return JSON.parse(r.stdout);
};
const all = plan('--all');
const coverage = JSON.parse(fs.readFileSync('docs/quality/live-screen-coverage.json', 'utf8')).screens;

test('every live test file is planned, each once, and nothing else', () => {
  const files = fs.readdirSync('packages/nuqla_live_tests/test').filter(f => f.endsWith('_test.dart')).sort();
  assert.deepEqual(all, files);
  assert.ok(all.length >= 10);
});

test('a change that may reach any journey runs every file', () => {
  for (const p of ['backend/src/Nuqla.Api/Program.cs', 'packages/nuqla_app/lib/nuqla_app.dart', 'packages/nuqla_live_tests/test/support/live.dart',
    'apps/rider/lib/main.dart', 'docs/contracts/openapi.v1.json', 'tools/live-tests.sh', '.github/workflows/ci.yml', 'packages/nuqla_live_tests/pubspec.yaml'])
    assert.deepEqual(plan('--paths', p), all, p);
  // One such path among narrow ones is enough.
  assert.deepEqual(plan('--paths', `README.md,backend/src/Nuqla.Domain/Trip.cs`), all);
});

test('text no program reads, and other packages\' own tests, run no live file', () => {
  assert.deepEqual(plan('--paths', 'README.md,docs/DEMO.ar.md,apps/rider/test/keyboard_field_test.dart,packages/nuqla_core/test/x_test.dart'), []);
});

test('a live test file runs itself', () => {
  assert.deepEqual(plan('--paths', `packages/nuqla_live_tests/test/${all[0]}`), [all[0]]);
});

test('an original screen runs exactly the files that reached it in the last full run', () => {
  const [key, marks] = Object.entries(coverage).find(([, m]) => m.seen.length);
  const [app, number] = key.split('-');
  const expected = [...new Set([...marks.seen, ...marks.success, ...marks.error].map(t => t.split(': ')[0]))].sort();
  assert.deepEqual(plan('--paths', `apps/${app}/lib/features/design/generated/screen_${number}.dart`), expected);
  assert.deepEqual(plan('--paths', 'apps/rider/lib/features/design/generated/screen_999.dart'), all, 'an unknown screen runs every file');
});

test('a named file must exist', () => {
  assert.notEqual(node(['tools/live-plan.mjs', '--files', 'no_such_test.dart']).status, 0);
  assert.deepEqual(plan('--files', `${all[1]},test/${all[0]}`), [all[1], all[0]]);
});

function gather(planned, { passed = planned, records = planned, env = {}, writer = f => f } = {}) {
  const folder = fs.mkdtempSync(path.join(os.tmpdir(), 'live-gather-'));
  for (const f of passed) fs.writeFileSync(path.join(folder, `${f}.passed`), '');
  for (const f of records) fs.writeFileSync(path.join(folder, `${f}.jsonl`), JSON.stringify({ file: writer(f), test: 't', event: 'see', screen: 'rider-01' }) + '\n');
  const out = path.join(folder, 'all.jsonl');
  const full = JSON.stringify(planned) === JSON.stringify(all);
  const r = node(['tools/live-gather.mjs', folder, out], { PLAN: 'success', FILES: planned.length ? 'success' : 'skipped', DEMO: full ? 'success' : 'skipped',
    PLANNED: JSON.stringify(planned), FULL: String(full), EVENT: 'pull_request', DRAFT: 'false', ...env });
  return { ...r, lines: fs.existsSync(out) ? fs.readFileSync(out, 'utf8').trim().split('\n').filter(Boolean) : null };
}

test('a full run passes only when every file passed and left its record, and joins every record', () => {
  const ok = gather(all);
  assert.equal(ok.status, 0, ok.stderr);
  assert.equal(ok.lines.length, all.length);
  assert.notEqual(gather(all, { passed: all.slice(1) }).status, 0, 'a file without its pass');
  const quiet = gather(all, { records: all.slice(1) });
  assert.equal(quiet.status, 0, 'a file that reached no screen records nothing; the screen ratchet judges what it proved');
  assert.equal(quiet.lines.length, all.length - 1);
  assert.notEqual(gather(all, { writer: f => (f === all[0] ? all[1] : f) }).status, 0, 'a record that names another file');
  assert.notEqual(gather(all, { env: { FILES: 'failure' } }).status, 0, 'a failed runner');
  assert.notEqual(gather(all, { env: { FILES: 'cancelled' } }).status, 0, 'a cancelled runner');
  assert.notEqual(gather(all, { env: { DEMO: 'failure' } }).status, 0, 'a failed demo');
  assert.notEqual(gather(all, { env: { DEMO: 'skipped' } }).status, 0, 'a full run without the demo');
  assert.notEqual(gather(all, { env: { PLAN: 'failure' } }).status, 0, 'no plan');
});

test('part of the files is accepted only for work in progress', () => {
  const some = all.slice(0, 2);
  assert.notEqual(gather(some).status, 0, 'a pull request ready for review');
  assert.notEqual(gather(some, { env: { EVENT: 'push' } }).status, 0, 'main');
  assert.equal(gather(some, { env: { DRAFT: 'true' } }).status, 0, 'a draft');
  assert.equal(gather(some, { env: { EVENT: 'workflow_dispatch' } }).status, 0, 'a manual run');
  assert.equal(gather([], { env: { DRAFT: 'true' } }).status, 0, 'a draft that changed only text');
  assert.notEqual(gather([], {}).status, 0, 'nothing at all before a merge');
  assert.notEqual(gather(some, { env: { DRAFT: 'true', FULL: 'true' } }).status, 0, 'a plan that lies about being full');
});
