# TÀI LIỆU THAM CHIẾU TOÀN BỘ COMMAND — MASTER CAD SUITE

Tổng hợp toàn bộ **122 lệnh (`[CommandMethod]`)** đã rà soát trực tiếp từ source code của giải pháp `Plugin-Sheet-Metal-CAD`.

---

## 1. Hệ thống, Giao diện & Quản lý Cây Cấu Kiện (`MasterCAD` & `AutoCAD.Shared`)

| Lệnh | Mô tả chức năng | Nguồn |
| :--- | :--- | :--- |
| `MASTERCAD` | Mở bảng điều khiển tổng hợp MasterCAD | `MasterCAD/Commands/MasterCadCmd.cs` |
| `CAD_LANG` | Chuyển đổi ngôn ngữ giao diện Tiếng Việt / English | `MasterCAD/Commands/MasterCadCmd.cs` |
| `CADMASTER` | Mở Trợ lý AI / Master Palette | `AutoCAD.Shared/Commands/Commands.cs` |
| `AIWPF` | Mở cửa sổ AI Assistant WPF | `AutoCAD.Shared/Commands/Commands.cs` |
| `INITRIBBON` | Nạp / làm mới toàn bộ 3 Tab Ribbon (`AI SHEET METAL`, `MECHANICAL CAD`, `DEEP-TECH 3D`) | `AutoCAD.Shared/Commands/Commands.cs` |
| `MAKESHORTCUT` | Tạo shortcut Desktop khởi chạy AutoCAD nạp sẵn plugin | `AutoCAD.Shared/Commands/Commands.cs` |
| `LAYER_STANDARD` | Áp chuẩn layer công ty từ `layer-standard.json` | `AutoCAD.Shared/Commands/StandardCommands.cs` |
| `PROJECT_SETTINGS` | Cấu hình dự án lưu trong DWG (vật liệu mặc định, cây phôi 6m, mạch cưa, cấp bền bu lông...) | `MechanicalToolkit/Commands/ProjectCommands.cs` |
| `PART_TREE` | Quét và hiển thị cây quan hệ cấu kiện (`RootAssemblyId → AssemblyId → ParentId`) | `AutoCAD.Shared/Commands/PartTreeCommands.cs` |
| `PART_BROWSER` | Mở bảng duyệt cây cấu kiện trên Palette | `AutoCAD.Shared/Commands/PartTreeCommands.cs` |
| `PART_SETPARENT` | Gán cấu kiện cha cho đối tượng đang chọn | `AutoCAD.Shared/Commands/PartTreeCommands.cs` |
| `PART_DIRTY_SHOW` | Tô sáng các cấu kiện con bị đánh dấu cần cập nhật (`IsDirty`) | `AutoCAD.Shared/Commands/PartTreeCommands.cs` |
| `PART_CLEARDIRTY` | Xóa cờ `IsDirty` sau khi đã kiểm tra/đồng bộ | `AutoCAD.Shared/Commands/PartTreeCommands.cs` |
| `PART_FIXIDS` | Sửa chữa/chuẩn hóa lại `PartId` & liên kết cây metadata | `AutoCAD.Shared/Commands/PartTreeCommands.cs` |
| `PART_COPY` | Sao chép chi tiết hoặc cả cụm cấu kiện kèm giữ liên kết metadata | `AutoCAD.Shared/Commands/PartCopyCommands.cs` |

---

## 2. Khung máy, Lưới trục & Phụ kiện Nhôm / Thép (`MechanicalToolkit`)

