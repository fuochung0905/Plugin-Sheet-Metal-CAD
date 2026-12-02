# Plugin-Sheet-Metal-CAD

Bộ plugin AutoCAD 2025/2026 (.NET 8 / C#): AI Sheet Metal, Mechanical CAD Toolkit, Scan-to-CAD, Pressure Vessel.
Chi tiết Ribbon và danh sách lệnh: [docs/Plugins-Overview.md](docs/Plugins-Overview.md).

## Cấu trúc thư mục

Tổ chức theo mẫu repo `newcad`: solution ở gốc, mỗi project một thư mục cùng tên với `.csproj`, bên trong chia theo `Commands\`, `Dialog\`, `HandleEvent\`, `ExtensionApplications\`, `Utilities\`...

```
Plugin-Sheet-Metal-CAD\                 # Gốc repo = thư mục solution (giống newcad)
├── AutoCADPlugins2025.sln / .slnx      # Solution: 7 project ngang hàng + "Solution Items"
├── Directory.Build.props               # Thuộc tính chung: net8.0-windows, x64, reference AutoCAD theo cấu hình
├── Directory.Build.targets             # Target chung: sinh Load<Project>.scr, tạo shortcut Desktop
├── LoadAllPlugins_<2025|2026>.scr     # Sinh khi build MasterCAD: NETLOAD MasterCAD.dll theo cấu hình
├── CreateDesktopShortcut.ps1 / .bat    # Tạo shortcut AutoCAD <năm> nạp sẵn plugin (-AcadVersion)
├── .gitignore
├── MasterCAD\                          # Startup Project + điểm init duy nhất (như NewCad): ExtensionApplications\ nạp plugin, Ribbon, Palette
├── docs\                               # Tài liệu (Plugins-Overview.md: mô tả Ribbon & lệnh)
│
├── Cad.Contracts\                      # DTO/contract thuần .NET (không phụ thuộc AutoCAD)
│   └── Common\ SheetMetal\ Mechanical\ PressureVessel\ ScanToCad\
├── Cad.Geometry\                       # Tính toán hình học thuần (unfold, nesting, RANSAC, STL...)
│   └── SheetMetal\ PressureVessel\ ScanToCad\
│
├── AutoCAD.Shared\                     # Thư viện dùng chung phía AutoCAD (tương tự NewCad + MasterAppLib)
│   ├── Commands\                       # CADMASTER, AIWPF, INITRIBBON, MAKESHORTCUT
│   ├── ExtensionApplications\Ribbon\   # RibbonBuilder, RibbonIconHelper, RibbonCommandHandler
│   ├── HandleEvent\                    # DrawingEventHub, ObjectChangeQueue
│   ├── Dialog\                         # AiAssistant*, ProjectBrowserControl (WPF)
│   ├── UIHelper\                       # PaletteSetManager, CadInteractionHelper
│   ├── Utilities\                      # CsvExporter, LayerHelper, TableHelper
│   ├── Extensions\ Overrules\ Persistence\
│
├── SheetMetalLaser\                    # Tab AI SHEET METAL   — Commands\ Core\ Dialog\
├── MechanicalToolkit\                  # Tab MECHANICAL CAD   — Commands\ Core\ Dialog\
├── MeshToSolid\                        # Tab DEEP-TECH 3D (Scan-to-CAD) — Commands\ Core\ Dialog\
└── PressureVessel\                     # Tab DEEP-TECH 3D (Bồn bể)      — Commands\ Core\ Dialog\
```

## Build & chạy

1. Mở `AutoCADPlugins2025.sln` (VS 2022, x64, Release).
2. Chọn cấu hình `Acad2025_Debug|Release` hoặc `Acad2026_Debug|Release`, Startup Project = MasterCAD.
3. Chọn profile chạy `AutoCAD 2025`/`AutoCAD 2026` khớp cấu hình rồi F5 (script nạp: `LoadAllPlugins_<năm>.scr`).

> Lưu ý phiên bản: AutoCAD 2025 = R25.0 (`net8.0-windows`); AutoCAD 2026 = R25.1, bản đã cập nhật
> build trên .NET 10 (`net10.0-windows`, cần .NET 10 SDK). Registry/bundle của 2026 dùng R25.1.

## 4 luồng sản xuất chính

| Luồng | Lệnh | Kết quả |
|---|---|---|
| 1. Khung → cắt → mua | `FRAME_GEN` → `CUT_OPTIMIZE` → `MACHINE_BOM` | Khung nhôm/SHS/RHS (Butt hoặc Miter 45° khung trên, giằng giữa); xếp đoạn cắt vào cây 6 m (mạch cưa, bỏ đầu, phôi dư tồn kho); BOM + phiếu cắt + tổng hợp mua → bảng bản vẽ & Excel `.xlsx` |
| 2. Lỗ → bu lông | `HOLE_GEN` → `BOLT_GEN` | Khoan lỗ thật vào khối 3D (lỗ thông ISO 273 / taro / lỗ bậc DIN 974) theo trục Z của UCS, đo chiều dày kẹp; bu lông tự ra cỡ M & chiều dài, DIN 933/912 + DIN 934 + DIN 125, mỗi chi tiết một dòng BOM |
| 3. Tôn chấn → báo giá | `LASER_UNFOLD` → `LASER_APP` | Trải phẳng nhiều đường chấn từ polyline biên dạng (kích thước ngoài/trong/tâm, góc nhọn hoặc bo cung, K theo DIN 6935 hoặc nhập tay); báo giá gồm vật tư, mét cắt, đâm thủng, **nhát chấn**, sơn |
| 4. Khối lượng & trọng tâm | `MASS_CALC` | Khối lượng riêng theo vật liệu từng chi tiết, bảng theo vật liệu, CG chung, tải mỗi chân/bánh xe |

Lệnh quản lý cây cấu kiện: `PART_TREE` (in cây + danh sách cần cập nhật), `PART_SETPARENT`, `PART_CLEARDIRTY`, `PART_FIXIDS` (sau COPY).
Cấu kiện cha bị sửa/xóa → cấu kiện con tự được đánh dấu `IsDirty`.

### Giới hạn đã biết
- `GEAR_GEN` / `SPROCKET_GEN`: biên dạng răng minh họa — không xuất DXF đi cắt.
- `MESHTOSOLID`: khối gần đúng (hộp bao + trụ nhận diện); lưới kín dùng `CONVTOSOLID` của AutoCAD.
- `VESSEL_GEN3D`: chiều dày tính sơ bộ ASME VIII-1, chưa gồm gia cường nozzle / áp suất ngoài.
- `LASER_NEST`: xếp theo hình bao chữ nhật — dùng ước số tấm, không thay phần mềm nesting của máy cắt.
- Khối lượng nhôm định hình/m là trung bình catalogue — đối chiếu nhà cung cấp.

