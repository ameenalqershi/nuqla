import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import {spawnSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const baselinePath = 'docs/design/original-screen-baseline.json';
const baseline = JSON.parse(fs.readFileSync(path.join(root, baselinePath), 'utf8'));
const guard = path.join(root, 'tools/verify-original-design.mjs');
const rider = 'apps/rider/lib/features/design/generated/screen_11.dart';
const entry = 'apps/rider/lib/main.dart';

function fixture(fn) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'nuqla-design-guard-'));
  try {
    for (const file of [baselinePath, ...Object.keys(baseline.screens),
      ...['rider','captain','control'].map(role => 'apps/'+role+'/lib/main.dart')]) {
      const target = path.join(dir, file);
      fs.mkdirSync(path.dirname(target), {recursive:true});
      fs.copyFileSync(path.join(root,file),target);
    }
    fn(dir);
    return spawnSync(process.execPath,[guard],{cwd:dir,encoding:'utf8'});
  } finally {fs.rmSync(dir,{recursive:true,force:true});}
}
function mutate(dir,file,fn) {
  const target=path.join(dir,file);
  const old=fs.readFileSync(target,'utf8');
  const next=fn(old);
  assert.notEqual(old,next,'mutation must actually change source');
  fs.writeFileSync(target,next);
}
function rejects(fn,message) {
  const result=fixture(fn);
  assert.notEqual(result.status,0,result.stdout);
  assert.match(result.stderr,message);
}
test('approved 188-screen inventory and normal entry pass',()=>{
  const r=fixture(()=>{});
  assert.equal(r.status,0,r.stderr);
});
test('geometry changes are rejected',()=>rejects(dir=>
  mutate(dir,rider,s=>s.replace(/width: 314,/, 'width: 315,')),/differs from approved design/));
test('removed screen is rejected',()=>rejects(dir=>
  fs.unlinkSync(path.join(dir,rider)),/Original screen inventory changed/));
test('additional screen is rejected',()=>rejects(dir=>
  fs.copyFileSync(path.join(dir,rider),path.join(dir,'apps/rider/lib/features/design/generated/screen_99.dart')),/Original screen inventory changed/));
test('alternative page is rejected',()=>rejects(dir=>{
  const target=path.join(dir,baseline.forbiddenReplacementPages[0]);
  fs.mkdirSync(path.dirname(target),{recursive:true});fs.writeFileSync(target,'// substitute');
},/Replacement page is forbidden/));
test('preview-only original registry cannot qualify production runtime',()=>rejects(dir=>
  mutate(dir,entry,s=>s.replace(/NuqlaRuntimeApp\s*\((?=role: 'rider', screens: nuqlaScreens, start: 1, home: 2\b)/,'SubstitutePage(')),/production runtime must use original screens/));
test('wrong runtime role is rejected',()=>rejects(dir=>
  mutate(dir,entry,s=>s.replace("NuqlaRuntimeApp(role: 'rider'","NuqlaRuntimeApp(role: 'captain'")),/runtime role mismatch/));
