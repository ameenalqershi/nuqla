import fs from 'node:fs';
const spec=JSON.parse(fs.readFileSync('docs/contracts/openapi.v1.json')), schemas=spec.components.schemas;
const fixture=(s,full,key='')=>{
 if(s.$ref)return fixture(schemas[s.$ref.split('/').at(-1)],full);
 if(s.type==='object')return Object.fromEntries(Object.entries(s.properties).filter(([k])=>full||s.required.includes(k)).map(([k,v])=>[k,fixture(v,full,k)]));
 if(s.type==='array')return [fixture(s.items,full,key)];
 if(s.enum)return s.enum[0];
 if(s.type==='boolean')return true;
 if(s.type==='integer'||s.type==='number')return s.minimum!==undefined?Math.max(s.minimum,Math.min(s.maximum??100,2)):s.format==='int64'?123456789:2;
 if(s.format==='uuid')return '12345678-1234-4234-8234-123456789abc';
 if(s.format==='date-time')return '2026-12-13T01:00:00.000Z';
 if(s.format==='uri')return 'https://example.invalid/fixture';
 if(key==='currency')return 'YER';
 if(['phone','newPhone','accountPhone','recipientPhone'].includes(key))return '+967700000000';
 if(['sha256','commandDigest'].includes(key))return 'a'.repeat(64);
 if(key==='code'&&s.pattern)return '123456';
 return 'اختبار NUQLA';
};
const cases=Object.entries(schemas).flatMap(([name,s])=>[false,true].map(full=>({name,variant:full?'full':'required',value:fixture(s,full)})));
fs.mkdirSync('docs/contracts/fixtures',{recursive:true});
fs.writeFileSync('docs/contracts/fixtures/wire.json',JSON.stringify(cases,null,2)+'\n');
console.log('Generated',cases.length,'shared wire cases');
const negative=[];
for(const [name,schema] of Object.entries(schemas)){
 const value=fixture(schema,false);
 for(const key of schema.required){const missing={...value};delete missing[key];negative.push({name,variant:'missing '+key,value:missing},{name,variant:'null '+key,value:{...value,[key]:null}});}
 negative.push({name,variant:'unknown member',value:{...value,unexpectedProperty:true}});
 for(const [key,property] of Object.entries(schema.properties)){
   const test=(variant,val)=>negative.push({name,variant:key+' '+variant,value:{...value,[key]:val}});
   test('wrong type',property.type==='boolean'?0:property.type==='string'?false:property.type==='array'?{}:property.$ref?false:'not-a-number');
   if(property.enum)test('enum','not-a-valid-enum');
   if(property.minimum!==undefined)test('below minimum',property.minimum-1);
   if(property.maximum!==undefined)test('above maximum',property.maximum+1);
   if(property.pattern)test('pattern','invalid');
   if(property.minLength!==undefined)test('minLength','x'.repeat(Math.max(0,property.minLength-1)));
   if(property.maxLength!==undefined)test('maxLength','x'.repeat(property.maxLength+1));
   if(property.format==='uuid')test('uuid','not-a-uuid');
   if(property.format==='date-time')test('date-time','2026-02-30T00:00:00Z');
   if(property.format==='int32')test('int32',2147483648);
 }
}
fs.writeFileSync('docs/contracts/fixtures/invalid-wire.json',JSON.stringify(negative,null,2)+'\n');
console.log('Generated',negative.length,'negative wire cases');
