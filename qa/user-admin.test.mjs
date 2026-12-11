import { test } from 'node:test';
import assert from 'node:assert/strict';
import { handleUserAdmin } from '../supabase/functions/_shared/user-admin.mjs';
const business='e0667021-d0a5-483a-b4a5-385c26f0b527';
const env={SUPABASE_URL:'https://example.invalid',SUPABASE_SERVICE_ROLE_KEY:'server-only'};
const req=(body,auth='Bearer test-user')=>new Request('https://example.invalid/function',{method:'POST',headers:{authorization:auth},body:JSON.stringify({business,...body})});
function server(role='admin', fail=false) {
 const calls=[];
 return {calls,fetch:async(url,options)=>{
  const path=new URL(url).pathname; calls.push({path,...options});
  if(path==='/auth/v1/user')return Response.json({id:'actor'});
  if(path.endsWith('tali_current_access'))return Response.json({role});
  if(path==='/rest/v1/app_memberships')return Response.json([]);
  if(path==='/auth/v1/admin/users')return Response.json({id:'created'});
  if(path.endsWith('tali_manage_access'))return Response.json({}, {status:fail?409:200});
  if(path.endsWith('/created'))return Response.json({});
  throw Error('Unexpected request');
 }};
}
test('anonymous callers never reach privileged APIs',async()=>{
 const s=server(); assert.equal((await handleUserAdmin(req({action:'list'},''),env,s.fetch)).status,401); assert.equal(s.calls.length,0);
});
for(const role of ['operator','viewer',null])test(`${role} cannot administer users`,async()=>{
 const s=server(role); assert.equal((await handleUserAdmin(req({action:'list'}),env,s.fetch)).status,403);assert.equal(s.calls.length,2);
});
test('admin creates Auth identity then grants membership without returning secrets',async()=>{
 const s=server();const response=await handleUserAdmin(req({action:'create',name:'Test',email:'test@example.invalid',password:'synthetic-password-strong',role:'operator',active:true}),env,s.fetch);
 assert.equal(response.status,200);assert.deepEqual(await response.json(),{id:'created'});
 assert.equal(s.calls.at(-1).path,'/rest/v1/rpc/tali_manage_access');assert.equal(JSON.parse(s.calls.at(-1).body).actor,'actor');
});
test('membership rejection compensates only the newly created Auth identity',async()=>{
 const s=server('admin',true);assert.equal((await handleUserAdmin(req({action:'create',name:'Test',email:'test@example.invalid',password:'synthetic-password-strong',role:'operator',active:true}),env,s.fetch)).status,409);
 assert.equal(s.calls.at(-1).method,'DELETE');assert.equal(s.calls.at(-1).path,'/auth/v1/admin/users/created');
});
test('invalid role and weak password never create Auth identities',async()=>{
 for(const patch of [{role:'owner'},{password:'short'}]){const s=server();const result=await handleUserAdmin(req({action:'create',name:'Test',email:'test@example.invalid',password:'synthetic-password-strong',role:'operator',active:true,...patch}),env,s.fetch);assert.equal(result.status,400);assert.ok(!s.calls.some(c=>c.path==='/auth/v1/admin/users'));}
});
test('cross-business target is rejected before changing access',async()=>{
 const s=server();const result=await handleUserAdmin(req({action:'update',target:'foreign',role:'admin',active:true}),env,s.fetch);assert.equal(result.status,404);assert.ok(!s.calls.some(c=>c.path.endsWith('tali_manage_access')));
});