| Lệnh | Mô tả chức năng | Nguồn |
| :--- | :--- | :--- |
| `AXIS_GRID` | Tạo lưới trục định vị chân đế và nhịp cột | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `FRAME_GEN` | Dựng khung máy 3D (nhôm định hình / thép hộp) theo lưới `AXIS_GRID` hoặc kích thước `L × W × H` + phiếu cắt sơ bộ | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `AI_FRAME` | Dựng khung máy thông minh theo tham số tải trọng/kích thước | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `GRID_FOOT_BOLT` | Đặt chân đế + bu lông neo tự động theo nút lưới `AXIS_GRID` | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `CONNECT_MEMBERS` | Tự động nối giằng đáy / thanh liên kết giữa các cột khung | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `MF_NHOM_PROFILE` | Vẽ thanh nhôm định hình rời (`2020`, `3030`, `4040`, `4080`, `4545`) | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `MF_THEP_HOP` | Vẽ thanh thép hộp vuông/chữ nhật rời (`SHS`/`RHS`) | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `MF_THEP_TAM` | Tạo tấm thép / mặt bàn gắn lên khung | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `MF_CAT_VAT_45` | Tạo đầu cắt vát 45° cho thanh khung | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `MF_HAN_KHUNG` | Tạo mối hàn liên kết khung | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `MF_KE_GOC_NHOM` | Gắn ke góc nhôm định hình vào góc khung | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `MF_RANH_T_NUT` | Chèn T-nut vào rãnh nhôm định hình | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `MF_NAP_BIT_NHOM` | Đóng nắp bịt đầu thanh nhôm định hình | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `MF_BAN_MA` | Tạo bản mã chân cột / liên kết khung | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `MF_GIA_DO` | Tạo giá đỡ / tay đỡ phụ kiện | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `MF_CHAN_MAY` | Gắn chân tăng chỉnh chống rung | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `MF_BANH_XE` | Gắn bánh xe công nghiệp vào chân khung | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `MF_TAM_CHE` | Dựng tấm che bảo vệ bằng tôn/nhôm | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `MF_KINH_CHE` | Dựng vách kính / mica che chắn an toàn | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `MF_LUOI_BAO_VE` | Dựng khung lưới bảo vệ máy | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `MF_BAN_LE_KHOA` | Gắn bản lề & khóa cửa tủ/vách che | `MechanicalToolkit/Commands/ComponentCommands.cs` |

---

## 3. Chi tiết máy, Liên kết & Đường ống (`MechanicalToolkit`)

| Lệnh | Mô tả chức năng | Nguồn |
| :--- | :--- | :--- |
| `MECH_APP` | Mở giao diện Mechanical Suite (WPF) | `MechanicalToolkit/Commands/Commands.cs` |
| `HOLE_GEN` | Tạo lỗ xuyên, lỗ bậc (Counterbore), lỗ chìm (Countersink), lỗ taro 2D/3D | `MechanicalToolkit/Commands/Commands.cs` |
| `BOLT_GEN` | Tạo bu lông (`DIN 933`, `DIN 912`) + đai ốc (`DIN 934`) + vòng đệm (`DIN 125`) tự nhận lỗ/chiều dài kẹp | `MechanicalToolkit/Commands/Commands.cs` |
| `FLANGE_GEN` | Tạo mặt bích tròn kèm vòng chia lỗ bu lông `PCD` | `MechanicalToolkit/Commands/Commands.cs` |
| `SHAFT_GEN` | Dựng trục bậc nhiều đoạn kèm đường tâm, vát mép và 3D Solid | `MechanicalToolkit/Commands/Commands.cs` |
| `STEEL_GEN` | Dựng thép hình kết cấu (`H-Beam`, `I-Beam`, `U-Channel`, `L-Angle`, `Box`) | `MechanicalToolkit/Commands/Commands.cs` |
| `GUSSET_PLATE` | Tạo bản mã gân tăng cứng | `MechanicalToolkit/Commands/Commands.cs` |
| `PIPE_GEN` | Dựng đoạn ống thép tiêu chuẩn `DN` / `SCH40` | `MechanicalToolkit/Commands/Commands.cs` |
| `ELBOW_GEN` | Dựng co nối ống 90°/45° theo chuẩn `DN` | `MechanicalToolkit/Commands/Commands.cs` |
| `PIPE_ROUTE` | Dựng tuyến đường ống công nghiệp liên tục qua các điểm | `MechanicalToolkit/Commands/PipeRouteCommands.cs` |

---

## 4. Cụm Băng tải, Truyền động, Khí nén & Điều khiển (`MechanicalToolkit`)

