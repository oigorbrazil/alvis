-- Equipes do Alvis. Executar no SQL Editor do projeto da conta.
begin;
create schema if not exists alvis_private;
revoke all on schema alvis_private from public, anon, authenticated;

create table if not exists alvis_private.teams (
 id uuid primary key default gen_random_uuid(),
 owner_id uuid not null references auth.users on delete cascade,
 name text not null check(length(name) between 1 and 80),
 batch uuid, published boolean not null default false
);
create index if not exists team_owner on alvis_private.teams(owner_id);
create table if not exists alvis_private.members (
 team_id uuid references alvis_private.teams on delete cascade,
 user_id uuid references auth.users on delete cascade,
 primary key(team_id,user_id)
);
create index if not exists team_user on alvis_private.members(user_id);
create table if not exists alvis_private.invites (
 team_id uuid references alvis_private.teams on delete cascade,
 email text check(length(email) between 3 and 320),
 expires timestamptz not null default now()+interval '14 days',
 primary key(team_id,email)
);
create index if not exists team_email on alvis_private.invites(email);
create table if not exists alvis_private.notes (
 id uuid primary key default gen_random_uuid(),
 team_id uuid not null references alvis_private.teams on delete cascade,
 path text, title text not null check(length(title)>0), body text not null,
 revision integer not null default 1, updated timestamptz not null default now(),
 unique(team_id,path)
);
create index if not exists team_notes on alvis_private.notes(team_id,updated desc,id);
alter table alvis_private.teams enable row level security;
alter table alvis_private.members enable row level security;
alter table alvis_private.invites enable row level security;
alter table alvis_private.notes enable row level security;
revoke all on alvis_private.teams, alvis_private.members, alvis_private.invites, alvis_private.notes from public, anon, authenticated;

-- No direct table grants. Check the verified account on every operation, even reads.
create or replace function public.alvis_teams(req jsonb) returns jsonb
language plpgsql security definer set search_path = pg_catalog, alvis_private, pg_temp as $$
declare
 actor_id uuid := auth.uid();
 mail text;
 op text := req->>'op';
 target text := lower(trim(req->>'email'));
 tid uuid;
 t teams%rowtype;
 owns boolean;
 result jsonb;
 denied constant jsonb := '{"error":"Acesso indisponível. Atualize suas equipes."}';
 q text := lower(trim(coalesce(req->>'query','')));
