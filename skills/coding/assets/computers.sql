-- Alvis: a presença de um PC na equipe não concede acesso.
begin;
create table if not exists alvis_private.computers (
 team_id uuid references alvis_private.teams on delete cascade,
 device_id uuid references public.devices on delete cascade,
 owner_id uuid not null references auth.users on delete cascade,
 marker text not null,
 publication uuid not null default gen_random_uuid(),
 primary key(team_id, device_id)
);
alter table alvis_private.computers enable row level security;
revoke all on alvis_private.computers from public, anon, authenticated;
create index if not exists computers_owner on alvis_private.computers(owner_id,device_id);

create or replace function alvis_private.forget_pc() returns trigger
language plpgsql security definer set search_path=pg_catalog,alvis_private,pg_temp as $$
begin
 delete from computers where team_id=old.team_id and owner_id=old.user_id;
 return old;
end $$;
revoke all on function alvis_private.forget_pc() from public,anon,authenticated;
create or replace trigger forget_member_computers after delete on alvis_private.members
 for each row execute function alvis_private.forget_pc();

create or replace function public.alvis_computers(req jsonb) returns jsonb
language plpgsql security definer set search_path=pg_catalog,alvis_private,pg_temp as $$
declare
 actor_id uuid:=auth.uid();
 local_id uuid:=(req->>'device')::uuid;
 tid uuid:=(req->>'team')::uuid;
 op text:=req->>'op';
 pin text;
 denied constant jsonb:='{"error":"Computador ou equipe indisponível."}';
begin
 if actor_id is null or actor_id::text is distinct from req->>'actor'
 or not exists(select from auth.users where id=actor_id and email_confirmed_at is not null) then return denied; end if;
 select split_part(system,'|',1) into pin from public.devices where id=local_id and user_id=actor_id;
 if pin is null or pin !~ '^P[A-Za-z0-9_-]{16}$' then return denied; end if;
 if op='hide' then
  delete from computers where team_id=tid and owner_id=actor_id and device_id=local_id;
  return '{}';
 elsif op='share' then
  perform 1 from teams where id=tid for update;
  if not exists(select from teams where id=tid and owner_id=actor_id)
   and not exists(select from members where team_id=tid and user_id=actor_id) then return denied; end if;
  insert into computers(team_id,device_id,owner_id,marker) values(tid,local_id,actor_id,pin)
   on conflict(team_id,device_id) do update set marker=excluded.marker,publication=gen_random_uuid()
    where computers.owner_id=actor_id and computers.marker<>excluded.marker;
  return '{}';
 elsif op<>'list' then return denied; end if;
 return (with mine as (
  select p.*,t.name as team from computers p join teams t on t.id=p.team_id
  where p.device_id=local_id and p.owner_id=actor_id and p.marker=pin
  and (t.owner_id=actor_id or exists(select from members where team_id=t.id and user_id=actor_id))
 ), peers as (
  select distinct on (d.id) d.id,d.user_id,d.name,d.seen_at,r.marker as system,m.team,u.email,
   least(m.publication,r.publication)::text||':'||greatest(m.publication,r.publication)::text as scope
  from mine m join computers r on r.team_id=m.team_id and r.owner_id<>actor_id
  join public.devices d on d.id=r.device_id and d.user_id=r.owner_id and split_part(d.system,'|',1)=r.marker
  join auth.users u on u.id=r.owner_id
  join teams t on t.id=r.team_id
  where t.owner_id=r.owner_id or exists(select from members where team_id=t.id and user_id=r.owner_id)
  order by d.id,m.team_id
 )
 select jsonb_build_object('shared',coalesce((select jsonb_agg(team_id) from mine),'[]'),
  'peers',coalesce((select jsonb_agg(peers) from peers),'[]')));
end $$;
revoke all on function public.alvis_computers(jsonb) from public,anon;
grant execute on function public.alvis_computers(jsonb) to authenticated;
notify pgrst,'reload schema';
commit;
