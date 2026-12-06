import type { Metadata } from "next";

export const metadata: Metadata = {
  title: "Master CAD Suite 2025 — Cổng Tài Khoản & Bản Quyền",
  description: "Đăng nhập Google, quản lý thiết bị (1 máy / tài khoản) và tải bộ cài đặt Master CAD Suite 2025.",
};

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="vi">
      <body
        style={{
          margin: 0,
          backgroundColor: "#0D1117",
          color: "#E6EDF3",
          fontFamily: "'Segoe UI', system-ui, -apple-system, sans-serif",
        }}
      >
        {children}
      </body>
    </html>
  );
}
