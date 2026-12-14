import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import {spawn,spawnSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';

const script=fileURLToPath(new URL('./agent-claims.mjs',import.meta.url));
function git(cwd,...args) {
  const r=spawnSync('git',args,{cwd,encoding:'utf8'});
  assert.equal(r.status,0,r.stderr);
  return r.stdout.trim();
}
function call(cwd,...args) {
  return spawnSync(process.execPath,[script,...args],{cwd,encoding:'utf8'});
}
function asyncCall(cwd,...args) {
  return new Promise((resolve,reject)=>{
    const child=spawn(process.execPath,[script,...args],{cwd});
    let stderr='',stdout='';
    child.stderr.on('data',d=>stderr+=d); child.stdout.on('data',d=>stdout+=d);
    child.on('error',reject); child.on('close',status=>resolve({status,stderr,stdout}));
  });
}
function success(r) {assert.equal(r.status,0,r.stderr);return JSON.parse(r.stdout);}
function fail(r,pattern) {assert.notEqual(r.status,0);assert.match(r.stderr,pattern);}
test('independent agents use one atomic registry, with conflict and release enforcement',async()=>{
  const tmp=fs.mkdtempSync(path.join(os.tmpdir(),'nuqla-claims-'));
  try {
    const remote=path.join(tmp,'remote.git');
    git(tmp,'init','--bare',remote);
    const a=path.join(tmp,'a'),b=path.join(tmp,'b');
    for(const p of [a,b]) {
      git(tmp,'clone',remote,p);
      git(p,'config','user.name','Local coordination test');
      git(p,'config','user.email','local-test@example.invalid');
    }
    assert.deepEqual(success(call(a,'list')).claims,[]);
    // Race on the same issue and overlapping path from separate clones.
    const results=await Promise.all([
      asyncCall(a,'claim','11','agent-one','backend/pricing'),
      asyncCall(b,'claim','11','agent-two','backend/pricing')
    ]);
    assert.equal(results.filter(r=>r.status===0).length,1);
    assert.equal(results.filter(r=>r.status!==0).length,1);
    const first=success(call(b,'list')).claims[0];
    assert.equal(first.issue,11);
    fail(call(b,'claim','12','agent-three','backend/pricing/Rules.cs'),/Path conflict/);
    fail(call(b,'claim','12','agent-three','backend'),/Path conflict/);
    fail(call(b,'claim','12','agent-three','../other'),/repository-relative/);
    success(call(b,'claim','12','agent-three','backend/trips'));
    fail(call(b,'extend','12','agent-three','backend/pricing'),/Path conflict/);
    fail(call(b,'release','11','agent-three'),/recorded claimant/);
    success(call(a,'extend','11',first.agent,'tests/pricing'));
    success(call(a,'release','11',first.agent));
    success(call(b,'claim','13','agent-four','backend/pricing'));
    assert.deepEqual(success(call(a,'list')).claims.map(c=>c.issue),[12,13]);
    success(call(b,'release','12','agent-three'));
    success(call(b,'release','13','agent-four'));
    assert.deepEqual(success(call(a,'list')).claims,[]);
    // All seven accepted mutations are auditable.
    const count=Number(git(remote,'rev-list','--count','refs/heads/coordination/claims'));
    assert.equal(count,7);
  } finally {fs.rmSync(tmp,{recursive:true,force:true});}
});

test('ten simultaneous claimants cannot reserve one task twice',async()=>{
  const tmp=fs.mkdtempSync(path.join(os.tmpdir(),'nuqla-ten-claims-'));
  try {
    const remote=path.join(tmp,'remote.git');
    git(tmp,'init','--bare',remote);
    const clones=Array.from({length:10},(_,i)=>path.join(tmp,'agent-'+i));
    for(const p of clones){
      git(tmp,'clone',remote,p);
      git(p,'config','user.name','Local coordination test');
      git(p,'config','user.email','local-test@example.invalid');
    }
    const results=await Promise.all(clones.map((p,i)=>asyncCall(p,'claim','13','agent-'+String(i).padStart(3,'0'),'backend/trips')));
    assert.equal(results.filter(r=>r.status===0).length,1);
    assert.equal(results.filter(r=>r.status!==0).length,9);
    const registered=success(call(clones[0],'list')).claims;
    assert.equal(registered.length,1);
    assert.equal(registered[0].issue,13);
    assert.equal(git(remote,'rev-list','--count','refs/heads/coordination/claims'),'1');
  } finally {fs.rmSync(tmp,{recursive:true,force:true});}
});

test('shared paths can be handed off atomically without relinquishing either issue',async()=>{
  const tmp=fs.mkdtempSync(path.join(os.tmpdir(),'nuqla-handoff-'));
  try {
    const remote=path.join(tmp,'remote.git');
    git(tmp,'init','--bare',remote);
    const a=path.join(tmp,'a'), b=path.join(tmp,'b');
    for(const p of [a,b]){
      git(tmp,'clone',remote,p);
      git(p,'config','user.name','Local coordination test');
      git(p,'config','user.email','local-test@example.invalid');
    }
    success(call(a,'claim','11','agent-one','backend/pricing','backend/migrations','backend/Program.cs'));
    success(call(b,'claim','10','agent-two','backend/geography'));
    fail(call(b,'handoff','11','agent-two','10','agent-two','backend/migrations'),/recorded claimant/);
    fail(call(a,'handoff','11','agent-one','10','agent-bad','backend/migrations'),/Target claimant/);
    fail(call(a,'release-paths','11','agent-one','backend/migrations/file.cs'),/exact paths/);
    fail(call(a,'release-paths','11','agent-one','backend/pricing','backend/migrations','backend/Program.cs'),/Retain at least one/);
    const result=success(call(a,'handoff','11','agent-one','10','agent-two','backend/migrations'));
    assert.deepEqual(result.claims.find(c=>c.issue===11).paths,['backend/Program.cs','backend/pricing']);
    assert.deepEqual(result.claims.find(c=>c.issue===10).paths,['backend/geography','backend/migrations']);
    fail(call(a,'extend','11','agent-one','backend/migrations/file.cs'),/Path conflict/);
    success(call(a,'release-paths','11','agent-one','backend/Program.cs'));
    success(call(b,'extend','10','agent-two','backend/Program.cs'));
    assert.deepEqual(success(call(a,'list')).claims.find(c=>c.issue===11).paths,['backend/pricing']);
    success(call(b,'extend','10','agent-two','backend/migrations/child'));
    fail(call(b,'release-paths','10','agent-two','backend/migrations'),/overlap retained/);
  } finally {fs.rmSync(tmp,{recursive:true,force:true});}
});

test('owner recovery preserves scope and rejects stale identity, head and missing evidence',()=>{
  const tmp=fs.mkdtempSync(path.join(os.tmpdir(),'nuqla-recovery-'));
  try {
    const remote=path.join(tmp,'remote.git'), clone=path.join(tmp,'clone');
    git(tmp,'init','--bare',remote); git(tmp,'clone',remote,clone);
    git(clone,'config','user.name','Recovery test');
    git(clone,'config','user.email','test@example.invalid');
    const first=success(call(clone,'claim','5','previous-agent','backend/auth'));
    const evidence='https://github.com/ameenalqershi/nuqla/issues/1#issuecomment-123';
    fail(call(clone,'recover','5','successor-agent','wrong-agent',first.commit,evidence),/previous claimant/);
    fail(call(clone,'recover','5','successor-agent','previous-agent','bad-head',evidence),/head changed/);
    fail(call(clone,'recover','5','successor-agent','previous-agent',first.commit),/audit URL/);
    const result=success(call(clone,'recover','5','successor-agent','previous-agent',first.commit,evidence));
    assert.deepEqual(result.claims[0].paths,['backend/auth']);
    assert.equal(result.claims[0].agent,'successor-agent');
    assert.equal(result.claims[0].recoveredFrom,'previous-agent');
    assert.equal(result.claims[0].recoveryEvidence,evidence);
    assert.equal(git(remote,'rev-parse',result.commit+'^'),first.commit);
    fail(call(clone,'release','5','previous-agent'),/recorded claimant/);
  } finally {fs.rmSync(tmp,{recursive:true,force:true});}
});
