-- ============================================================================
-- MASTER CAD SUITE — SUPABASE GOOGLE AUTH & 1-DEVICE CONCURRENT LICENSE
-- Chạy file này trong Supabase Dashboard -> SQL Editor
-- ============================================================================

-- 1. Bảng quản lý license & thiết bị đang đăng nhập của từng tài khoản Google
create table if not exists public.user_licenses (
  user_id            uuid primary key references auth.users(id) on delete cascade,
  email              text not null unique,
  is_licensed        boolean not null default false,
  max_devices        integer not null default 1 check (max_devices = 1),
  expires_at         timestamptz,
  active_device_id   text,
  active_device_name text,
  last_seen_at       timestamptz,
  created_at         timestamptz not null default now(),
  updated_at         timestamptz not null default now()
);

create index if not exists idx_user_licenses_email on public.user_licenses (email);

-- 2. Bật Row Level Security (RLS)
alter table public.user_licenses enable row level security;

-- Người dùng chỉ được XEM bản ghi của chính mình; không được tự sửa is_licensed / active_device_id
drop policy if exists "user_licenses_select_own" on public.user_licenses;
create policy "user_licenses_select_own"
  on public.user_licenses
  for select
  to authenticated
  using ((select auth.uid()) = user_id);

-- 3. Tự động tạo dòng user_licenses (is_licensed = false) khi người dùng đăng nhập Google lần đầu
create or replace function public.handle_new_auth_user()
returns trigger
language plpgsql
security definer
set search_path = public
as $$
begin
  insert into public.user_licenses (user_id, email, is_licensed, max_devices)
  values (new.id, coalesce(new.email, ''), false, 1)
  on conflict (user_id) do update
    set email = excluded.email,
        updated_at = now();
  return new;
end;
$$;

drop trigger if exists on_auth_user_created on auth.users;
create trigger on_auth_user_created
  after insert on auth.users
  for each row execute function public.handle_new_auth_user();

-- 4. RPC: Chiếm quyền đăng nhập trên 1 thiết bị duy nhất (gọi khi cài đặt / đăng nhập)
create or replace function public.claim_device_session(
  p_device_id   text,
  p_device_name text default 'Windows PC'
)
returns jsonb
language plpgsql
security definer
set search_path = public
as $$
declare
  v_uid uuid := auth.uid();
  v_row public.user_licenses%rowtype;
begin
  if v_uid is null then
    return jsonb_build_object('allowed', false, 'reason', 'Phiên đăng nhập Google không hợp lệ.');
  end if;

  if coalesce(trim(p_device_id), '') = '' then
    return jsonb_build_object('allowed', false, 'reason', 'Thiếu mã định danh thiết bị.');
  end if;

  -- Khóa dòng để tránh 2 máy đăng nhập đồng thời (race condition)
  select * into v_row
  from public.user_licenses
  where user_id = v_uid
  for update;

  if not found then
    return jsonb_build_object('allowed', false, 'reason', 'Tài khoản Google chưa được khởi tạo trong hệ thống.');
  end if;

  if not v_row.is_licensed then
    return jsonb_build_object('allowed', false, 'reason', 'Email Google này chưa được Admin cấp License.');
  end if;

  if v_row.expires_at is not null and v_row.expires_at <= now() then
    return jsonb_build_object(
      'allowed', false,
      'reason', format('License đã hết hạn vào %s.', to_char(v_row.expires_at at time zone 'Asia/Ho_Chi_Minh', 'DD/MM/YYYY'))
    );
  end if;

  -- Giới hạn 1 máy: nếu đang có máy khác giữ phiên -> CHẶN
  if v_row.active_device_id is not null and v_row.active_device_id <> p_device_id then
    return jsonb_build_object(
      'allowed', false,
      'reason', format('Tài khoản đang đăng nhập trên thiết bị khác (%s). Hãy đăng xuất máy cũ trước.', coalesce(v_row.active_device_name, 'Unknown PC'))
    );
  end if;

  update public.user_licenses
  set active_device_id   = p_device_id,
      active_device_name = left(coalesce(nullif(trim(p_device_name), ''), 'Windows PC'), 120),
      last_seen_at       = now(),
      updated_at         = now()
  where user_id = v_uid;

  return jsonb_build_object(
    'allowed', true,
    'email', v_row.email,
    'expires_at', v_row.expires_at,
    'device_name', coalesce(nullif(trim(p_device_name), ''), 'Windows PC')
  );
end;
$$;

-- 5. RPC: Kiểm tra phiên thiết bị khi mở AutoCAD
create or replace function public.verify_device_session(p_device_id text)
returns jsonb
language plpgsql
security definer
set search_path = public
as $$
declare
  v_uid uuid := auth.uid();
  v_row public.user_licenses%rowtype;
begin
  if v_uid is null then
    return jsonb_build_object('allowed', false, 'reason', 'Chưa đăng nhập Google.');
  end if;

  select * into v_row
  from public.user_licenses
  where user_id = v_uid;

  if not found or not v_row.is_licensed then
    return jsonb_build_object('allowed', false, 'reason', 'Tài khoản Google chưa được cấp hoặc đã bị thu hồi License.');
  end if;

  if v_row.expires_at is not null and v_row.expires_at <= now() then
    return jsonb_build_object('allowed', false, 'reason', 'License đã hết hạn.');
  end if;

  if v_row.active_device_id is distinct from p_device_id then
    return jsonb_build_object(
      'allowed', false,
      'reason', format('Phiên đã bị khóa hoặc đang dùng trên máy khác (%s).', coalesce(v_row.active_device_name, 'Unknown PC'))
    );
  end if;

  update public.user_licenses
  set last_seen_at = now()
  where user_id = v_uid;

  return jsonb_build_object(
    'allowed', true,
    'email', v_row.email,
    'expires_at', v_row.expires_at
  );
end;
$$;

-- 6. RPC: Đăng xuất thiết bị hiện tại để cho phép chuyển sang máy khác
create or replace function public.release_device_session(p_device_id text)
returns jsonb
language plpgsql
security definer
set search_path = public
as $$
declare
  v_uid uuid := auth.uid();
begin
  if v_uid is null then
    return jsonb_build_object('released', false, 'reason', 'Chưa đăng nhập.');
  end if;

  update public.user_licenses
  set active_device_id   = null,
      active_device_name = null,
      updated_at         = now()
  where user_id = v_uid
    and (active_device_id = p_device_id or active_device_id is null);

  return jsonb_build_object('released', true);
end;
$$;

-- Phân quyền gọi RPC cho user đã đăng nhập Google
revoke all on function public.claim_device_session(text, text) from public;
revoke all on function public.verify_device_session(text) from public;
revoke all on function public.release_device_session(text) from public;
grant execute on function public.claim_device_session(text, text) to authenticated;
grant execute on function public.verify_device_session(text) to authenticated;
grant execute on function public.release_device_session(text) to authenticated;

-- ============================================================================
-- MẪU CẤP LICENSE CHO USER GOOGLE (Chạy khi muốn cấp quyền cho bạn bè):
-- update public.user_licenses
-- set is_licensed = true,
--     expires_at  = now() + interval '30 days'   -- hoặc null nếu vĩnh viễn
-- where email = 'banbe@gmail.com';
-- ============================================================================
