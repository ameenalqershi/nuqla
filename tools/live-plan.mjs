// Which live test files to run, one shard each (see docs/quality/live-tests.ar.md).
//
//   node tools/live-plan.mjs --all              every file in packages/nuqla_live_tests/test
//   node tools/live-plan.mjs --changed BASE     the files a change since BASE can affect
//   node tools/live-plan.mjs --files a,b        exactly these files (each must exist)
//   node tools/live-plan.mjs --paths p,q        the files these changed paths can affect
//
// Prints a JSON array of file names; the reason for each choice goes to stderr.
// --changed is for work in progress only (a draft pull request, a manual run): before a merge,
// and on main, CI always runs --all, and the live job refuses a partial run there.
//
// What a change can affect, from the narrowest rule to the widest:
//   - text no program reads (markdown, docs outside docs/contracts and docs/quality): nothing;
//   - another package's own tests (apps/*/test, packages/*/test): nothing;
//   - a live test file: that file;
//   - an original screen apps/<app>/lib/features/design/generated/screen_NN.dart: the files whose
//     tests reached that screen in the last full run (docs/quality/live-screen-coverage.json);
//   - anything else (backend, packages, apps, the live support code, contracts, tools, CI): every file.
import fs from 'node:fs';
import { execFileSync } from 'node:child_process';

const folder = 'packages/nuqla_live_tests/test';
const all = fs.readdirSync(folder).filter(f => f.endsWith('_test.dart')).sort();
const say = message => process.stderr.write(message + '\n');
const [mode, value] = process.argv.slice(2);

function changed(base) {
  const out = execFileSync('git', ['diff', '--name-only', `${base}...HEAD`], { encoding: 'utf8' });
  return out.split('\n').filter(Boolean);
}

function affected(paths) {
  const coverage = JSON.parse(fs.readFileSync('docs/quality/live-screen-coverage.json', 'utf8')).screens;
  const chosen = new Set();
  for (const path of paths) {
    if (/\.md$/.test(path) || (/^docs\//.test(path) && !/^docs\/(contracts|quality)\//.test(path))) {
      say(`${path}: read by no program, no live file`);
      continue;
    }
    if (/^(apps|packages)\/(?!nuqla_live_tests\/)[a-z_]+\/test\//.test(path)) {
      say(`${path}: another package's own tests, never imported by a live test, no live file`);
      continue;
    }
    const test = path.match(/^packages\/nuqla_live_tests\/test\/([a-z0-9_]+_test\.dart)$/);
    if (test) {
      if (all.includes(test[1])) { chosen.add(test[1]); say(`${path}: itself`); }
      else say(`${path}: removed, no live file`);
      continue;
    }
    const screen = path.match(/^apps\/(rider|captain|control)\/lib\/features\/design\/generated\/screen_(\d+)\.dart$/);
    if (screen) {
      const key = `${screen[1]}-${screen[2].padStart(2, '0')}`;
      const marks = coverage[key];
      if (!marks) { say(`${path}: screen ${key} not in the record, every file`); return all; }
      const files = new Set([...marks.seen, ...marks.success, ...marks.error].map(t => t.split(': ')[0]));
      for (const f of files) if (all.includes(f)) chosen.add(f);
      say(`${path}: screen ${key}, reached by ${[...files].join(', ') || 'no live test'}`);
      continue;
    }
    say(`${path}: may change any journey, every file`);
    return all;
  }
  return all.filter(f => chosen.has(f));
}

let plan;
if (mode === '--all') plan = all;
else if (mode === '--changed' && value) plan = affected(changed(value));
else if (mode === '--paths' && value !== undefined) plan = affected(value.split(',').filter(Boolean));
else if (mode === '--files' && value !== undefined) {
  plan = value.split(',').map(f => f.trim()).filter(Boolean).map(f => f.replace(/^.*\//, ''));
  for (const f of plan) if (!all.includes(f)) throw new Error(`No live test file ${f}`);
} else {
  say('Usage: node tools/live-plan.mjs --all | --changed BASE | --files a_test.dart,b_test.dart');
  process.exit(2);
}
process.stdout.write(JSON.stringify(plan) + '\n');
