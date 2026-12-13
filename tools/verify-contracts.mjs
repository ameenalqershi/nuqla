import fs from 'node:fs';
import assert from 'node:assert/strict';
const spec=JSON.parse(fs.readFileSync('docs/contracts/openapi.v1.json')), trace=JSON.parse(fs.readFileSync('docs/contracts/screen-traceability.json')), tasks=JSON.parse(fs.readFileSync('docs/backlog.json'));
const operations=new Map(),schemas=spec.components.schemas,ids=new Set(tasks.map(x=>x.id));
for(const [route,methods] of Object.entries(spec.paths))for(const [method,op] of Object.entries(methods)){
 assert(route.startsWith('/api/v1/'));assert(!operations.has(op.operationId),'duplicate '+op.operationId);operations.set(op.operationId,op);
 assert(ids.has(op['x-work-item']));assert(op['x-roles'].length);assert(Object.keys(op.responses).some(x=>x.startsWith('2')));
 for(const m of route.matchAll(/\{(\w+)\}/g))assert(op.parameters.some(p=>p.name===m[1]&&p.in==='path'&&p.required));
}
function walk(x){if(!x||typeof x!=='object')return;if(x.$ref)assert(schemas[x.$ref.split('/').at(-1)],'missing '+x.$ref);for(const y of Object.values(x))walk(y);}
walk(spec);
assert.equal(trace.length,188);assert.equal(new Set(trace.map(x=>x.app+x.number)).size,188);
for(const [app,count] of Object.entries({Rider:60,Captain:53,Control:75}))assert.equal(trace.filter(x=>x.app===app).length,count);
for(const row of trace){assert(row.workItems.length);for(const t of row.workItems)assert(ids.has(t));for(const id of row.candidateOperationIds)assert(operations.has(id),id);assert(Array.isArray(row.screenOperationIds));for(const id of row.screenOperationIds){assert(operations.has(id));const op=operations.get(id);assert(op['x-roles'].includes(row.app.toLowerCase())||op['x-roles'].includes('anonymous'));}assert(row.screenBindingType===(row.screenOperationIds.length?'proposed-api':'local-ui-state'));}
console.log('PASS: '+operations.size+' operations, '+Object.keys(schemas).length+' schemas, '+trace.length+' screens, '+ids.size+' work items');

const rt=spec['x-realtime'];assert(rt && rt.implementationStatus==='planned');assert.equal(new Set(rt.events.map(e=>e.name)).size,rt.events.length);for(const e of rt.events){assert(schemas[e.schema]);for(const id of e.snapshotOperationIds){const op=operations.get(id);assert(op,id);for(const role of e.audience)assert(op['x-roles'].includes(role),e.name+' snapshot role '+role);}}
console.log('Realtime contract:',rt.events.length,'planned event types');
for(const method of rt.methods){assert(schemas[method.request]);if(method.response)assert(schemas[method.response]);}
for(const event of rt.controlEvents)assert(schemas[event.schema]);
for(const [id,o] of operations){
 if(id==='health')continue;
 for(const [status,res] of Object.entries(o.responses))if(Number(status)>=400){assert(res['x-error-codes']?.length,id+' missing error code '+status);assert.equal(res.content['application/problem+json'].schema.$ref,'#/components/schemas/Problem');}
}
console.log('PASS: typed errors and hub method/control-event schemas');
