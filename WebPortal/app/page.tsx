import { cookies } from "next/headers";
import { createClient } from "@/utils/supabase/server";
import PortalClient, { type LicenseRow } from "@/app/components/PortalClient";

export const dynamic = "force-dynamic";

export default async function Page() {
  const cookieStore = await cookies();
  const supabase = createClient(cookieStore);

  const {
    data: { user },
  } = await supabase.auth.getUser();

  let license: LicenseRow | null = null;
  if (user) {
    const { data } = await supabase
      .from("user_licenses")
      .select("user_id,email,is_licensed,max_devices,expires_at,active_device_id,active_device_name,last_seen_at")
      .eq("user_id", user.id)
      .maybeSingle();
    license = data ?? null;
  }

  return (
    <PortalClient
      initialEmail={user?.email ?? null}
      initialLicense={license}
    />
  );
}