| Lệnh | Mô tả chức năng | Nguồn |
| :--- | :--- | :--- |
| `CONVEYOR_ASSY` | Lắp ghép cụm máy băng tải hoàn chỉnh (tự khớp 4 thanh khung hoặc đặt tại điểm gốc) | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `GEAR_GEN` | Dựng bánh răng trụ | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `PULLEY_GEN` | Dựng puly + dây đai truyền động | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `SPROCKET_GEN` | Dựng nhông + xích truyền động | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `COUPLING_GEN` | Dựng khớp nối trục | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `GEARBOX_GEN` | Dựng hộp giảm tốc | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `RAIL_GEN` | Dựng thanh trượt tuyến tính (Linear Rail + Block) | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `BALLSCREW_GEN` | Dựng bộ vít me bi + đai ốc | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `BEARING_GEN` | Chèn ổ bi `62xx` hoặc gối đỡ `UCP` (tự gợi ý cỡ theo trục cha) | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `KEY_GEN` | Tạo then bằng `DIN 6885-1` | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `CIRCLIP_GEN` | Tạo vòng phe hãm trục `DIN 471` / lỗ `DIN 472` | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `CYLINDER_GEN` | Dựng xi-lanh khí nén | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `VALVE_GEN` | Dựng van điện từ khí nén | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `FRL_GEN` | Dựng bộ lọc - điều áp - tra dầu khí nén (FRL) | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `MOTOR_GEN` | Dựng động cơ AC 3 pha, Stepper NEMA, AC Servo (có Preview + xoay/lật mặt) | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `SENSOR_GEN` | Gá cảm biến tiệm cận `M12/M18` hoặc công tắc hành trình lên dầm (có Preview) | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `CONTROLBOX_GEN` | Dựng hộp nút nhấn `Start/Stop/E-Stop` hoặc tủ điện điều khiển | `MechanicalToolkit/Commands/ComponentCommands.cs` |

---

## 5. Lắp ghép, Sửa đổi, Thư viện Vendor & Quản lý Thay đổi (`MechanicalToolkit`)

| Lệnh | Mô tả chức năng | Nguồn |
| :--- | :--- | :--- |
| `MATE` | Ràng buộc lắp ghép mặt phẳng (`MatPhang`) hoặc đồng trục (`DongTruc`) | `MechanicalToolkit/Commands/AssemblyCommands.cs` |
| `MIRROR_ASSY` | Lấy đối xứng cụm chi tiết kèm giữ liên kết | `MechanicalToolkit/Commands/AssemblyCommands.cs` |
| `PART_ARRAY` | Nhân bản cụm chi tiết theo mảng tròn (Polar) hoặc chữ nhật (Rectangular) | `MechanicalToolkit/Commands/AssemblyCommands.cs` |
| `EDIT_PART_PARAMS` | Sửa trực tiếp tham số cấu kiện đã dựng | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `PART_REPLACE` | Thay thế quy cách hàng loạt (khung, bu lông...) | `MechanicalToolkit/Commands/ReplaceCommands.cs` |
| `PART_UPDATE` | Kiểm tra và cập nhật các cấu kiện con bị `IsDirty` | `MechanicalToolkit/Commands/UpdateCommands.cs` |
| `PART_IMPORT_STEP` | Nhập file STEP linh kiện hãng ngoài và gắn metadata | `MechanicalToolkit/Commands/VendorCommands.cs` |
| `PART_TAG_VENDOR` | Gắn mã nhà cung cấp (Vendor/Model) cho chi tiết đang có | `MechanicalToolkit/Commands/VendorCommands.cs` |
| `PART_LIBRARY` | Mở thư viện linh kiện tiêu chuẩn / hãng ngoài | `MechanicalToolkit/Commands/VendorLibraryCommands.cs` |
| `BOM_SNAPSHOT` | Lưu ảnh chụp bảng BOM tại thời điểm hiện tại | `MechanicalToolkit/Commands/ChangeManagementCommands.cs` |
| `BOM_COMPARE` | So sánh sự thay đổi vật tư giữa bản vẽ hiện tại và Snapshot | `MechanicalToolkit/Commands/ChangeManagementCommands.cs` |
| `PART_RELEASE` | Khóa / mở khóa trạng thái phát hành cụm chi tiết | `MechanicalToolkit/Commands/ChangeManagementCommands.cs` |

---

## 6. Tính toán Kỹ thuật & Kiểm tra An toàn / Chất lượng (`MechanicalToolkit`)

