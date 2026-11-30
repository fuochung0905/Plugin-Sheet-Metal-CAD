# BỘ CÔNG CỤ AUTOCAD 2025: AI SHEET METAL & MECHANICAL CAD TOOLKIT (.NET 8.0 / C#)
### Phân Tách Mỗi Lĩnh Vực Là Một Tab Ribbon Lớn • Hỗ Trợ Song Ngữ Tiếng Việt & English • Tự Động Tạo Lối Tắt Desktop

---

## 📌 TỔNG QUAN HỆ THỐNG
Dự án được cấu trúc theo giải pháp **Solution đa Project (.NET 8.0 C#)** hiện đại nhất dành riêng cho **AutoCAD 2025**. Các lĩnh vực chuyên môn được phân tách thành **CÁC TAB LỚN ĐỘC LẬP TRÊN THANH RIBBON** (không bị dồn ép hay thu nhỏ icon như trước):

```
D:\Admin\Projects\AutoCAD\AutoCADPlugins2025\
├── AutoCADPlugins2025.sln              # Visual Studio Solution chuẩn
├── Directory.Build.props               # Cấu hình tập trung .NET 8, AutoCAD 2025 path & Auto Create Shortcut
├── CreateDesktopShortcut.ps1           # Script PowerShell sinh lối tắt Desktop
├── CreateDesktopShortcut.bat           # File nhấp đúp tạo lối tắt Desktop bất kỳ lúc nào
├── LoadAllPlugins2025.scr              # Script nạp toàn bộ 5 module vào AutoCAD 2025
│
├── Shared\                             # Thư viện dùng chung & Quản lý Ribbon đa Tab
│   ├── UI\                             # AiAssistantWindow.xaml (Giao diện AI WPF)
│   ├── Utils\                          # RibbonBuilder (Sinh 3 Tab lớn), RibbonIconHelper, TableHelper, CsvExporter
│   └── Commands.cs                     # CADMASTER, AIWPF, INITRIBBON, MAKESHORTCUT
│
├── Plugin1_SheetMetalLaser\            # 🥇 LĨNH VỰC 1: AI SHEET METAL (Gia công Tôn tấm & Cắt Laser)
│   ├── Core\                           # ContourOptimizer, SheetMetalUnfolder, NestingEngine, LaserQuotationEngine
│   ├── UI\                             # LaserNestingWindow.xaml (Giao diện WPF Song ngữ VI/EN)
│   └── Commands.cs                     # LASER_APP, LASER_CLEAN, LASER_NEST, LASER_QUOTE, LASER_UNFOLD
│
├── Plugin4_MechanicalToolkit\          # ⚙️ LĨNH VỰC 2: MECHANICAL CAD TOOLKIT (Cơ khí chế tạo theo Docs)
│   ├── Core\                           # HoleGenerator, FastenerGenerator, FlangePatternEngine, ShaftGenerator,
│   │                                   # AutoDraftingEngine, DrawingQualityChecker
│   ├── UI\                             # MechanicalToolkitWindow.xaml (Giao diện chuyển đổi VI/EN)
│   └── Commands.cs                     # MECH_APP, HOLE_GEN, BOLT_GEN, FLANGE_GEN, SHAFT_GEN, AUTO_CENTERLINE, AUTO_DIM, DRAWING_CHECK
│
├── Plugin2_MeshToSolid\                # 🥈 LĨNH VỰC 3A: SCAN-TO-CAD (Mesh -> Solid B-Rep)
│   ├── Core\                           # TriangleMesh, PrimitiveDetector (RANSAC), SolidReconstructor
│   ├── UI\                             # MeshToSolidWindow.xaml
│   └── Commands.cs                     # MESHTOSOLID, SCAN2CAD, MESH_FITPRIMITIVES
│
└── Plugin3_PressureVessel\             # 🥉 LĨNH VỰC 3B: BỒN BỂ ÁP LỰC & SILO (ASME VIII / TCVN 8366)
    ├── Core\                           # VesselStandards, Solid3dGenerator, Drafting2dEngine, BomGenerator
    ├── UI\                             # VesselDesignerWindow.xaml
    └── Commands.cs                     # VESSEL_APP, VESSEL_GEN3D, VESSEL_DRAW2D, VESSEL_BOM
```

---

## 🎨 CẤU TRÚC 3 TAB LỚN TRÊN THANH RIBBON AUTOCAD 2025

### 🟢 TAB 1: `AI SHEET METAL` (Chuyên gia Kim loại tấm & Cắt Laser)
Mỗi công đoạn được phân vào một Panel lớn riêng biệt, không bị co nhỏ:
1. **Panel `1. Bóc Tách / Takeoff`:**
   - Nút lớn: `Dọn Nét & Bóc Tách / Clean & Takeoff` (Lệnh: `LASER_CLEAN`) - Tự động Overkill, xóa nét rác, nối polyline khép kín, phân tách phôi ngoài và lỗ trong.
2. **Panel `2. Chấn Gấp / Bending`:**
   - Nút lớn: `Trải Phẳng Chấn K-Factor / Unfold & K-Factor` (Lệnh: `LASER_UNFOLD`) - Chuẩn DIN 6935 (Thép SS400, Inox 304, Nhôm), khai triển phôi phẳng và vạch tim chấn nét đứt.
3. **Panel `3. Xếp Phôi & Báo Giá / Nesting`:**
   - Nút lớn: `Bảng Xếp Phôi & Báo Giá / Nesting Dashboard` (Lệnh: `LASER_APP`)
   - Nút lớn: `Xếp Tôn Tự Động / Auto Nest 2D` (Lệnh: `LASER_NEST`)
4. **Panel `Trợ Lý AI / Assistant`:**
   - Nút lớn: `Trợ Lý AI Sheet Metal` (Lệnh: `CADMASTER`)

---

### ⚙️ TAB 2: `MECHANICAL CAD` (Bộ công cụ Cơ khí theo tài liệu Docs)
*Hiện thực hóa toàn bộ danh mục chi tiết máy trong tài liệu `Mechanical_CAD_Toolkit_Danh_muc_Object_va_Tool.docx`:*
1. **Panel `Liên Kết / Fasteners`:**
   - Nút lớn: `Tạo Lỗ Khoan / Hole Generator` (Lệnh: `HOLE_GEN`) - Tạo lỗ xuyên suốt, lỗ bậc (Counterbore), lỗ chìm (Countersink), lỗ taro ren ở cả 2D và 3D Solid.
   - Nút lớn: `Bu Lông & Đai Ốc / Bolt Assembly` (Lệnh: `BOLT_GEN`) - Bu lông lục giác DIN 933, lục giác chìm DIN 912 kèm đai ốc và vòng đệm M6 - M24.
2. **Panel `Chi Tiết Máy / Mechanism`:**
   - Nút lớn: `Mặt Bích PCD / Flange Pattern` (Lệnh: `FLANGE_GEN`) - Tạo mặt bích tròn với vòng chia bu lông PCD, đường kính ngoài, đường kính trong và số lỗ phân bố đều.
   - Nút lớn: `Trục Bậc Cơ Khí / Stepped Shaft` (Lệnh: `SHAFT_GEN`) - Tự động sinh trục bậc nhiều đoạn (Đường kính x Chiều dài) kèm đường tâm, vát mép và 3D Solid.
3. **Panel `Lập Bản Vẽ / Drafting`:**
   - Nút lớn: `Vẽ Đường Tâm / Auto Centerline` (Lệnh: `AUTO_CENTERLINE`) - Tự động vẽ đường tâm chữ thập cho toàn bộ đường tròn/cung tròn.
   - Nút lớn: `Ghi Kích Thước / Auto Dimension` (Lệnh: `AUTO_DIM`) - Tự động đo kích thước biên dạng hình học.
4. **Panel `Kiểm Tra CAD / Quality`:**
   - Nút lớn: `Kiểm Tra Lỗi Vẽ / Drawing Inspector` (Lệnh: `DRAWING_CHECK`) - Phát hiện nét trùng lặp (Duplicates), biên dạng hở (Open profiles), đối tượng vẽ sai Layer.
5. **Panel `Bảng Công Cụ / Suite`:**
   - Nút lớn: `Mechanical Suite / Bảng Điều Khiển` (Lệnh: `MECH_APP`) - Mở giao diện WPF với chức năng chuyển đổi Song ngữ Tiếng Việt 🇻🇳 / English 🇬🇧.

---

### 🚀 TAB 3: `DEEP-TECH 3D` (Scan-to-CAD & Bồn Bể Áp Lực Silo)
1. **Panel `Scan-to-CAD (B-Rep)`:**
   - Nút lớn: `Mesh to Solid (Scan-to-CAD)` (Lệnh: `MESHTOSOLID`) - Chuyển STL/SubDMesh thành AcDb3dSolid.
   - Nút lớn: `Fit Mặt Trụ & Lỗ / Fit Cylinders` (Lệnh: `MESH_FITPRIMITIVES`) - Nhận diện mặt trụ và tâm lỗ khoan.
2. **Panel `Bồn Bể Áp Lực & Silo`:**
   - Nút lớn: `Thiết Kế Bồn ASME VIII / Silo` (Lệnh: `VESSEL_APP`) - Tính chiều dày ASME VIII, dựng 3D, cắt bổ 2D + Dim và xuất BOM vật tư.
   - Nút lớn: `Dựng 3D Nhanh / Quick 3D Model` (Lệnh: `VESSEL_GEN3D`)
3. **Panel `Lối Tắt / Utilities`:**
   - Nút lớn: `Tạo Lối Tắt Desktop / Desktop Shortcut` (Lệnh: `MAKESHORTCUT`)

---

## 📌 KHỞI ĐỘNG VÀ TRẢI NGHIỆM NGAY
1. Nhấp đúp vào biểu tượng **`AutoCAD 2025 - Master CAD Suite`** ngoài màn hình Desktop.
2. AutoCAD 2025 sẽ khởi động và hiển thị đầy đủ 3 Tab lớn riêng biệt trên thanh Ribbon:
   - **`AI SHEET METAL`**
   - **`MECHANICAL CAD`**
   - **`DEEP-TECH 3D`**
3. Mọi công cụ đều hỗ trợ song ngữ **Tiếng Việt & English** từ tiêu đề nút, nội dung Tooltip hướng dẫn đến giao diện hộp thoại WPF!
