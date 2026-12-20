// What the backend integration tests prove for each operation of the contract, and a ratchet that keeps it.
//
// backend/tests/Nuqla.IntegrationTests/ApiCoverage.cs writes one line for every answer the API gives
// while the integration tests run. From them each operation of docs/contracts/openapi.v1.json gets marks:
//   success          a 2xx answer;
//   unauthenticated  401 to a request without a session;
//   forbidden        403 to a signed-in person without the role or the permission;
//   invalid          400 or 422 to a malformed request;
//   missing          404 for something that does not exist (or is outside the person's reach);
//   conflict         409: the state changed, a repeat with other content, a version that is stale.
// Each operation also has the marks it needs, from the contract: every one needs success; a signed-in one
// needs unauthenticated; one closed to some roles, or behind a staff permission, needs forbidden; one with a
// body or query needs invalid; one with an id in its path needs missing. Conflict is reported, not required.
// docs/quality/api-coverage.json holds the marks of the last full run. A mark may never be lost.
//
// Usage: node tools/verify-api-coverage.mjs                    checks the record itself
//        node tools/verify-api-coverage.mjs FILE.jsonl         checks a full run against the record
//        node tools/verify-api-coverage.mjs FILE.jsonl --write records that run
//        node tools/verify-api-coverage.mjs FILE.jsonl --partial  what a run of some tests adds to the record
//        add --gaps to list what each operation still needs
import fs from 'node:fs';
import assert from 'node:assert/strict';

const recorded = 'docs/quality/api-coverage.json';
const spec = JSON.parse(fs.readFileSync('docs/contracts/openapi.v1.json'));
const marks = ['success', 'unauthenticated', 'forbidden', 'invalid', 'missing', 'conflict'];
const allRoles = ['rider', 'captain', 'control'];
const shape = path => path.replace(/\{[^}]+\}/g, '{}');

// Marks an operation cannot earn as the API is built, each with the reason. Checked: a mark listed here
// that a run does earn is reported, so the list only ever shrinks.
const hiddenIds = 'staff resources scoped by city answer 403 for an id that does not exist, so a staff member learns nothing of records outside their reach';
const exempt = {
  missing: Object.fromEntries(['assignIncident', 'changeCaptainAccount', 'changeRiderAccount', 'decideApproval', 'decideSettlement',
    'getApproval', 'getCaptainById', 'getIncident', 'getTripEvents', 'listCaptainDocuments', 'listDispatchCandidates', 'reassignTrip',
    'requestCategoryApproval', 'requestPricingApproval', 'requestSettlementApproval', 'resolveIncident', 'reviewCaptain',
    'reviewDocument', 'reviewVehicle', 'updateCategory', 'updatePricing'].map(id => [id, hiddenIds])),
};
exempt.missing.revokeShare = 'stopping a share answers 204 whatever the trip: a captain who left the trip may still stop a link they made';
const unserved = 'not served: only MapReportingDashboard maps it, and the deployed API does not call it';
exempt.unauthenticated = { getReportSummary: unserved, listEvents: unserved };
exempt.invalid = { getReportSummary: unserved };

const operations = new Map();
for (const [path, methods] of Object.entries(spec.paths)) {
  for (const [method, op] of Object.entries(methods)) {
    const roles = op['x-roles'] ?? [];
    const anonymous = roles.includes('anonymous');
    const needs = ['success'];
    if (!anonymous) needs.push('unauthenticated');
    if (!anonymous && (allRoles.some(r => !roles.includes(r)) || op['x-control-permission'])) needs.push('forbidden');
    if (op.requestBody || (op.parameters ?? []).some(p => p.in === 'query' && p.required)) needs.push('invalid');
    if (path.includes('{')) needs.push('missing');
    operations.set(`${method.toUpperCase()} ${shape(path)}`, { id: op.operationId, needs: needs.filter(m => !exempt[m]?.[op.operationId]) });
  }
}

