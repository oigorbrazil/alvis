-- Alvis: os aparelhos de cada conta. Cole no SQL Editor do projeto e rode uma vez.
-- Rodar de novo não apaga nada. Cada pessoa só lê e muda as próprias linhas.
create table if not exists public.devices (
  id uuid primary key,
  user_id uuid not null default auth.uid() references auth.users (id) on delete cascade,
  name text not null check (char_length(name) between 1 and 80),
  system text not null default '' check (char_length(system) <= 80),
  created_at timestamptz not null default now(),
  seen_at timestamptz not null default now()
);

create index if not exists devices_user_id on public.devices (user_id);

alter table public.devices enable row level security;

revoke all on public.devices from anon;
grant select, insert, update, delete on public.devices to authenticated;

drop policy if exists "Cada conta usa os proprios aparelhos" on public.devices;
create policy "Cada conta usa os proprios aparelhos" on public.devices
  for all to authenticated
  using ((select auth.uid()) = user_id)
  with check ((select auth.uid()) = user_id);

-- A aparência de cada conta: tema, cor, tamanho do texto e fonte do código. Vale a escolha mais recente entre os aparelhos.
create table if not exists public.preferences (
  user_id uuid primary key default auth.uid() references auth.users (id) on delete cascade,
  appearance jsonb not null default '{}'::jsonb check (jsonb_typeof(appearance) = 'object' and pg_column_size(appearance) <= 2048),
  changed_at timestamptz not null default now()
);

alter table public.preferences enable row level security;

revoke all on public.preferences from anon;
grant select, insert, update, delete on public.preferences to authenticated;

drop policy if exists "Cada conta usa a propria aparencia" on public.preferences;
create policy "Cada conta usa a propria aparencia" on public.preferences
  for all to authenticated
  using ((select auth.uid()) = user_id)
  with check ((select auth.uid()) = user_id);
