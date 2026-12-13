import fs from 'node:fs';
const spec=JSON.parse(fs.readFileSync('docs/contracts/openapi.v1.json'));
const fixtures=JSON.parse(fs.readFileSync('docs/contracts/fixtures/wire.json'));
const full=new Map(fixtures.filter(x=>x.variant==='full').map(x=>[x.name,x.value]));
const name=s=>s.$ref.split('/').at(-1);
const reserved=new Set(['is','in','as','on','type','with','required','extension','class','operator','switch','default','final','var','const','return','new','assert','throw','catch','try','while','for','if','else','do','break','continue','this','super','null','true','false','enum','import','export','library','part','typedef','void','dynamic','static','abstract','interface','base','sealed','mixin','late','external','factory','implements','extends','get','set','covariant','deferred','async','await','yield','of','when']);
const safe=k=>k==='Idempotency-Key'?'idempotencyKey':k==='If-Match'?'ifMatch':reserved.has(k)?k+'Value':k;
function param(p){const s=p.schema;if(s.enum)return s.enum[0];if(p.name==='token')return 'a'.repeat(64);if(s.format==='uuid')return '12345678-1234-4234-8234-123456789abc';if(s.format==='date-time')return '2026-12-13T01:00:00.000Z';if(s.type==='integer'||s.type==='number')return s.minimum??1;if(s.type==='boolean')return true;return p.name==='Idempotency-Key'?'fixture-key-1234567890':p.name==='If-Match'?'"v1"':(p.in==='path'?'fixture-key':'fixture value');}
const lit=x=>JSON.stringify(x).replace(/\$/g,'\\$');
let code="// Generated transport conformance tests; not business integration.\nimport 'dart:convert';\nimport 'dart:io';\nimport 'package:http/http.dart' as http;\nimport 'package:http/testing.dart';\nimport 'package:nuqla_api_client/nuqla_api_client.dart';\nimport 'package:test/test.dart';\nvoid main() {\n final fixtures=jsonDecode(File('../../docs/contracts/fixtures/wire.json').readAsStringSync()) as List<dynamic>;\n Map<String,dynamic> full(String name) => (fixtures.firstWhere((x)=>x['name']==name&&x['variant']=='full')['value'] as Map<String,dynamic>);\n";
let count=0;
for(const [path,methods] of Object.entries(spec.paths))for(const [method,o] of Object.entries(methods)){
 const req=o.requestBody?.content?.['application/json']?.schema;
 const [status,response]=Object.entries(o.responses).find(([k])=>k.startsWith('2'));
 const res=response.content?.['application/json']?.schema;
 const ps=o.parameters||[], args=ps.map(p=>[p,param(p)]);
 const pth=path.replace(/\{(\w+)\}/g,(_,k)=>String(args.find(([p])=>p.in==='path'&&p.name===k)[1]));
 const query=Object.fromEntries(args.filter(([p])=>p.in==='query').map(([p,v])=>[p.name,String(v)]));
 const headers=Object.fromEntries(args.filter(([p])=>p.in==='header').map(([p,v])=>[p.name,v]));
 if(req&&!full.has(name(req)))throw Error(name(req));if(res&&!full.has(name(res)))throw Error(name(res));
 code+=" test("+lit(o.operationId+" HTTP contract")+", () async {\n";
 code+="  var called=0;\n  final transport=MockClient((r) async {\n   called++;\n";
 code+="   expect(r.method, "+lit(method.toUpperCase())+");\n   expect(r.url.path, "+lit(pth)+");\n   expect(r.url.queryParameters, "+lit(query)+");\n";
 code+="   expect(r.headers['Authorization'], "+(o.security.length?"'Bearer fixture-token'":"isNull")+");\n";
 for(const [k,v] of Object.entries(headers))code+="   expect(r.headers["+lit(k)+"], "+lit(v)+");\n";
 code+=req?"   expect(jsonDecode(r.body), full("+lit(name(req))+"));\n":"   expect(r.body, isEmpty);\n";
 code+="   return http.Response("+(res?"jsonEncode(full("+lit(name(res))+"))":"''")+", "+status+", headers: {'content-type':'application/json'});\n  });\n";
 code+="  final client=NuqlaClient(baseUri: Uri.parse('https://example.invalid'), transport: transport, accessToken: () async => 'fixture-token');\n";
 let call="client."+o.operationId+"("+[...(req?["body: "+name(req)+".fromJson(full("+lit(name(req))+"))"]:[]),...args.map(([p,v])=>safe(p.name)+": "+(p.schema.format==='date-time'?"DateTime.parse("+lit(v)+")":lit(v)))].join(', ')+")";
 code+=res?"  final result=await "+call+";\n  expect(result.toJson(),full("+lit(name(res))+"));\n":"  await "+call+";\n";
 code+="  expect(called,1);\n });\n";count++;
}
code+="}\n";fs.writeFileSync('packages/nuqla_api_client/test/operation_transport_test.dart',code);console.log('Generated transport tests:',count);