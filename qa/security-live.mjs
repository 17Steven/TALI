// Explicit sandbox-only integration. Never accepts a production host as input.
import fs from 'node:fs/promises';
import crypto from 'node:crypto';
const read=async path=>JSON.parse((await fs.readFile(path,'utf8')).replace(/^\uFEFF/,''));
const cfg=await read('artifacts/supabase-test-20261209/environment.json');
if(cfg.ProjectUrl!=='https://ovxmbocmwcogwodttgwk.supabase.co'||cfg.BusinessId!=='e0667021-d0a5-483a-b4a5-385c26f0b527')throw Error('Sandbox required');
const loc=await read('artifacts/supabase-test-20261209/private-location.json');
const secret=await read(loc.CredentialsPath);
let checks=0;
function check(value,name){if(!value)throw Error('FAIL: '+name);checks++;console.log('PASS: '+name);}
async function call(path,token,body,method='POST'){
 const response=await fetch(cfg.ProjectUrl+path,{method,redirect:'error',signal:AbortSignal.timeout(45000),headers:{apikey:cfg.PublishableKey,...(token?{authorization:'Bearer '+token}:{}),'Content-Type':'application/json'},...(body===undefined?{}:{body:JSON.stringify(body)})});
 const text=await response.text();let data;try{data=JSON.parse(text);}catch{data=null;}return {status:response.status,ok:response.ok,data};
}
async function login(email,password){const r=await call('/auth/v1/token?grant_type=password',null,{email,password});check(r.ok,'test identity signs in');return r.data.access_token;}
const admin=await login(secret.AuthorizedUserEmail,secret.AuthPassword);
const manage=(token,body)=>call('/functions/v1/user-admin',token,{business:cfg.BusinessId,...body});
check((await call('/rest/v1/rpc/tali_current_access',admin,{business:cfg.BusinessId})).data?.role==='admin','bootstrap admin is linked to Auth UUID');
check((await manage(null,{action:'list'})).status===401,'anonymous admin request denied');
const run=crypto.randomUUID().slice(0,8);
const created=[];
for(const role of ['operator','viewer']){
 const email=`${role}.${run}@tali-test.invalid`,password=crypto.randomBytes(24).toString('hex');
 const body={action:'create',name:`PRUEBA ${role} ${run}`,email,password,role,active:true};
 const result=await manage(admin,body);check(result.ok,`admin creates real ${role} from application endpoint (HTTP ${result.status})`);
 const replay=await manage(admin,body);check(replay.ok&&replay.data.id===result.data.id,'repeated create returns same Auth identity');
 const token=await login(email,password);
 check((await call('/rest/v1/rpc/tali_current_access',token,{business:cfg.BusinessId})).data?.role===role,'server returns assigned authoritative role');
 check((await manage(token,{action:'list'})).status===403,`${role} cannot administer users`);
 const write=await call('/rest/v1/clientes',token,{id:crypto.randomUUID(),negocio_id:cfg.BusinessId,nombre:`PRUEBA SECURITY ${run}`});
 check(role==='operator'?write.ok:write.status===403,`${role} write permission enforced by PostgreSQL`);
 const readRows=await call('/rest/v1/clientes?select=id',token,undefined,'GET');check(readRows.ok&&readRows.data.length>0,`${role} can read authorized business data`);
 const escalate=await call('/rest/v1/app_memberships',token,{negocio_id:cfg.BusinessId,auth_user_id:result.data.id,nombre:'Escalation',email,role:'admin'});
 check(escalate.status===403,`${role} cannot elevate role through REST`);
 created.push({id:result.data.id,email,password,role,token});
}
const viewer=created.find(x=>x.role==='viewer');
check((await manage(admin,{action:'update',target:viewer.id,role:'viewer',active:false})).ok,'admin disables test access');
check((await call('/rest/v1/rpc/tali_current_access',viewer.token,{business:cfg.BusinessId})).data?.role===null,'existing JWT loses membership immediately after disabling');
const hidden=await call('/rest/v1/clientes?select=id',viewer.token,undefined,'GET');check(hidden.ok&&hidden.data.length===0,'disabled member cannot read cloud records with an unexpired JWT');
const team=await manage(admin,{action:'list'});check(team.ok,'admin can refresh real team list');
const self=team.data.find(x=>x.email===secret.AuthorizedUserEmail);
check((await manage(admin,{action:'update',target:self.auth_user_id,role:'operator',active:true})).status===409,'administrator cannot remove own privileged access');
check((await manage(admin,{action:'update',target:viewer.id,role:'viewer',active:true})).ok,'admin reactivates test account');
await fs.writeFile(loc.CredentialsPath.replace('credentials.json','security-test-users.json'),JSON.stringify(created.map(({token,...rest})=>rest),null,2));
await fs.writeFile('artifacts/security-live-result.json',JSON.stringify({checks,project:cfg.ProjectUrl,productionModified:false},null,2));
console.log(`PASS: ${checks} real security checks; secrets retained only outside repository.`);
