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
  fail=Boolean(counts.failed||empty.length);
} else if (mode==='paired') {
  const counts={};
  for(const r of rows)counts[r.Outcome]=(counts[r.Outcome]??0)+1;
  const groups=ops.map(o=>({operation:o.id,area:o.area,probes:rows.filter(r=>r.Operation===o.id)}));
  const withControl=groups.filter(o=>o.probes.some(r=>r.OriginalStatus>=200&&r.OriginalStatus<300));
  result={mode,operations:ops.length,observedOperations:groups.filter(o=>o.probes.length).length,
    operationsWithSuccessfulControl:withControl.length,counts,operationsDetail:groups};
  fail=Boolean(counts.failed||counts['accepted-control-not-successful']||counts['server-error-control-not-successful']);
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
      fixtureAuthAnomalies:records.filter(r=>r.fixtureAuthDenial&&r.errors.length).length,
      anomalies:Object.fromEntries(anomalies)};
  });
  const missing=groups.filter(o=>o.successes===0).map(o=>o.operation);
  const bad=groups.filter(o=>o.nonconformingSuccesses||o.nonconformingClientErrors);
  result={mode,totalObservations:rows.length,operations:ops.length,operationsWithSuccess:ops.length-missing.length,missing,
    nonconformingSuccessResponses:rows.filter(r=>r.success&&r.errors.length).length,
    nonconformingClientErrorResponses:rows.filter(r=>r.status>=400&&r.status<500&&!r.fixtureAuthDenial&&r.errors.length).length,
    fixtureAuthAnomalies:rows.filter(r=>r.fixtureAuthDenial&&r.errors.length).length,
    operationsWithAnomalies:bad.length,operationsDetail:groups};
  fail=Boolean(bad.length||missing.length);
}
fs.writeFileSync(output,JSON.stringify(result,null,2)+'\n');
const {operationsDetail,...summary}=result;
console.log(JSON.stringify(summary,null,2));
if (mode==='matrix') for(const r of rows.filter(x=>x.Outcome==='failed')) console.log(r.Operation,r.Probe,r.Actor,r.Status,r.Detail);
else if(mode==='paired')for(const r of rows.filter(x=>x.Outcome!=='passed'&&x.Outcome!=='inconclusive'))console.log(r.Operation,r.Probe,r.MutantStatus,r.OriginalStatus,r.Outcome);
else for(const o of result.operationsDetail.filter(x=>Object.keys(x.anomalies).length)) console.log(o.operation,JSON.stringify(o.anomalies));
if (fail) process.exitCode=1;