function read(file) {
  const found = new Map([...operations.values()].map(o => [o.id, new Set()]));
  for (const line of fs.readFileSync(file, 'utf8').split('\n').filter(Boolean)) {
    const e = JSON.parse(line);
    const op = operations.get(`${e.method} ${shape(e.route.replace(/:[^}]+\}/g, '}'))}`);
    if (!op) continue;
    const s = e.status, got = found.get(op.id);
    if (s >= 200 && s < 300) got.add('success');
    else if (s === 401 && !e.session) got.add('unauthenticated');
    else if (s === 403) got.add('forbidden');
    else if (s === 400 || s === 422) got.add('invalid');
    else if (s === 404) got.add('missing');
    else if (s === 409) got.add('conflict');
  }
  return new Map([...found].map(([id, set]) => [id, marks.filter(m => set.has(m))]));
}

const summarize = table => {
  let needed = 0, met = 0, complete = 0;
  for (const op of operations.values()) {
    const has = table[op.id] ?? [];
    needed += op.needs.length;
    const ok = op.needs.filter(n => has.includes(n)).length;
    met += ok;
    if (ok === op.needs.length) complete++;
  }
  return { operations: operations.size, complete, needed, met };
};

const args = process.argv.slice(2);
const file = args.find(a => !a.startsWith('--'));
const write = args.includes('--write'), gaps = args.includes('--gaps'), partial = args.includes('--partial');
const before = fs.existsSync(recorded) ? JSON.parse(fs.readFileSync(recorded))
  : (write ? { operations: {} } : assert.fail(`${recorded} is missing`));
const ids = [...operations.values()].map(o => o.id).sort();
if (!write || fs.existsSync(recorded)) {
  assert.deepEqual(Object.keys(before.operations).sort(), ids, 'every operation of the contract, and only those');
  if (!write) assert.deepEqual(before.summary, summarize(before.operations), 'the summary is stale');
}

const report = table => {
  if (!gaps) return;
  for (const op of [...operations.values()].sort((a, b) => a.id.localeCompare(b.id))) {
    const missing = op.needs.filter(n => !(table[op.id] ?? []).includes(n));
    if (missing.length) console.log(`  ${op.id}: needs ${missing.join(', ')}`);
  }
};

if (!file) {
  const s = before.summary;
  console.log(`PASS API coverage (recorded): ${s.complete} of ${s.operations} operations complete, ${s.met} of ${s.needed} needed marks.`);
  report(before.operations);
  process.exit(0);
}

const now = Object.fromEntries([...read(file)].sort(([a], [b]) => a.localeCompare(b)));
const earned = Object.entries(exempt).flatMap(([m, ids]) => Object.keys(ids).filter(id => now[id]?.includes(m)).map(id => `${id} ${m}`));
if (earned.length) console.log('Exempt marks now earned; take them off the exempt list:\n  ' + earned.join('\n  '));
const lost = [], gained = [];
for (const id of ids) for (const m of marks) {
  const had = (before.operations[id] ?? []).includes(m), has = now[id].includes(m);
  if (had && !has) lost.push(`${id} ${m}`);
  if (!had && has) gained.push(`${id} ${m}`);
}
if (partial) {
  // A run of some tests only: what it adds to the record, nothing more.
  console.log(gained.length ? 'Adds:\n  ' + gained.join('\n  ') : 'Adds nothing to the record.');
  process.exit(0);
}
if (lost.length) { console.error('API coverage lost:\n  ' + lost.join('\n  ')); process.exit(1); }
if (write) {
  const out = { note: 'Written by tools/verify-api-coverage.mjs from a full run of the backend integration tests. Do not edit by hand.',
    summary: summarize(now), operations: now };
  fs.writeFileSync(recorded, JSON.stringify(out, null, 1) + '\n');
  console.log('Written:', out.summary);
} else {
  const s = summarize(now);
  console.log(`PASS API coverage: ${s.complete} of ${s.operations} operations complete, ${s.met} of ${s.needed} needed marks.`);
  if (gained.length) console.log('New, to record with --write:\n  ' + gained.join('\n  '));
}
report(now);
