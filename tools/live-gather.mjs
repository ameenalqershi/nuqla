// The one result of the live tests in CI (.github/workflows/ci.yml, job "live"). See docs/quality/live-tests.ar.md.
//
// Usage: node tools/live-gather.mjs FOLDER OUT.jsonl
// FOLDER holds what each live runner left: FILE.passed when its file passed, and FILE.jsonl with what it
// proved on each screen, if it reached one. From the environment: PLAN, FILES and DEMO (the results of the jobs
// live-plan, live-file and live-demo), PLANNED (the files as JSON), FULL, EVENT and DRAFT.
// It fails unless every planned file passed; a run of only some files is accepted only for work in
// progress (a draft pull request or a manual run). On success OUT is every runner's record, in one file.
import fs from 'node:fs';
import path from 'node:path';
import { execFileSync } from 'node:child_process';

const [folder, out] = process.argv.slice(2);
const env = process.env;
const problems = [];
const fail = message => problems.push(message);

if (env.PLAN !== 'success') fail(`planning the live files ended in ${env.PLAN}`);
const planned = env.PLAN === 'success' ? JSON.parse(env.PLANNED) : [];
const all = JSON.parse(execFileSync('node', ['tools/live-plan.mjs', '--all'], { encoding: 'utf8' }));
const full = JSON.stringify(planned) === JSON.stringify(all);
if (String(full) !== env.FULL) fail(`the plan says full=${env.FULL}, but it names ${planned.length} of ${all.length} files`);
const partialAllowed = (env.EVENT === 'pull_request' && env.DRAFT === 'true') || env.EVENT === 'workflow_dispatch';
if (!full && !partialAllowed) fail(`only ${planned.length} of ${all.length} live files were planned; before a merge and on main every file runs`);

if (planned.length > 0 && env.FILES !== 'success') fail(`the live files ended in ${env.FILES}`);
if (planned.length === 0 && env.FILES !== 'skipped') fail(`no live file was planned, yet their job ended in ${env.FILES}`);
if (full && env.DEMO !== 'success') fail(`the demo build ended in ${env.DEMO}`);
if (!full && !['success', 'skipped'].includes(env.DEMO)) fail(`the demo build ended in ${env.DEMO}`);

const lines = [];
for (const file of planned) {
  if (!fs.existsSync(path.join(folder ?? '', `${file}.passed`))) { fail(`${file}: no word that it passed`); continue; }
  // A file that reaches no screen through the live helpers (screen_finish_test.dart draws screens
  // itself) records nothing. What a file proved before and stops proving is caught by
  // tools/verify-live-screens.mjs on the joined record, as with one runner.
  const record = path.join(folder, `${file}.jsonl`);
  const text = fs.existsSync(record) ? fs.readFileSync(record, 'utf8').trim() : '';
  if (!text) { console.log(`· ${file}: recorded no screen`); continue; }
  for (const line of text.split('\n')) {
    if (JSON.parse(line).file !== file) fail(`${file}: its record names another file`);
    lines.push(line);
  }
}

console.log(`live: ${planned.length} of ${all.length} files${full ? ' (every file)' : ' (work in progress)'}`);
if (problems.length) {
  for (const p of problems) console.error(`✗ ${p}`);
  process.exit(1);
}
fs.mkdirSync(path.dirname(out), { recursive: true });
fs.writeFileSync(out, lines.length ? lines.join('\n') + '\n' : '');
for (const file of planned) console.log(`✓ ${file}`);