| Lệnh | Mô tả chức năng | Nguồn |
| :--- | :--- | :--- |
| `CALC_MOTOR` | Tính chọn công suất & mô-men motor cho Băng tải / Vít me bi / Bàn xoay | `MechanicalToolkit/Commands/DesignCalculationCommands.cs` |
| `CALC_BEARING` | Tính tuổi thọ ổ bi theo tải trọng và số vòng quay | `MechanicalToolkit/Commands/DesignCalculationCommands.cs` |
| `CALC_BOLT` | Tính kiểm tra bền kéo/cắt bu lông liên kết | `MechanicalToolkit/Commands/DesignCalculationCommands.cs` |
| `CALC_SHAFT` | Tính đường kính trục sơ bộ theo mô-men xoắn/uốn | `MechanicalToolkit/Commands/DesignCalculationCommands.cs` |
| `CALC_CYLINDER` | Tính chọn đường kính xi-lanh khí nén theo lực đẩy & áp suất | `MechanicalToolkit/Commands/DesignCalculationCommands.cs` |
| `CALC_WELD` | Tính kiểm tra bền mối hàn góc/đối đầu | `MechanicalToolkit/Commands/DesignCalculationCommands.cs` |
| `FIT_ASSIGN` | Gán kiểu lắp dung sai `ISO 286` (H7/g6, H7/p6...) lên bản vẽ | `MechanicalToolkit/Commands/EngineeringCommands.cs` |
| `TOL_FIT_CHECK` | Tra nhanh dung sai lắp ghép `ISO 286` & cộng dồn dung sai | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `BEAM_CHECK` | Kiểm tra độ võng & ứng suất dầm khung | `MechanicalToolkit/Commands/EngineeringCommands.cs` |
| `CLASH_CHECK` | Quét phát hiện va chạm giữa các khối 3D Solid | `MechanicalToolkit/Commands/EngineeringCommands.cs` |
| `GUARD_CHECK` | Kiểm tra khoảng cách an toàn hàng rào/tấm che máy | `MechanicalToolkit/Commands/SafetyCommands.cs` |
| `SWEEP_ENVELOPE` | Tạo bao hình quét chuyển động (tịnh tiến / quay) để kiểm tra va chạm | `MechanicalToolkit/Commands/SafetyCommands.cs` |
| `DRAWING_CHECK` | Kiểm tra lỗi bản vẽ (nét trùng, biên dạng hở, sai layer) | `MechanicalToolkit/Commands/Commands.cs` |

---

## 7. Bản vẽ 2D, Ghi chú & Xuất Xưởng (`MechanicalToolkit`)

| Lệnh | Mô tả chức năng | Nguồn |
| :--- | :--- | :--- |
| `ISO_LAYERS` | Khởi tạo bộ layer cơ khí chuẩn ISO | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `TITLE_BLOCK` | Chèn khung tên bản vẽ chuẩn `A0–A4` | `MechanicalToolkit/Commands/ComponentCommands.cs` |
| `DRAWING_VIEWS` | Xuất hình chiếu 2D (Bằng, Đứng, Cạnh, Trục đo) từ mô hình 3D | `MechanicalToolkit/Commands/DraftingCommands.cs` |
| `DETAIL_SHEET` | Tạo trang bản vẽ chi tiết tự động | `MechanicalToolkit/Commands/DraftingCommands.cs` |
| `FLAT_DIM` | Tự động ghi kích thước tổng & kích thước lỗ trên phôi phẳng | `MechanicalToolkit/Commands/ManufacturingDrawingCommands.cs` |
| `AUTO_CENTERLINE` | Vẽ đường tâm chữ thập cho đường tròn/cung tròn | `MechanicalToolkit/Commands/Commands.cs` |
| `AUTO_DIM` | Ghi kích thước tự động cho biên dạng hình học | `MechanicalToolkit/Commands/Commands.cs` |
| `AUTO_BALLOON` | Đánh số bóng bay (Balloon) khớp bảng kê BOM | `MechanicalToolkit/Commands/DraftingCommands.cs` |
| `HOLE_CHART` | Xuất bảng tọa độ & đường kính lỗ gia công | `MechanicalToolkit/Commands/ManufacturingDrawingCommands.cs` |
| `WELD_SYMBOL` | Chèn ký hiệu mối hàn tiêu chuẩn | `MechanicalToolkit/Commands/Commands.cs` |
| `PART_NUMBER` | Đánh số thứ tự/mã chi tiết tự động trên bản vẽ | `MechanicalToolkit/Commands/ManufacturingDrawingCommands.cs` |
| `FRAME_CUT_SHEET` | Xuất phiếu cắt thanh khung (chiều dài cắt, góc cắt, số lượng) | `MechanicalToolkit/Commands/ManufacturingDrawingCommands.cs` |
| `REV_ADD` | Thêm dòng lịch sử sửa đổi bản vẽ (Revision) | `MechanicalToolkit/Commands/DrawingSetCommands.cs` |
| `REV_TABLE` | Chèn/cập nhật bảng Revision lên bản vẽ | `MechanicalToolkit/Commands/DrawingSetCommands.cs` |
| `PLOT_SET` | Thiết lập in hàng loạt bộ bản vẽ | `MechanicalToolkit/Commands/DrawingSetCommands.cs` |
| `MACHINE_BOM` | Gom nhóm vật tư chuẩn xưởng → chèn `Table` CAD + xuất file `.csv`/Excel | `MechanicalToolkit/Commands/ProductionCommands.cs` |
| `CUT_OPTIMIZE` | Tối ưu hóa cắt thép hộp/nhôm vào cây 6m, tính tỷ lệ hao hụt & phôi dư | `MechanicalToolkit/Commands/ProductionCommands.cs` |
| `MASS_CALC` | Tính tổng khối lượng (kg) và tọa độ trọng tâm (`CG`) cụm máy | `MechanicalToolkit/Commands/ProductionCommands.cs` |
| `MACHINE_QUOTE` | Tính báo giá gia công + vật tư nhanh từ mô hình máy | `MechanicalToolkit/Commands/QuoteCommands.cs` |
| `DXF_EXPORT` | Xuất file `.dxf` sạch cho gia công CNC/Laser | `MechanicalToolkit/Commands/Commands.cs` |
| `BATCH_PURGE` | Dọn dẹp rác (Purge) hàng loạt block/layer/style thừa | `MechanicalToolkit/Commands/Commands.cs` |

