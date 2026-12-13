#!/usr/bin/env node
// A single remote compare-and-swap registry serializes task and path claims.
// No worktree checkout, production files, or existing branches are modified.
import {spawnSync} from 'node:child_process';

const ref = 'refs/heads/coordination/claims';
const remote = 'origin';
function git(args, input, allowed = [0]) {
  const result = spawnSync('git', args, {input, encoding:'utf8', maxBuffer:4*1024*1024});
  if (result.error) throw result.error;
  if (!allowed.includes(result.status)) throw new Error(result.stderr.trim() || 'Git failed: '+args[0]);
  return result;
}
function validPath(s) {
  if (!s || s.includes('\\') || s.startsWith('/') || s.includes('\0') ||
      s.split('/').some(p=>!p || p==='.' || p==='..') ||
      /[*?\[\]\r\n]/.test(s)) throw new Error('Use repository-relative literal file/directory paths, not globs: '+s);
  return s;
}
function overlap(a,b) {return a===b || a.startsWith(b+'/') || b.startsWith(a+'/');}
function read() {
  const ls=git(['ls-remote','--exit-code','--refs',remote,ref],undefined,[0,2]);
  if(ls.status===2) return {head:'',claims:[]};
  const head=ls.stdout.trim().split('\t')[0];
  git(['fetch','--no-tags',remote,ref]);
  const fetched=git(['rev-parse','FETCH_HEAD']).stdout.trim();
  if(fetched!==head) throw new Error('Registry changed while reading; rerun.');
  const data=JSON.parse(git(['show',head+':claims.json']).stdout);
  if(data.version!==1 || !Array.isArray(data.claims)) throw new Error('Invalid registry schema.');
  for(const c of data.claims) {
    if(!Number.isSafeInteger(c.issue)||c.issue<1||typeof c.agent!=='string'||!Array.isArray(c.paths)||!c.paths.length) throw new Error('Invalid registry claim.');
    c.paths.forEach(validPath);
  }
  return {head,claims:data.claims};
}
function publish(head,claims,message) {
  claims.sort((a,b)=>a.issue-b.issue);
  const json=JSON.stringify({version:1,claims},null,2)+'\n';
  const blob=git(['hash-object','-w','--stdin'],json).stdout.trim();
  const tree=git(['mktree'],'100644 blob '+blob+'\tclaims.json\n').stdout.trim();
  const commit=git(['commit-tree',tree,...(head?['-p',head]:[]),'-m',message]).stdout.trim();
  // Exact expected remote head (empty = ref must not exist).
  // The candidate always descends from the observed head. Never rewrite claims history.
  git(['push','--force-with-lease='+ref+':'+head,remote,commit+':'+ref]);
  console.log(JSON.stringify({commit,claims},null,2));
}
try {
  const [cmd,rawIssue,agent,...rawPaths]=process.argv.slice(2);
  if(!['list','claim','extend','release'].includes(cmd)) throw new Error('Usage: node tools/agent-claims.mjs list | claim ISSUE AGENT PATH... | extend ISSUE AGENT PATH... | release ISSUE AGENT');
  git(['rev-parse','--git-dir']);
  const {head,claims}=read();
  if(cmd==='list') { console.log(JSON.stringify({head,claims},null,2)); }
  else {
    const issue=Number(rawIssue);
    if(!/^[1-9]\d*$/.test(rawIssue??'')||!Number.isSafeInteger(issue)||!agent||!/^[a-zA-Z0-9_-]{8,80}$/.test(agent)) throw new Error('Provide issue number and stable unique agent ID (8–80 letters/digits/_/-).');
    const own=claims.find(c=>c.issue===issue);
    if(cmd==='release') {
      if(rawPaths.length||!own||own.agent!==agent) throw new Error('Only the recorded claimant may release its issue.');
      publish(head,claims.filter(c=>c.issue!==issue),'Release issue #'+issue+' by '+agent);
    } else {
      const paths=[...new Set(rawPaths.map(validPath))];
      if(!paths.length) throw new Error('At least one file/directory required.');
      if(cmd==='claim'&&own) throw new Error('Issue already claimed: #'+issue+' by '+own.agent);
      if(cmd==='extend'&&(!own||own.agent!==agent)) throw new Error('Only the recorded claimant may extend its scope.');
      for(const c of claims.filter(c=>c.issue!==issue)) for(const a of paths) for(const b of c.paths)
        if(overlap(a,b)) throw new Error('Path conflict: '+a+' overlaps '+b+' (issue #'+c.issue+', '+c.agent+')');
      const claim={issue,agent,paths:[...new Set([...(own?.paths??[]),...paths])].sort(),claimedAt:own?.claimedAt??new Date().toISOString()};
      publish(head,[...claims.filter(c=>c.issue!==issue),claim],cmd+' issue #'+issue+' by '+agent);
    }
  }
} catch(e) {console.error('CLAIM REJECTED: '+e.message); process.exitCode=1;}
