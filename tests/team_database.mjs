// Run with Node and PGlite installed under dist/team-sql-test. Never uses the real project.
import {PGlite} from '../dist/team-sql-test/node_modules/@electric-sql/pglite/dist/index.js'
import {readFileSync} from 'node:fs'
import assert from 'node:assert/strict'
const db=new PGlite()
const [a,b,c]=[1,2,3].map(i=>'00000000-0000-4000-8000-00000000000'+i)
await db.exec(`create role anon; create role authenticated; create schema auth;
 create table auth.users(id uuid primary key,email text,email_confirmed_at timestamptz);
 insert into auth.users values ('${a}','ana@test.org',now()),('${b}','bia@test.org',now()),('${c}','caio@test.org',now());
 create table public.devices(id uuid primary key,user_id uuid references auth.users(id),name text,system text,seen_at timestamptz);
 insert into public.devices values ('${a}','${a}','A','Paaaaaaaaaaaaaaaa',now()),('${b}','${b}','B','Pbbbbbbbbbbbbbbbb',now()),('${c}','${c}','C','Pcccccccccccccccc',now());
 create function auth.uid() returns uuid language sql as $$ select current_setting('test.uid')::uuid $$;`)
const sql=readFileSync('skills/coding/assets/teams.sql','utf8')
await db.exec(sql)
await db.exec(sql)
const pcs=readFileSync('skills/coding/assets/computers.sql','utf8')
await db.exec(pcs)
await db.exec(pcs)
const files=readFileSync('skills/coding/assets/team-files.sql','utf8')
await db.exec(files)
await db.exec(files)
await db.exec("set role anon")
await assert.rejects(db.query("select public.alvis_files('{}')"),/permission denied/)
await assert.rejects(db.query("select public.alvis_computers('{}')"),/permission denied/)
await assert.rejects(db.query("select public.alvis_teams('{}')"),/permission denied/)
await db.exec("set role authenticated")
await assert.rejects(db.query("select * from alvis_private.notes"),/permission denied/)
let team
async function call(actor,op,data={},denied=false){
 await db.query("select set_config('test.uid',$1,false)",[actor])
 const result=(await db.query("select public.alvis_teams($1::jsonb) r",[JSON.stringify({actor,op,team,...data})])).rows[0].r
 assert.equal(!!result.error,denied,op+JSON.stringify(result))
 return result
}
team=(await call(a,'create',{name:'Estúdio'})).id
await call(a,'invite',{email:'BIA@test.org'})
assert.equal((await call(b,'list')).invites[0].id,team)
await call(b,'open',{},true)
await call(c,'accept',{},true)
await db.exec("reset role; update auth.users set email_confirmed_at=null where email='bia@test.org'; set role authenticated")
await call(b,'accept',{},true)
await db.exec("reset role; update auth.users set email_confirmed_at=now() where email='bia@test.org'; set role authenticated")
await call(b,'accept')
async function share(actor,op,data={}){
 await db.query("select set_config('test.uid',$1,false)",[actor])
 return (await db.query("select public.alvis_files($1::jsonb) r",[JSON.stringify({actor,op,team,...data})])).rows[0].r
}
{
const meta={name:"teste.txt",bytes:3,days:7,recipient:b}
assert.ok((await share(a,"begin",{...meta,recipient:c})).error)
const {id}=await share(a,"begin",meta)
assert.ok(id)
assert.ok((await share(a,"finish",{id})).error)
assert.ok((await share(b,"get",{id,n:0})).error)
assert.ok((await share(b,"put",{id,n:0,data:"YWJj"})).error)
assert.ok((await share(a,"put",{id,n:0,data:"YWJj"})).ok)
assert.ok((await share(a,"finish",{id})).ok)
assert.equal((await share(b,"news")).items.length,1)
assert.equal((await share(b,"get",{id,n:0})).data,"YWJj")
assert.ok((await share(c,"get",{id,n:0})).error)
assert.ok((await share(b,"revoke",{id})).error)
await share(b,"receipt",{id})
assert.equal((await share(a,"list")).items[0].downloads,1)
await share(a,"revoke",{id})
assert.ok((await share(b,"get",{id,n:0})).error)
assert.equal((await share(b,"list")).items.length,0)
await call(a,"invite",{email:"caio@test.org"})
await call(c,"accept")
assert.ok((await share(c,"get",{id,n:0})).error)
const exp=await share(a,"begin",meta)
await share(a,"put",{...exp,n:0,data:"YWJj"})
await share(a,"finish",exp)
assert.ok((await share(c,"get",{...exp,n:0})).error)
assert.equal((await share(c,"list")).items.length,0)
await db.exec("reset role;update alvis_private.deliveries set expires=now()-interval '1 hour' where revoked=false;set role authenticated")
assert.ok((await share(b,"get",{...exp,n:0})).error)
await call(c,"leave")
const pub=await share(b,"begin",{...meta,recipient:null,days:0,bytes:0})
assert.ok((await share(b,"finish",pub)).ok)
assert.equal((await share(a,"list")).items.length,3)
}
async function pc(actor,op,device=actor){
 await db.query("select set_config('test.uid',$1,false)",[actor])
 return (await db.query("select public.alvis_computers($1::jsonb) r",[JSON.stringify({actor,op,device,team})])).rows[0].r
}
assert.ok((await pc(c,'share')).error)
assert.ok((await pc(b,'share',a)).error)
await pc(a,'share')
assert.equal((await pc(b,'list')).peers.length,0)
await pc(b,'share')
const scope=(await pc(a,'list')).peers[0].scope
assert.equal((await pc(b,'list')).peers[0].scope,scope)
await pc(b,'hide')
assert.equal((await pc(a,'list')).peers.length,0)
await pc(b,'share')
assert.notEqual((await pc(a,'list')).peers[0].scope,scope)
await call(b,'invite',{email:'caio@test.org'},true)
await call(b,'begin',{},true)
const batch=(await call(a,'begin')).batch
await call(a,'upload',{batch,notes:[{path:'A/a.md',title:'A',text:'original'}]})
assert.equal((await call(b,'open')).notes.length,0)
await call(a,'publish',{batch,count:2},true)
await call(a,'publish',{batch,count:1})
await call(a,'begin',{},true)
await call(a,'abort',{batch},true)
await call(a,'upload',{batch,notes:[]},true)
const id=(await call(b,'open')).notes[0].id
await call(c,'read',{id},true)
const outside=(await call(c,'create',{name:'Outra'})).id
await call(c,'read',{id,team:outside},true)
await call(c,'save',{id,team:outside,revision:1,title:'X',text:'Y'},true)
await call(c,'delete',{team:outside})
await call(c,'read',{id,actor:a},true)
const {revision}=await call(b,'read',{id})
await call(b,'save',{id,revision,title:'Título',text:'novo'})
await call(a,'save',{id,revision,title:'Título',text:'antigo'},true)
assert.equal((await call(a,'read',{id})).text,'novo')
await call(b,'save',{title:'Outra',text:'Teste'})
assert.equal((await call(a,'open')).notes.length,2)
await call(b,'delete',{},true)
await call(a,'remove',{id:b})
assert.equal((await share(a,'list')).items.length,0)
assert.equal((await pc(a,'list')).peers.length,0)
await call(b,'read',{id},true)
await call(a,'invite',{email:'bia@test.org'})
await call(b,'decline')
await call(b,'accept',{},true)
await call(a,'invite',{email:'bia@test.org'})
await call(a,'cancel',{email:'bia@test.org'})
await call(b,'accept',{},true)
await call(a,'invite',{email:'bia@test.org'})
await call(b,'accept')
await call(b,'leave')
await call(b,'open',{},true)
await call(a,'delete')
assert.equal((await call(a,'list')).teams.length,0)
console.log('Team RPC checks passed')
await db.close()