begin
 select lower(email) into mail from auth.users where id=actor_id and email_confirmed_at is not null;
 if mail is null or actor_id::text is distinct from req->>'actor' then
  return '{"error":"Entre novamente com o e-mail confirmado da conta Alvis."}';
 end if;
 if op='list' then
  return jsonb_build_object(
   'teams',coalesce((select jsonb_agg(jsonb_build_object('id',g.id,'name',g.name,'owner',g.owner_id=actor_id) order by g.name,g.id)
    from teams g where g.owner_id=actor_id or exists(select from members where team_id=g.id and user_id=actor_id)),'[]'),
   'invites',coalesce((select jsonb_agg(jsonb_build_object('id',g.id,'name',g.name,'from',u.email))
    from invites i join teams g on i.team_id=g.id join auth.users u on u.id=g.owner_id where i.email=mail and i.expires>now()),'[]'));
 elsif op='create' then
  if coalesce(length(trim(req->>'name')),0) not between 1 and 80 then return '{"error":"Use um nome de 1 a 80 caracteres."}'; end if;
  insert into teams(owner_id,name) values(actor_id,trim(req->>'name')) returning id into tid;
  return jsonb_build_object('id',tid);
 end if;
 tid := (req->>'team')::uuid;
 select * into t from teams where id=tid for update;
 if not found then return denied; end if;
 owns := t.owner_id=actor_id;
 if op in ('accept','decline') then
  delete from invites where team_id=tid and email=mail and expires>now();
  if not found or owns then return denied; end if;
  if op='accept' then insert into members values(tid,actor_id) on conflict do nothing; end if;
  return '{}';
 end if;
 if not owns and not exists(select from members where team_id=tid and user_id=actor_id) then return denied; end if;
 if op='open' then
  return jsonb_build_object('id',tid,'name',t.name,'owner',owns,'published',t.published,
   'members',(select jsonb_agg(jsonb_build_object('id',u.id,'email',u.email,'owner',u.id=t.owner_id) order by u.id=t.owner_id desc,u.email)
    from auth.users u where u.id=t.owner_id or u.id in (select user_id from members where team_id=tid)),
   'pending',case when owns then coalesce((select jsonb_agg(jsonb_build_object('email',email)) from invites where team_id=tid and expires>now()),'[]') else '[]' end,
   'notes',coalesce((select jsonb_agg(n) from (select id,title,path,revision from notes
    where team_id=tid and (path is null or t.published) and (q='' or strpos(lower(title),q)>0 or strpos(lower(path),q)>0)
    order by updated desc,id limit 51 offset greatest(0,(req->>'page')::int)*50) n),'[]'));
 elsif op='leave' and not owns then
  delete from members where team_id=tid and user_id=actor_id;
 elsif op='read' then
  select jsonb_build_object('id',id,'title',title,'text',body,'path',path,'revision',revision) into result
   from notes where team_id=tid and id=(req->>'id')::uuid and (path is null or t.published);
  return coalesce(result,denied);
 elsif op='save' then
  if coalesce(trim(req->>'title'),'')='' or req->>'text' is null then return '{"error":"Informe o título e o conteúdo da nota."}'; end if;
  if coalesce(req->>'id','')='' then
   insert into notes(team_id,title,body) values(tid,trim(req->>'title'),req->>'text');
  else
   update notes set title=trim(req->>'title'),body=req->>'text',revision=revision+1,updated=now()
    where team_id=tid and id=(req->>'id')::uuid and revision=(req->>'revision')::int and (path is null or t.published);
   if not found then return '{"error":"A nota mudou. Copie seu texto antes de fechar e abra a versão atual."}'; end if;
  end if;
 elsif not owns then return denied;
 elsif op='invite' then
  if target is null or target !~ '^[^[:space:]@]+@[^[:space:]@]+\.[^[:space:]@]+$' or target=mail
   or exists(select from members m join auth.users u on m.user_id=u.id where team_id=tid and lower(u.email)=target)
   then return '{"error":"Informe o e-mail de outra pessoa que ainda não participa da equipe."}'; end if;
  insert into invites(team_id,email) values(tid,target) on conflict(team_id,email) do update set expires=excluded.expires;
 elsif op='cancel' then delete from invites where team_id=tid and email=target;
 elsif op='remove' then delete from members where team_id=tid and user_id=(req->>'id')::uuid;
 elsif op='delete' then delete from teams where id=tid;
 -- A failed transfer is invisible. A retry replaces only unpublished imports.
 elsif op='begin' and not t.published then
  delete from notes where team_id=tid and path is not null;
  update teams set batch=gen_random_uuid() where id=tid returning batch into t.batch;
  return jsonb_build_object('batch',t.batch);
 elsif op in ('upload','publish','abort') and not t.published and t.batch::text=req->>'batch' then
  if op='upload' then
   insert into notes(team_id,path,title,body)
    select tid,x.path,x.title,x.text from jsonb_to_recordset(req->'notes') x(path text,title text,text text) where x.path is not null;
  elsif op='abort' then
   delete from notes where team_id=tid and path is not null;
   update teams set batch=null where id=tid;
  else
   if coalesce((req->>'count')::int,0)<1 or (select count(*) from notes where team_id=tid and path is not null)<>(req->>'count')::int
    then return '{"error":"Cópia incompleta. Tente novamente."}'; end if;
   update teams set published=true,batch=null where id=tid;
  end if;
 else return denied;
 end if;
 return '{}';
end $$;
revoke all on function public.alvis_teams(jsonb) from public, anon;
grant execute on function public.alvis_teams(jsonb) to authenticated;
notify pgrst, 'reload schema';
commit;
