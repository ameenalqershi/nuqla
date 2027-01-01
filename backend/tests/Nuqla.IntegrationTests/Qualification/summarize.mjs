// The permanent gate: every operation is observed and nothing stays undecided. An operation that cannot be
// observed any more, or a pair that settles nothing, fails here instead of becoming a silent gap.
// Reports actual operation results, without treating a test-fixture denial as proof of business validation.
import fs from 'node:fs';
const [mode, source, output] = process.argv.slice(2);
if (!['matrix','wire','paired'].includes(mode) || !source || !output) throw new Error('usage: node summarize.mjs matrix|wire|paired input.jsonl output.json');
const spec = JSON.parse(fs.readFileSync('docs/contracts/openapi.v1.json', 'utf8'));
const ops = Object.values(spec.paths).flatMap(methods => Object.values(methods)).map(x=>({id:x.operationId,area:x['x-work-item']}));
const rows=fs.readFileSync(source,'utf8').split('\n').filter(Boolean).map(x=>JSON.parse(x));
if (!rows.length) throw new Error('empty execution evidence');
let result, fail;
if (mode==='matrix') {
  const counts = {};
  for (const r of rows) counts[r.Outcome]=(counts[r.Outcome]??0)+1;
  const groups=ops.map(o=>({operation:o.id,area:o.area, probes:rows.filter(r=>r.Operation===o.id)}));
  const empty=groups.filter(o=>o.probes.length===0).map(o=>o.operation);
  result={mode,operations:ops.length,observedOperations:ops.length-empty.length,counts,empty,operationsDetail:groups};
  fail=Boolean(counts.failed||counts.inconclusive||counts.gap||empty.length);
} else if (mode==='paired') {
  const counts={};
  for(const r of rows)counts[r.Outcome]=(counts[r.Outcome]??0)+1;
  const groups=ops.map(o=>({operation:o.id,area:o.area,probes:rows.filter(r=>r.Operation===o.id)}));
  const withControl=groups.filter(o=>o.probes.some(r=>r.OriginalStatus>=200&&r.OriginalStatus<300));
  // One verdict per operation and probe: any failure decides it, then any attributed refusal; a pair whose
  // mutation was only ever refused the same way as its original stays "not-reached", never counted as passed.
  const bad=new Set(['failed','accepted-control-not-successful','server-error-control-not-successful']);
  const pairs=new Map();
  for(const r of rows){const k=r.Operation+' '+r.Probe;(pairs.get(k)??pairs.set(k,[]).get(k)).push(r);}
  const resolved=[...pairs].map(([k,rs])=>{const [operation,probe]=k.split(' ');
    const verdict=rs.some(r=>bad.has(r.Outcome))?'failed':rs.some(r=>r.Outcome==='passed')?'passed':
      rs.every(r=>r.Outcome==='not-reached')?'not-reached':'inconclusive';
    return {operation,probe,verdict,basis:[...new Set(rs.map(r=>r.Basis??''))].filter(Boolean)};});
  const byVerdict={};for(const p of resolved)byVerdict[p.verdict]=(byVerdict[p.verdict]??0)+1;
  result={mode,operations:ops.length,observedOperations:groups.filter(o=>o.probes.length).length,
    operationsWithSuccessfulControl:withControl.length,counts,pairs:resolved.length,pairVerdicts:byVerdict,
    unresolvedPairs:resolved.filter(p=>p.verdict!=='passed'),
    unobservedOperations:groups.filter(o=>!o.probes.length).map(o=>o.operation),operationsDetail:groups};
  fail=result.unresolvedPairs.length>0||result.unobservedOperations.length>0;
} else {
  const groups=ops.map(o=>{
    const records=rows.filter(r=>r.operation===o.id);
    const anomalies=new Map();
    for(const r of records)for(const err of r.errors){
      const signature=(r.fixtureAuthDenial?'fixture-auth ':'')+r.status+' '+err;
      anomalies.set(signature,(anomalies.get(signature)??0)+1);
    }
    return {operation:o.id,area:o.area,observations:records.length,successes:records.filter(r=>r.success).length,
      nonconformingSuccesses:records.filter(r=>r.success&&r.errors.length).length,
      nonconformingClientErrors:records.filter(r=>r.status>=400&&r.status<500&&!r.fixtureAuthDenial&&r.errors.length).length,
      // A refusal by the stand-in for sign-in proves nothing, so the same one from a real session must be right too.
      unprovenDenials:[...new Set(records.filter(r=>r.fixtureAuthDenial).map(r=>r.status))].filter(s=>
        !records.some(r=>!r.fixtureAuthDenial&&r.status===s&&!r.errors.length)),
      fixtureAuthAnomalies:records.filter(r=>r.fixtureAuthDenial&&r.errors.length).length,
      anomalies:Object.fromEntries(anomalies)};
  });
  const missing=groups.filter(o=>o.successes===0).map(o=>o.operation);
  const bad=groups.filter(o=>o.nonconformingSuccesses||o.nonconformingClientErrors);
  const unproven=groups.filter(o=>o.unprovenDenials.length).map(o=>o.operation+' '+o.unprovenDenials.join(','));
  result={mode,totalObservations:rows.length,operations:ops.length,operationsWithSuccess:ops.length-missing.length,missing,
    nonconformingSuccessResponses:rows.filter(r=>r.success&&r.errors.length).length,
    nonconformingClientErrorResponses:rows.filter(r=>r.status>=400&&r.status<500&&!r.fixtureAuthDenial&&r.errors.length).length,
    fixtureAuthAnomalies:rows.filter(r=>r.fixtureAuthDenial&&r.errors.length).length,
    unprovenDenials:unproven,operationsWithAnomalies:bad.length,operationsDetail:groups};
  fail=Boolean(bad.length||missing.length||unproven.length);
}
fs.writeFileSync(output,JSON.stringify(result,null,2)+'\n');
const {operationsDetail,...summary}=result;
console.log(JSON.stringify(summary,null,2));
if (mode==='matrix') for(const r of rows.filter(x=>x.Outcome==='failed')) console.log(r.Operation,r.Probe,r.Actor,r.Status,r.Detail);
else if(mode==='paired')for(const p of result.unresolvedPairs)console.log(p.verdict,p.operation,p.probe,p.basis.join('; '));
else for(const o of result.operationsDetail.filter(x=>Object.keys(x.anomalies).length)) console.log(o.operation,JSON.stringify(o.anomalies));
if (fail) process.exitCode=1;
