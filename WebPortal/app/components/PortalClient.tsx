"use client";

import { useEffect, useState } from "react";
import { createClient } from "@/utils/supabase/client";

export interface LicenseRow {
  user_id: string;
  email: string;
  is_licensed: boolean;
  max_devices: number;
  expires_at: string | null;
  active_device_id: string | null;
  active_device_name: string | null;
  last_seen_at: string | null;
}

interface Props {
  initialEmail: string | null;
  initialLicense: LicenseRow | null;
}

export default function PortalClient({ initialEmail, initialLicense }: Props) {
  const supabase = createClient();
  const [email, setEmail] = useState<string | null>(initialEmail);
  const [license, setLicense] = useState<LicenseRow | null>(initialLicense);
  const [mode, setMode] = useState<"login" | "signup">("login");
  const [inputEmail, setInputEmail] = useState("");
  const [inputPassword, setInputPassword] = useState("");
  const [showPass, setShowPass] = useState(false);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<{ text: string; ok: boolean } | null>(null);

  const loadUserLicense = async (userId: string) => {
    const { data } = await supabase
      .from("user_licenses")
      .select("user_id,email,is_licensed,max_devices,expires_at,active_device_id,active_device_name,last_seen_at")
      .eq("user_id", userId)
      .maybeSingle();
    setLicense(data ?? null);
  };

  const syncToDesktopApp = async (silent = false) => {
    const { data: { session } } = await supabase.auth.getSession();
    if (!session) {
      if (!silent) setMessage({ text: "Chưa có phiên đăng nhập.", ok: false });
      return;
    }
    try {
      const resp = await fetch("http://127.0.0.1:47825/activate/", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          email: session.user.email ?? "",
          user_id: session.user.id,
          access_token: session.access_token,
          refresh_token: session.refresh_token,
          expires_at: session.expires_at ?? 0,
        }),
      });
      const json = await resp.json();
      if (json.ok) {
        setMessage({ text: "✓ Đã đồng bộ sang AutoCAD / Bộ cài! Bạn không cần đăng nhập lại trên App.", ok: true });
        await loadUserLicense(session.user.id);
      } else if (!silent) {
        setMessage({ text: json.message || "Không thể kích hoạt sang App.", ok: false });
      }
    } catch {
      if (!silent) {
        setMessage({ text: "Hãy mở AutoCAD (hộp thoại đăng nhập) hoặc MasterCADSuite_Setup.exe trước rồi bấm lại nút này.", ok: false });
      }
    }
  };

  useEffect(() => {
    if (email && license?.is_licensed) {
      void syncToDesktopApp(true);
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [email, license?.is_licensed]);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setBusy(true);
    setMessage(null);

    if (mode === "login") {
      const { data, error } = await supabase.auth.signInWithPassword({
        email: inputEmail.trim(),
        password: inputPassword,
      });
      if (error) {
        setMessage({ text: `Đăng nhập thất bại: ${error.message}`, ok: false });
      } else if (data.user) {
        setEmail(data.user.email ?? inputEmail.trim());
        await loadUserLicense(data.user.id);
      }
    } else {
      const { data, error } = await supabase.auth.signUp({
        email: inputEmail.trim(),
        password: inputPassword,
      });
      if (error) {
        setMessage({ text: `Đăng ký thất bại: ${error.message}`, ok: false });
      } else if (data.session && data.user) {
        setEmail(data.user.email ?? inputEmail.trim());
        await loadUserLicense(data.user.id);
        setMessage({ text: "Đã tạo tài khoản thành công! Hãy liên hệ Admin để cấp License.", ok: true });
      } else {
        setMessage({ text: "Đã gửi email xác nhận! Vui lòng kiểm tra hộp thư để kích hoạt tài khoản.", ok: true });
      }
    }
    setBusy(false);
  };

  const handleReleaseDevice = async () => {
    if (!license?.active_device_id) return;
    setBusy(true);
    setMessage(null);
    const { error } = await supabase.rpc("release_device_session", {
      p_device_id: license.active_device_id,
    });
    if (error) {
      setMessage({ text: `Lỗi giải phóng thiết bị: ${error.message}`, ok: false });
    } else {
      setLicense({ ...license, active_device_id: null, active_device_name: null });
      setMessage({ text: "Đã giải phóng thiết bị cũ. Bạn có thể đăng nhập trên máy mới.", ok: true });
    }
    setBusy(false);
  };

  const handleLogout = async () => {
    setBusy(true);
    await supabase.auth.signOut();
    setEmail(null);
    setLicense(null);
    setMessage(null);
    setBusy(false);
  };

  const expiryText = license?.expires_at
    ? new Date(license.expires_at).toLocaleDateString("vi-VN")
    : "Vĩnh viễn";

  return (
    <div
      style={{
        minHeight: "100vh",
        backgroundColor: "#0B0F17",
        backgroundImage:
          "radial-gradient(circle at 18% 15%, rgba(78, 201, 176, 0.14), transparent 42%), " +
          "radial-gradient(circle at 85% 80%, rgba(30, 78, 140, 0.18), transparent 45%), " +
          "linear-gradient(rgba(255,255,255,0.03) 1px, transparent 1px), " +
          "linear-gradient(90deg, rgba(255,255,255,0.03) 1px, transparent 1px)",
        backgroundSize: "100% 100%, 100% 100%, 32px 32px, 32px 32px",
        display: "flex",
        flexDirection: "column",
      }}
    >
      {/* Top Bar */}
      <header
        style={{
          borderBottom: "1px solid rgba(255,255,255,0.08)",
          background: "rgba(13, 17, 25, 0.8)",
          backdropFilter: "blur(12px)",
        }}
      >
        <div
          style={{
            maxWidth: 1080,
            margin: "0 auto",
            padding: "14px 24px",
            display: "flex",
            alignItems: "center",
            justifyContent: "space-between",
            gap: 16,
            flexWrap: "wrap",
          }}
        >
          <div style={{ display: "flex", alignItems: "center", gap: 12 }}>
            <svg width="36" height="36" viewBox="0 0 64 64" fill="none">
              <rect x="3" y="3" width="58" height="58" rx="14" fill="#141C2A" stroke="#4EC9B0" strokeWidth="2.5" />
              <circle cx="32" cy="32" r="14" stroke="#4EC9B0" strokeWidth="3.5" strokeDasharray="7 4" />
              <circle cx="32" cy="32" r="5" fill="#E5C07B" />
            </svg>
            <div>
              <div style={{ fontWeight: 700, fontSize: 16, letterSpacing: 0.4, color: "#F0F6FC" }}>
                MASTER CAD SUITE <span style={{ color: "#4EC9B0" }}>2025</span>
              </div>
              <div style={{ fontSize: 11.5, color: "#8B949E" }}>Cổng Quản Lý Tài Khoản &amp; Bản Quyền</div>
            </div>
          </div>

          <a
            href="/downloads/MasterCADSuite_Setup.exe"
            download="MasterCADSuite_Setup.exe"
            style={{
              display: "inline-flex",
              alignItems: "center",
              gap: 8,
              background: "linear-gradient(135deg, #0E8A73, #0B6B5A)",
              color: "#FFFFFF",
              textDecoration: "none",
              padding: "9px 18px",
              borderRadius: 8,
              fontWeight: 600,
              fontSize: 13,
              boxShadow: "0 4px 14px rgba(14, 138, 115, 0.35)",
            }}
          >
            ⬇ Tải bộ cài (.EXE)
          </a>
        </div>
      </header>

      {/* Main Content */}
      <main
        style={{
          flex: 1,
          display: "flex",
          alignItems: "center",
          justifyContent: "center",
          padding: "32px 20px",
        }}
      >
        {!email ? (
          <div
            style={{
              width: "100%",
              maxWidth: 980,
              display: "grid",
              gridTemplateColumns: "repeat(auto-fit, minmax(320px, 1fr))",
              gap: 28,
              alignItems: "center",
            }}
          >
            {/* Left: Feature Showcase */}
            <div style={{ padding: "8px 4px" }}>
              <span
                style={{
                  display: "inline-block",
                  padding: "4px 12px",
                  borderRadius: 999,
                  background: "rgba(78, 201, 176, 0.12)",
                  border: "1px solid rgba(78, 201, 176, 0.3)",
                  color: "#4EC9B0",
                  fontSize: 11.5,
                  fontWeight: 600,
                  marginBottom: 14,
                }}
              >
                AutoCAD 2025 • .NET 8.0 • 122 Lệnh Tự Động
              </span>
              <h1 style={{ margin: "0 0 12px", fontSize: 30, lineHeight: 1.25, fontWeight: 700, color: "#F0F6FC" }}>
                Thiết kế Cơ khí &amp; Băng tải nhanh gấp <span style={{ color: "#4EC9B0" }}>5 lần</span>
              </h1>
              <p style={{ margin: "0 0 22px", color: "#9BA6B8", fontSize: 14.5, lineHeight: 1.6 }}>
                Dựng khung nhôm định hình, lắp ghép cụm băng tải, trải phẳng kim loại tấm DIN 6935 và xuất BOM xưởng chỉ với vài cú click.
              </p>

              <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
                {[
                  { title: "Băng tải & Khung 3D", desc: "CONVEYOR_ASSY, FRAME_GEN, tối ưu cắt cây 6m" },
                  { title: "Kim loại tấm & Laser", desc: "SHEET_UNFOLD3D, BEND_CHECK, Auto Nesting" },
                  { title: "BOM & Bản vẽ 2D", desc: "DRAWING_VIEWS, Balloon, Xuất Excel & DXF" },
                  { title: "1 Máy + Offline 3 ngày", desc: "Khóa phiên an toàn, dùng ổn định khi mất mạng" },
                ].map((f) => (
                  <div
                    key={f.title}
                    style={{
                      background: "rgba(22, 27, 34, 0.72)",
                      border: "1px solid rgba(255,255,255,0.08)",
                      borderRadius: 10,
                      padding: 13,
                    }}
                  >
                    <div style={{ fontSize: 13, fontWeight: 600, color: "#E6EDF3", marginBottom: 4 }}>{f.title}</div>
                    <div style={{ fontSize: 11.5, color: "#8B949E", lineHeight: 1.4 }}>{f.desc}</div>
                  </div>
                ))}
              </div>
            </div>

            {/* Right: Glassmorphism Login Card */}
            <div
              style={{
                background: "rgba(20, 26, 36, 0.9)",
                backdropFilter: "blur(16px)",
                border: "1px solid rgba(78, 201, 176, 0.25)",
                borderRadius: 16,
                padding: 28,
                boxShadow: "0 20px 50px rgba(0, 0, 0, 0.55)",
              }}
            >
              {/* Segmented Toggle */}
              <div
                style={{
                  display: "grid",
                  gridTemplateColumns: "1fr 1fr",
                  background: "#0D1117",
                  border: "1px solid #242C3A",
                  borderRadius: 10,
                  padding: 4,
                  marginBottom: 22,
                }}
              >
                <button
                  type="button"
                  onClick={() => { setMode("login"); setMessage(null); }}
                  style={{
                    padding: "9px 0",
                    borderRadius: 7,
                    border: "none",
                    cursor: "pointer",
                    fontWeight: 600,
                    fontSize: 13,
                    background: mode === "login" ? "#1E293B" : "transparent",
                    color: mode === "login" ? "#4EC9B0" : "#8B949E",
                  }}
                >
                  Đăng nhập
                </button>
                <button
                  type="button"
                  onClick={() => { setMode("signup"); setMessage(null); }}
                  style={{
                    padding: "9px 0",
                    borderRadius: 7,
                    border: "none",
                    cursor: "pointer",
                    fontWeight: 600,
                    fontSize: 13,
                    background: mode === "signup" ? "#1E293B" : "transparent",
                    color: mode === "signup" ? "#4EC9B0" : "#8B949E",
                  }}
                >
                  Đăng ký mới
                </button>
              </div>

              <h2 style={{ margin: "0 0 6px", fontSize: 20, color: "#F0F6FC" }}>
                {mode === "login" ? "Chào mừng trở lại" : "Tạo tài khoản mới"}
              </h2>
              <p style={{ margin: "0 0 20px", fontSize: 12.5, color: "#8B949E" }}>
                {mode === "login"
                  ? "Đăng nhập để kiểm tra bản quyền và quản lý thiết bị."
                  : "Đăng ký email để Admin cấp License sử dụng AutoCAD."}
              </p>

              <form onSubmit={handleSubmit}>
                <label style={{ display: "block", fontSize: 12, fontWeight: 500, color: "#B4C0D0", marginBottom: 6 }}>
                  Email
                </label>
                <input
                  type="email"
                  required
                  value={inputEmail}
                  onChange={(e) => setInputEmail(e.target.value)}
                  placeholder="name@company.com"
                  style={{
                    width: "100%",
                    boxSizing: "border-box",
                    padding: "11px 14px",
                    marginBottom: 14,
                    borderRadius: 8,
                    border: "1px solid #2D3748",
                    background: "#0D1117",
                    color: "#F0F6FC",
                    fontSize: 13.5,
                    outline: "none",
                  }}
                />

                <label style={{ display: "block", fontSize: 12, fontWeight: 500, color: "#B4C0D0", marginBottom: 6 }}>
                  Mật khẩu
                </label>
                <div style={{ position: "relative", marginBottom: 18 }}>
                  <input
                    type={showPass ? "text" : "password"}
                    required
                    value={inputPassword}
                    onChange={(e) => setInputPassword(e.target.value)}
                    placeholder="••••••••"
                    style={{
                      width: "100%",
                      boxSizing: "border-box",
                      padding: "11px 44px 11px 14px",
                      borderRadius: 8,
                      border: "1px solid #2D3748",
                      background: "#0D1117",
                      color: "#F0F6FC",
                      fontSize: 13.5,
                      outline: "none",
                    }}
                  />
                  <button
                    type="button"
                    onClick={() => setShowPass(!showPass)}
                    style={{
                      position: "absolute",
                      right: 10,
                      top: "50%",
                      transform: "translateY(-50%)",
                      background: "transparent",
                      border: "none",
                      color: "#8B949E",
                      cursor: "pointer",
                      fontSize: 12,
                    }}
                  >
                    {showPass ? "Ẩn" : "Hiện"}
                  </button>
                </div>

                <button
                  type="submit"
                  disabled={busy}
                  style={{
                    width: "100%",
                    padding: "12px 0",
                    borderRadius: 8,
                    border: "none",
                    background: "linear-gradient(135deg, #0E8A73, #1E4E8C)",
                    color: "#FFFFFF",
                    fontWeight: 700,
                    fontSize: 14,
                    cursor: "pointer",
                    boxShadow: "0 6px 20px rgba(14, 138, 115, 0.3)",
                  }}
                >
                  {busy ? "Đang xử lý..." : mode === "login" ? "Đăng nhập ngay" : "Tạo tài khoản"}
                </button>
              </form>

              {message && (
                <div
                  style={{
                    marginTop: 14,
                    padding: "10px 12px",
                    borderRadius: 8,
                    fontSize: 12.5,
                    background: message.ok ? "rgba(78, 201, 176, 0.12)" : "rgba(224, 108, 117, 0.12)",
                    border: `1px solid ${message.ok ? "rgba(78, 201, 176, 0.35)" : "rgba(224, 108, 117, 0.35)"}`,
                    color: message.ok ? "#4EC9B0" : "#E06C75",
                  }}
                >
                  {message.text}
                </div>
              )}
            </div>
          </div>
        ) : (
          /* Logged-in Dashboard */
          <div
            style={{
              width: "100%",
              maxWidth: 780,
              background: "rgba(20, 26, 36, 0.92)",
              border: "1px solid rgba(78, 201, 176, 0.25)",
              borderRadius: 16,
              padding: 28,
              boxShadow: "0 20px 50px rgba(0, 0, 0, 0.55)",
            }}
          >
            <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", flexWrap: "wrap", gap: 12, marginBottom: 22 }}>
              <div>
                <div style={{ fontSize: 12, color: "#8B949E" }}>Đang đăng nhập với tài khoản</div>
                <div style={{ fontSize: 19, fontWeight: 700, color: "#F0F6FC" }}>{email}</div>
              </div>
              <button
                onClick={handleLogout}
                disabled={busy}
                style={{
                  background: "#252C38",
                  color: "#E6EDF3",
                  border: "1px solid #384152",
                  padding: "8px 16px",
                  borderRadius: 8,
                  cursor: "pointer",
                  fontWeight: 600,
                }}
              >
                Đăng xuất Web
              </button>
            </div>

            <div
              style={{
                display: "grid",
                gridTemplateColumns: "repeat(auto-fit, minmax(220px, 1fr))",
                gap: 14,
                marginBottom: 20,
              }}
            >
              <div style={{ background: "#0D1117", border: "1px solid #242C3A", borderRadius: 10, padding: 16 }}>
                <div style={{ fontSize: 11.5, color: "#8B949E" }}>Trạng thái License</div>
                <div style={{ marginTop: 6, fontSize: 16, fontWeight: 700, color: license?.is_licensed ? "#4EC9B0" : "#E06C75" }}>
                  {license?.is_licensed ? "✓ Đã cấp quyền" : "✗ Chưa cấp quyền"}
                </div>
                <div style={{ marginTop: 6, fontSize: 12, color: "#8B949E" }}>
                  Hạn sử dụng: {license?.is_licensed ? expiryText : "—"}
                </div>
              </div>

              <div style={{ background: "#0D1117", border: "1px solid #242C3A", borderRadius: 10, padding: 16 }}>
                <div style={{ fontSize: 11.5, color: "#8B949E" }}>Thiết bị đang giữ phiên (1 máy)</div>
                <div style={{ marginTop: 6, fontSize: 16, fontWeight: 600, color: "#E5C07B" }}>
                  {license?.active_device_name || "Chưa gắn máy nào"}
                </div>
                <div style={{ marginTop: 6, fontSize: 12, color: "#8B949E" }}>
                  {license?.last_seen_at
                    ? `Hoạt động cuối: ${new Date(license.last_seen_at).toLocaleString("vi-VN")}`
                    : "Sẵn sàng đăng nhập trên AutoCAD"}
                </div>
              </div>
            </div>

            <div style={{ display: "flex", gap: 10, flexWrap: "wrap" }}>
              {license?.is_licensed && (
                <button
                  type="button"
                  onClick={() => void syncToDesktopApp(false)}
                  disabled={busy}
                  style={{
                    background: "linear-gradient(135deg, #0E8A73, #1E4E8C)",
                    color: "#FFFFFF",
                    border: "none",
                    padding: "10px 18px",
                    borderRadius: 8,
                    fontWeight: 600,
                    cursor: "pointer",
                  }}
                >
                  🔗 Đồng bộ sang AutoCAD / Bộ cài
                </button>
              )}

              {license?.active_device_id && (
                <button
                  onClick={handleReleaseDevice}
                  disabled={busy}
                  style={{
                    background: "rgba(224, 108, 117, 0.14)",
                    color: "#E06C75",
                    border: "1px solid rgba(224, 108, 117, 0.4)",
                    padding: "10px 18px",
                    borderRadius: 8,
                    fontWeight: 600,
                    cursor: "pointer",
                  }}
                >
                  Giải phóng thiết bị đang dùng (để chuyển sang máy khác)
                </button>
              )}
            </div>

            {message && (
              <div style={{ marginTop: 14, color: message.ok ? "#4EC9B0" : "#E06C75", fontSize: 13 }}>
                {message.text}
              </div>
            )}
          </div>
        )}
      </main>
    </div>
  );
}
