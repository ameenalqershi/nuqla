import fs from 'node:fs';
import assert from 'node:assert/strict';
const spec=JSON.parse(fs.readFileSync('docs/contracts/openapi.v1.json'));
const trace=JSON.parse(fs.readFileSync('docs/contracts/screen-traceability.json'));
const audit=JSON.parse(fs.readFileSync('docs/contracts/screen-field-action-audit.json'));
const ops=new Map(Object.entries(spec.paths).flatMap(([path,methods])=>Object.entries(methods).map(([method,op])=>[op.operationId,{path,method,...op}])));
const schemas=spec.components.schemas;
function references(node,seen=new Set()){
 if(!node||typeof node!=='object')return seen;
 if(node.$ref){const n=node.$ref.split('/').at(-1);assert(schemas[n],n);if(!seen.has(n)){seen.add(n);references(schemas[n],seen);}}
 else for(const child of Object.values(node))references(child,seen);
 return seen;
}
let count=0,actions=0,fields=0,links=0;
assert.equal(audit.screens.length,188);
for(const r of audit.screens){
 const role=r.screen.split('-')[0];
 const t=trace.find(t=>t.app.toLowerCase()+'-'+t.number===r.screen);
 assert(t&&t.figmaId===r.figmaId,r.screen);
 assert.deepEqual(r.screenOperationIds,t.screenOperationIds,r.screen+' stale binding');
 const registry=fs.readFileSync('apps/'+role+'/lib/navigation_registry.dart','utf8');
 const actual=[...registry.matchAll(/ScreenAction\(\s*"([^"]+)",\s*"([^"]+)",\s*Rect\.fromLTWH\([^)]*\),\s*(\d+|null)/g)].filter(m=>m[1].startsWith(r.screen+'-'));
 assert.deepEqual(r.actions.map(a=>a.id),actual.map(m=>m[1]),r.screen+' stale action inventory');
 assert.equal(new Set(r.actions.map(a=>a.id)).size,r.actions.length);
 for(const [i,a] of r.actions.entries()){
   actions++; assert.equal(a.label,actual[i][2]);assert.equal(a.target,actual[i][3]==='null'?null:role+'-'+actual[i][3].padStart(2,'0'));
   for(const opId of a.operations){assert(t.screenOperationIds.includes(opId),r.screen+' '+opId+' not bound');assert(ops.has(opId));}
   assert.notEqual(a.backendIntegration,'verified','No business endpoint has been verified');
 }
 for(const n of r.textNodes){
   count++;assert(/^[0-9a-f]{64}$/.test(n.textHash));
   assert.notEqual(n.status,'semantic-review-required',r.screen+' unreviewed');
   if(n.status!=='contract-field-mapped')continue;
   fields++;
   for(const f of n.fields){
     const [name,property]=f.split('.');
     const eligible=t.screenOperationIds.filter(id=>name.startsWith('@')?id===name.slice(1)&&ops.get(id).parameters.some(p=>p.name===property):schemas[name]?.properties[property]&&references(ops.get(id)).has(name));
     assert(eligible.length,r.screen+' unreachable '+f);links++;
   }
 }
}
assert.equal(count,2420);assert.equal(actions,592);
console.log('PASS screen audit:',count,'nodes,',actions,'registered actions,',fields,'mapped nodes,',links,'reachable field references.');
const supplemental=JSON.parse(fs.readFileSync('docs/contracts/visible-control-review.json'));
const keys=new Set();
for(const c of supplemental){
 const r=audit.screens.find(r=>r.screen===c.screen);assert(r,c.screen);
 const key=c.screen+':'+c.sourceIndex;assert(!keys.has(key),key);keys.add(key);
 assert(Number.isInteger(c.sourceIndex));const n=r.textNodes[c.sourceIndex];assert(n&&n.nodeId===c.nodeId&&n.textHash===c.textHash,key);
 assert(c.note.length>0,key);
 assert.equal(c.classification,c.operationIds.length?'contract-mapped':'device-local');
 for(const id of c.operationIds){assert(r.screenOperationIds.includes(id),key+' '+id);assert(ops.has(id));}
}
assert.equal(supplemental.length,28);
console.log('PASS supplemental controls:',supplemental.length);
