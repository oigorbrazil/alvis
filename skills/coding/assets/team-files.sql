-- Equipes: entregas independentes das permissões de controle remoto.
begin;
create table if not exists alvis_private.deliveries(
 id uuid primary key default gen_random_uuid(),
 team uuid not null references alvis_private.teams on delete cascade,
 sender uuid not null references auth.users on delete cascade,
 recipient uuid references auth.users on delete cascade,
 name text not null check(length(name) between 1 and 255),
 bytes bigint not null check(bytes between 0 and 134217728),
 created timestamptz not null default now(), expires timestamptz,
 published timestamptz, revoked boolean not null default false,
 downloads int not null default 0
);
create index if not exists deliveries_team on alvis_private.deliveries(team,published desc);
create index if not exists deliveries_sender on alvis_private.deliveries(sender);
create table if not exists alvis_private.file_parts(
 delivery uuid references alvis_private.deliveries on delete cascade,
 n integer, payload bytea not null, primary key(delivery,n)
);
alter table alvis_private.deliveries enable row level security;
alter table alvis_private.file_parts enable row level security;
revoke all on alvis_private.deliveries, alvis_private.file_parts from public,anon,authenticated;

create or replace function alvis_private.clean_files() returns void language plpgsql
set search_path=pg_catalog,alvis_private,pg_temp as $$
begin
 delete from deliveries where (published is null and created<now()-interval '2 hours')
   or (expires<now()-interval '30 days');
 delete from file_parts p using deliveries d where p.delivery=d.id and d.expires<=now();
end $$;
revoke all on function alvis_private.clean_files() from public,anon,authenticated;

create or replace function alvis_private.remove_deliveries() returns trigger language plpgsql
security definer set search_path=pg_catalog,alvis_private,pg_temp as $$
begin
 delete from deliveries where team=old.team_id and old.user_id in (sender,recipient);
 return old;
end $$;
revoke all on function alvis_private.remove_deliveries() from public,anon,authenticated;
drop trigger if exists remove_member_files on alvis_private.members;
create trigger remove_member_files after delete on alvis_private.members
 for each row execute function alvis_private.remove_deliveries();

create or replace function public.alvis_files(req jsonb) returns jsonb language plpgsql
security definer set search_path=pg_catalog,alvis_private,pg_temp as $$
declare
 me uuid:=auth.uid(); tid uuid; who uuid; owner_id_ uuid;
 op text:=req->>'op'; f deliveries%rowtype; result jsonb;
 part integer; buf bytea; total bigint; days int;
 chunk constant int:=393216;
 denied constant jsonb:='{"error":"Arquivo indisponível ou sem permissão."}';
begin
 if me is null or me::text is distinct from req->>'actor' or not exists(
  select from auth.users where id=me and email_confirmed_at is not null) then return denied; end if;
 if op='news' then
  select jsonb_build_object('items',coalesce(jsonb_agg(x),'[]')) into result from (
   select d.id,d.team,d.recipient,d.published from deliveries d join teams t on t.id=d.team
   where (t.owner_id=me or exists(select from members where team_id=d.team and user_id=me))
    and d.sender<>me and (d.recipient is null or d.recipient=me)
    and d.published is not null and not d.revoked and (d.expires is null or d.expires>now())
   order by d.published desc,d.id limit 50) x;
  return result;
 end if;
 tid:=(req->>'team')::uuid;
 select owner_id into owner_id_ from teams where id=tid for share;
 if not found or (owner_id_<>me and not exists(select from members where team_id=tid and user_id=me for share)) then return denied; end if;
 if op='list' then
  perform clean_files();
  select jsonb_build_object('items',coalesce(jsonb_agg(x),'[]')) into result from (
   select d.id,d.name,d.bytes,d.published,d.expires,d.recipient,d.downloads,d.sender,
    (d.revoked or coalesce(d.expires<=now(),false)) as inactive
   from deliveries d where team=tid and published is not null and
    (sender=me or ((recipient is null or recipient=me) and not revoked and (expires is null or expires>now())))
   order by published desc,id limit 100 offset greatest(0,coalesce((req->>'page')::int,0))*100) x;
  return result;
 elsif op='begin' then
  who:=nullif(req->>'recipient','')::uuid;
  if who is not null and (who=me or (who<>owner_id_ and not exists(
   select from members where team_id=tid and user_id=who for share))) then return denied; end if;
  total:=(req->>'bytes')::bigint; days:=(req->>'days')::int;
  if days is null or days not in (0,1,7,30) or total is null or total<0 or total>134217728 then return denied; end if;
  perform pg_advisory_xact_lock(hashtext('alvis_file_capacity'));
  perform clean_files();
  if (select coalesce(sum(bytes),0)+total>134217728 or count(*)>=500 from deliveries
      where sender=me and not revoked and (expires is null or expires>now()))
    or (select coalesce(sum(bytes),0)+total>268435456 from deliveries
      where not revoked and (expires is null or expires>now())) then
   return '{"error":"Espaço de arquivos insuficiente. Revogue envios antigos ou use a transferência direta."}';
  end if;
  insert into deliveries(team,sender,recipient,name,bytes,expires)
   values(tid,me,who,req->>'name',total,case when days>0 then now()+make_interval(days=>days) end)
   returning * into f;
  return jsonb_build_object('id',f.id);
 end if;
 select * into f from deliveries where id=(req->>'id')::uuid and team=tid for update;
 if not found or f.revoked or f.expires<=now() then return denied; end if;
 if op='revoke' and f.sender=me then
  if f.published is null then delete from deliveries where id=f.id;
  else
   update deliveries set revoked=true,expires=now() where id=f.id;
   delete from file_parts where delivery=f.id;
  end if;
 elsif op='put' and f.sender=me and f.published is null then
  part:=(req->>'n')::int;
  if part is null or part<0 or part::bigint*chunk>=f.bytes or length(req->>'data')>524288 then return denied; end if;
  buf:=decode(req->>'data','base64');
  if buf is null or length(buf)<>least(chunk,f.bytes-part*chunk) then return denied; end if;
  insert into file_parts values(f.id,part,buf) on conflict(delivery,n) do update set payload=excluded.payload;
 elsif op='finish' and f.sender=me and f.published is null then
  if (select count(*) from file_parts where delivery=f.id)<>(f.bytes+chunk-1)/chunk then return denied; end if;
  update deliveries set published=now() where id=f.id;
 elsif f.published is not null and (f.sender=me or f.recipient is null or f.recipient=me) then
  if op='get' then
   select payload into buf from file_parts where delivery=f.id and n=(req->>'n')::int;
   if not found then return denied; end if;
   return jsonb_build_object('data',replace(encode(buf,'base64'),chr(10),''));
  elsif op='receipt' then
   if f.sender<>me then update deliveries set downloads=downloads+1 where id=f.id; end if;
  else return denied; end if;
 else return denied; end if;
 return '{"ok":true}';
end $$;
revoke all on function public.alvis_files(jsonb) from public,anon;
grant execute on function public.alvis_files(jsonb) to authenticated;
notify pgrst,'reload schema';
commit;
