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

1. Mở `AutoCADPlugins2025.sln` (VS 2022 cho 2025; AutoCAD 2026 cần VS 2026 hoặc chạy `Build2026.bat` — build bằng dotnet CLI rồi mở AutoCAD 2026).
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
| 4. Khối lượng & trọng tâm | `MASS_CALC` | Khối lượng riêng theo vật liệu từng chi tiết, bảng theo vật liệu, CG chung, **tải từng chân theo trọng tâm** + cảnh báo lật |
| 5. Báo giá máy | `PART_TAG_VENDOR` → `MACHINE_QUOTE` | Hàng mua ngoài có NCC/mã hàng/đơn giá; báo giá từ BOM + `%AppData%\MasterCAD\price-list.json` (vật tư, hàng mua, công cắt/hàn/sơn, lắp ráp, quản lý, lợi nhuận, VAT) → Excel |
| 6. Tôn → máy laser | `LASER_UNFOLD` → `LASER_DXF_EXPORT` | Mỗi phôi một DXF R2000: layer `CUT_OUTER/CUT_INNER/BEND/ENGRAVE`, tên `Mã_VậtLiệu_tDày_SL.dxf` + CSV danh sách |
| 7. Đường ống | `PIPE_ROUTE` | Tuyến 3D: ống thẳng cắt đúng chiều dài (trừ tâm-đầu co LR ASME B16.9 và khe hàn), co tự động, BOM |

**Kiểm tra kỹ thuật:** `FIT_ASSIGN` (ISO 286 đầy đủ theo mốc kích thước, gợi ý theo ứng dụng, lưu vào metadata), `BEAM_CHECK` (độ võng L/500 + ứng suất, tải tối đa còn đạt), `CLASH_CHECK` (va chạm khối 3D kể cả trong block).

**Cấu hình dự án:** `PROJECT_SETTINGS` lưu trong DWG (vật liệu thép/nhôm/tôn, cấp bền bu lông, cây phôi, mạch cưa, giới hạn võng) — các lệnh lấy làm giá trị mặc định. `FRAME_GEN` có thêm tầng giằng trung gian và cột giữa khi khung dài.

**Cây cấu kiện:** `PART_BROWSER` (palette), `PART_TREE`, `PART_SETPARENT`, `PART_UPDATE`, `PART_REPLACE`, `PART_CLEARDIRTY`, `PART_FIXIDS`,
`PART_COPY` (sao chép cả cụm và cấp lại toàn bộ mã cấu kiện/mã cụm — đừng dùng COPY thường cho cụm có metadata).
Trạng thái "cần cập nhật" được **suy ra** từ dấu vị trí cha–con lưu lúc đồng bộ (không ghi gì khi kết thúc lệnh) → UNDO một lần là đủ;
UNDO việc dời cha thì viền đỏ của con tự mất. Dời cả cha lẫn con cùng lúc không bị coi là lệch.

## Công cụ cho kỹ sư cơ khí (bổ sung)