---

## 8. Kim loại tấm & Cắt Laser (`SheetMetalLaser`)

| Lệnh | Mô tả chức năng | Nguồn |
| :--- | :--- | :--- |
| `LASER_APP` | Mở bảng Xếp phôi & Báo giá Laser Fiber | `SheetMetalLaser/Commands/Commands.cs` |
| `LASER_CLEAN` | Dọn nét trùng, nối polyline khép kín, tách biên dạng ngoài và lỗ trong | `SheetMetalLaser/Commands/Commands.cs` |
| `LASER_UNFOLD` | Trải phẳng chi tiết chấn 2D theo `DIN 6935` / `K-factor` | `SheetMetalLaser/Commands/Commands.cs` |
| `LASER_NEST` | Xếp phôi 2D tự động lên khổ tôn chuẩn | `SheetMetalLaser/Commands/Commands.cs` |
| `LASER_DXF_EXPORT` | Xuất DXF sạch phân lớp cắt/chấn cho máy cắt Laser | `SheetMetalLaser/Commands/DxfExportCommands.cs` |
| `SHEET_UNFOLD3D` | Trải phẳng trực tiếp chi tiết tôn chấn 3D Solid thành phôi 2D | `SheetMetalLaser/Commands/SheetMetal3DCommands.cs` |
| `BEND_CHECK` | Kiểm tra khả năng chấn (khuôn V, lực chấn, `Rmin` theo vật liệu, khoảng cách lỗ) | `SheetMetalLaser/Commands/SheetMetal3DCommands.cs` |

---

## 9. Scan-to-CAD (`MeshToSolid`)

| Lệnh | Mô tả chức năng | Nguồn |
| :--- | :--- | :--- |
| `SCAN2CAD` | Mở bảng công cụ Scan-to-CAD | `MeshToSolid/Commands/Commands.cs` |
| `MESHTOSOLID` | Chuyển đổi lưới quét STL / SubDMesh thành khối `AcDb3dSolid` | `MeshToSolid/Commands/Commands.cs` |
| `MESH_FITPRIMITIVES` | Nhận diện và fit mặt trụ, tâm lỗ khoan từ dữ liệu lưới scan | `MeshToSolid/Commands/Commands.cs` |

---

## 10. Bồn bể Áp lực & Silo (`PressureVessel`)

| Lệnh | Mô tả chức năng | Nguồn |
| :--- | :--- | :--- |
| `VESSEL_APP` | Mở giao diện thiết kế bồn áp lực / Silo (ASME VIII / TCVN 8366) | `PressureVessel/Commands/Commands.cs` |
| `VESSEL_PANEL` | Mở bảng điều khiển Palette thiết kế bồn bể | `PressureVessel/Commands/Commands.cs` |
| `VESSEL_GEN3D` | Dựng nhanh mô hình 3D bồn bể + chỏm + nozzle + xuất BOM | `PressureVessel/Commands/Commands.cs` |
