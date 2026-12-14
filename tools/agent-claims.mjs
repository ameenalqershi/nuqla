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
  if(!['list','claim','extend','release','release-paths','handoff','recover'].includes(cmd)) throw new Error('Usage: node tools/agent-claims.mjs list | claim ISSUE AGENT PATH... | extend ISSUE AGENT PATH... | release ISSUE AGENT | release-paths ISSUE AGENT PATH... | handoff ISSUE AGENT TARGET_ISSUE TARGET_AGENT PATH...');
  git(['rev-parse','--git-dir']);
  const {head,claims}=read();
  if(cmd==='list') { console.log(JSON.stringify({head,claims},null,2)); }
  else {
    const issue=Number(rawIssue);
    if(!/^[1-9]\d*$/.test(rawIssue??'')||!Number.isSafeInteger(issue)||!agent||!/^[a-zA-Z0-9_-]{8,80}$/.test(agent)) throw new Error('Provide issue number and stable unique agent ID (8–80 letters/digits/_/-).');
    const own=claims.find(c=>c.issue===issue);
    if(cmd==='recover') {
      const [previousAgent,expectedHead,evidence,...extra]=rawPaths;
      if(extra.length || !own || own.agent!==previousAgent || agent===previousAgent)
        throw new Error('Recovery requires the exact previous claimant and a new identity.');
      if(expectedHead!==head) throw new Error('Recovery registry head changed; audit again.');
      if(!/^https:\/\/github\.com\/ameenalqershi\/nuqla\/issues\/\d+#issuecomment-\d+$/.test(evidence??''))
        throw new Error('Recovery requires a recorded owner authorization and preservation audit URL.');
      const recovered={...own,agent,recoveredFrom:previousAgent,recoveryEvidence:evidence};
      publish(head,claims.map(c=>c.issue===issue?recovered:c),
        'Owner-mediated recovery #'+issue+' from '+previousAgent+' to '+agent+' '+evidence);
    } else if(cmd==='release') {
      if(rawPaths.length||!own||own.agent!==agent) throw new Error('Only the recorded claimant may release its issue.');
      publish(head,claims.filter(c=>c.issue!==issue),'Release issue #'+issue+' by '+agent);
    } else if(cmd==='release-paths'||cmd==='handoff') {
      if(!own||own.agent!==agent) throw new Error('Only the recorded claimant may relinquish its paths.');
      let recipient;
      let selected=rawPaths;
      if(cmd==='handoff') {
        const [targetId,targetAgent,...paths]=rawPaths;
        const targetIssue=Number(targetId);
        if(!/^[1-9]\d*$/.test(targetId??'')||!Number.isSafeInteger(targetIssue)||targetIssue===issue)
          throw new Error('Handoff requires a different, existing target issue.');
        recipient=claims.find(c=>c.issue===targetIssue);
        if(!recipient||recipient.agent!==targetAgent) throw new Error('Target claimant does not match the registry.');
        selected=paths;
      }
      const paths=[...new Set(selected.map(validPath))];
      if(!paths.length||paths.some(p=>!own.paths.includes(p)))
        throw new Error('Relinquish only exact paths in your recorded reservation.');
      const remaining=own.paths.filter(p=>!paths.includes(p));
      if(!remaining.length) throw new Error('Retain at least one path; use release for the entire issue.');
      // Do not partially release a child while retaining a covering directory, or
      // transfer a parent while retaining a child. Explicitly narrow scope first.
      if(paths.some(p=>remaining.some(q=>overlap(p,q))))
        throw new Error('Selected paths overlap retained scope; resolve covering paths first.');
      const next=claims.map(c=>c.issue===issue?{...c,paths:remaining}:
        recipient&&c.issue===recipient.issue?{...c,paths:[...new Set([...c.paths,...paths])].sort()}:c);
      publish(head,next,cmd+' from #'+issue+' by '+agent+(recipient?' to #'+recipient.issue+' by '+recipient.agent:''));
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