| Nhóm | Lệnh | Việc làm được |
|---|---|---|
| Bản vẽ chế tạo | `FLAT_DIM`, `HOLE_CHART`, `FRAME_CUT_SHEET`, `PART_NUMBER`, `REV_ADD`, `REV_TABLE`, `PLOT_SET` | Kích thước toạ độ phôi phẳng (gom lỗ A/B/C), bảng lỗ theo Ø, phiếu thanh, mã chi tiết `{DuAn}-{Nhom}-{STT}` (dùng chung BOM/phiếu/DXF), bảng sửa đổi + △, in mọi layout ra 1 PDF |
| Tính toán chọn | `CALC_MOTOR`, `CALC_BEARING`, `CALC_BOLT`, `CALC_SHAFT`, `CALC_CYLINDER`, `CALC_WELD` | Động cơ băng tải/vít me/bàn xoay, L10h ISO 281, mô-men siết VDI 2230, trục + then DIN 6885, xi lanh + lưu lượng khí, mối hàn góc EN 1993-1-8 |
| Thư viện NCC | `PART_LIBRARY` | Airtac SC, Hiwin HG, chân tăng chỉnh, bánh xe + `%AppData%\MasterCAD\vendor-catalog.json` của công ty |
| Tôn chấn thực tế | `SHEET_UNFOLD3D`, `BEND_CHECK` | Trải phẳng từ khối 3D; khuôn V, lực chấn (tấn), cánh tối thiểu, lỗ gần đường chấn |
| Lắp ráp | `MATE`, `MIRROR_ASSY`, `PART_ARRAY` | Áp mặt / đồng trục; đối xứng giữ ren phải, đánh dấu (ĐX); mảng tròn/chữ nhật có khoan lỗ thật |
| Quản lý thay đổi | `BOM_SNAPSHOT`, `BOM_COMPARE`, `PART_RELEASE`, kho phôi dư trong `CUT_OPTIMIZE` | So sánh BOM giữa phiên bản → Excel; khoá cụm đã phát hành (chặn MOVE/ROTATE/cập nhật); kho phôi dư CSV dùng chung (đặt đường dẫn trong `PROJECT_SETTINGS`) |
| An toàn máy | `GUARD_CHECK`, `SWEEP_ENVELOPE` | Khoảng cách an toàn qua lỗ tấm che ISO 13857 bảng 4; vùng quét của bộ phận chuyển động + báo chạm |

## Kiểm thử & nhật ký lỗi

- `RunTests.bat` hoặc `dotnet test Tests\MasterCAD.Tests` — kiểm thử xUnit cho phần tính toán thuần .NET
  (cây cấu kiện, PART_COPY, bảng tra, BOM, tối ưu cắt, trải phẳng, ISO 286, dầm, phân bố tải chân, tuyến ống, khung, báo giá, đồng bộ cha–con).
- Lỗi bị bắt trong plugin được ghi vào `%AppData%\MasterCAD\logs\mastercad-yyyyMMdd.log` (cùng một lỗi tại một chỗ chỉ ghi 1 lần/phút) — gửi file này khi báo lỗi.

### Giới hạn đã biết
- `GEAR_GEN` / `SPROCKET_GEN`: biên dạng răng minh họa — không xuất DXF đi cắt.
- `MESHTOSOLID`: khối gần đúng (hộp bao + trụ nhận diện); lưới kín dùng `CONVTOSOLID` của AutoCAD.
- `VESSEL_GEN3D`: chiều dày tính sơ bộ ASME VIII-1, chưa gồm gia cường nozzle / áp suất ngoài.
- `LASER_NEST`: xếp theo hình bao chữ nhật — dùng ước số tấm, không thay phần mềm nesting của máy cắt.
- Khối lượng nhôm định hình/m và mômen quán tính dùng trong `BEAM_CHECK` là giá trị catalogue tham khảo — đối chiếu nhà cung cấp.
- `BEAM_CHECK` chỉ kiểm tra uốn thanh ngang; cột chịu nén cần kiểm tra ổn định riêng.
- `PART_IMPORT_STEP`: nếu AutoCAD dịch STEP ở chế độ nền, chạy `PART_TAG_VENDOR` sau khi mô hình hiện ra.
- `CLASH_CHECK` dùng `Solid3d.CheckInterference` — bản vẽ lớn nên chọn vùng thay vì toàn bản vẽ.
- `PART_LIBRARY`: kích thước/khối lượng các dòng sinh tự động (Airtac, Hiwin…) là khối bao tham khảo — đối chiếu catalog; mã thật của công ty khai báo trong `vendor-catalog.json`.
- `SHEET_UNFOLD3D`: chi tiết chấn phải đùn theo một trục của UCS hiện hành, đường chấn song song; lỗ trên cánh chưa được trải (chỉ biên ngoài).
- `BEARING`/`CALC_*`: hệ số và tải định mức là giá trị tham khảo (SKF, VDI 2230 rút gọn, EN 1993-1-8 đơn giản) — dùng chọn sơ bộ.
- `PART_RELEASE` chặn dời/xoay (TransformBy) và các lệnh của plugin; sửa bằng grip vẫn được nhưng sẽ có cảnh báo khi cụm bị sửa.

