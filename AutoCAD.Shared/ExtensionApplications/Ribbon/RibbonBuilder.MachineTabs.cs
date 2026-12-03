using AutoCAD.Shared.Localization;
using Autodesk.Windows;

namespace AutoCAD.Shared.Utils
{
    public static partial class RibbonBuilder
    {
        private static RibbonTab AddMachineFrameTab(RibbonControl ribbon)
        {
            var tab = new RibbonTab
            {
                Title = LocalizationService.Get("TabMachineFrame", "Khung máy"),
                Id = TabMachineFrameId
            };
            ribbon.Tabs.Add(tab);

            tab.Panels.Add(BuildPanel(
                "PANEL_MF_BRACKET", T("Móng · Chân · Bản mã", "Base · Feet · Plates"),
                null,
                new[]
                {
                    SmallBtn(T("Grid chân & Bolt", "Foot & Bolt Grid"), "GRID_FOOT_BOLT", RibbonIconHelper.IcoFoot16(), T("Tạo lưới chân đế & bu lông móng theo hàng x cột", "Create foot pad & anchor bolt grid")),
                    SmallBtn(T("Chân máy", "Leveling Foot"), "MF_CHAN_MAY", RibbonIconHelper.IcoFoot16(), T("Chân máy tăng chỉnh độ cao", "Adjustable leveling foot")),
                    SmallBtn(T("Bản mã", "Base Plate"), "MF_BAN_MA", RibbonIconHelper.IcoPlate16(), T("Bản mã liên kết chân / khung", "Gusset / base plate"))
                },
                new[]
                {
                    SmallBtn(T("Bánh xe", "Caster Wheel"), "MF_BANH_XE", RibbonIconHelper.IcoGear16(), T("Bánh xe chịu tải", "Heavy-duty caster wheel")),
                    SmallBtn(T("Giá đỡ", "L-Bracket"), "MF_GIA_DO", RibbonIconHelper.IcoSteel16(), T("Giá đỡ L-Bracket có gân tăng cứng", "Ribbed L-bracket support")),
                    SmallBtn(T("Nối thanh khung", "Connect Beams"), "CONNECT_MEMBERS", RibbonIconHelper.IcoBoxSteel16(), T("Quét chọn chân/bolt hoặc pick điểm Snap để tự động nối thanh dầm", "Connect selected feet/nodes with frame members"))
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_MF_STEEL", T("Thép hộp & Khung", "Steel Tube & Frame"),
                LargeBtn(T("Khung 3D", "3D Frame"), "FRAME_GEN", RibbonIconHelper.IcoFrame32(),
                    T("Dựng khung hộp 3D (nhôm định hình / thép hộp SHS-RHS), tính chiều dài cắt Butt hoặc Miter 45°, giằng giữa, chân tăng chỉnh", "3D box frame (alu / SHS-RHS) with cut lengths, butt or 45° miter, mid braces, feet")),
                new[]
                {
                    SmallBtn(T("Thép hộp", "Box Tube"), "MF_THEP_HOP", RibbonIconHelper.IcoBoxSteel16(), T("Thép hộp khung máy SHS/RHS", "SHS/RHS box steel tube")),
                    SmallBtn(T("Thép tấm", "Steel Plate"), "MF_THEP_TAM", RibbonIconHelper.IcoPlate16(), T("Thép tấm / Vách khung", "Steel plate / frame panel")),
                    SmallBtn(T("Cắt 45°", "Miter 45°"), "MF_CAT_VAT_45", RibbonIconHelper.IcoUnfold16(), T("Thép hộp cắt vát 45° (Miter)", "45° mitered steel tube"))
                },
                new[]
                {
                    SmallBtn(T("Hàn khung", "Weld Symbol"), "MF_HAN_KHUNG", RibbonIconHelper.IcoWeld16(), T("Ký hiệu mối hàn khung", "Frame weld symbol")),
                    SmallBtn(T("Tối ưu cắt 6m", "Cut Optimizer"), "CUT_OPTIMIZE", RibbonIconHelper.IcoBom16(), T("Xếp các đoạn cần cắt vào cây phôi 6m (tính mạch cưa, bỏ đầu, dùng phôi dư trước) → phiếu cắt + Excel", "1D cutting-stock optimisation into 6m bars → cut list + Excel")),
                    SmallBtn(T("Lưới trục", "Axis Grid"), "AXIS_GRID", RibbonIconHelper.IcoFrame32(), T("Tạo hệ lưới trục 2D (1,2,3 / A,B,C) kèm kích thước nhịp & tổng", "Create 2D structural axis grid with bubbles & dimensions"))
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_MF_ALU", T("Nhôm định hình", "Aluminum Profile"),
                null,
                new[]
                {
                    SmallBtn(T("Nhôm T-Slot", "T-Slot Alu"), "MF_NHOM_PROFILE", RibbonIconHelper.IcoAlu16(), T("Thanh nhôm định hình T-Slot 2020 / 3030 / 4040 / 4080", "T-Slot aluminum extrusion 2020–4080")),
                    SmallBtn(T("Ke góc", "Corner Bracket"), "MF_KE_GOC_NHOM", RibbonIconHelper.IcoPlate16(), T("Ke góc nhôm L-Bracket", "Aluminum L-bracket")),
                    SmallBtn("T-Nut", "MF_RANH_T_NUT", RibbonIconHelper.IcoBolt16(), T("T-Nut & Bulong rãnh nhôm", "T-Nut & bolt assembly"))
                },
                new[]
                {
                    SmallBtn(T("Nắp bít", "End Cap"), "MF_NAP_BIT_NHOM", RibbonIconHelper.IcoBoxSteel16(), T("Nắp bít đầu thanh nhôm", "Aluminum profile end cap"))
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_MF_GUARD", T("Tấm che bảo vệ", "Safety Guards"),
                null,
                new[]
                {
                    SmallBtn(T("Tấm che", "Guard Panel"), "MF_TAM_CHE", RibbonIconHelper.IcoGuard16(), T("Tấm che bảo vệ khung máy", "Machine safety guard panel")),
                    SmallBtn(T("Kính che", "Safety Window"), "MF_KINH_CHE", RibbonIconHelper.IcoBoxSteel16(), T("Cửa sổ kính quan sát Polycarbonate/Mica", "Polycarbonate/Acrylic window")),
                    SmallBtn(T("Lưới che", "Wire Mesh"), "MF_LUOI_BAO_VE", RibbonIconHelper.IcoNest16(), T("Lưới bảo vệ (Mesh Guard)", "Safety wire mesh guard"))
                },
                new[]
                {
                    SmallBtn(T("Bản lề/Khóa", "Hinge/Latch"), "MF_BAN_LE_KHOA", RibbonIconHelper.IcoBolt16(), T("Bản lề & khóa cửa che", "Door hinge & latch"))
                }));

            return tab;
        }

        // ========================================================
        // TAB 4: TRUYỀN ĐỘNG & BOM
        // ========================================================
        private static void AddTransmissionTab(RibbonControl ribbon)
        {
            var tab = new RibbonTab
            {
                Title = LocalizationService.Get("TabTransmission", "Truyền động & BOM"),
                Id = TabTransmissionId
            };
            ribbon.Tabs.Add(tab);

            tab.Panels.Add(BuildPanel(
                "PANEL_TR_DRIVE", T("Truyền động", "Power Drive"),
                null,
                new[]
                {
                    SmallBtn(T("Bánh răng", "Spur Gear"), "GEAR_GEN", RibbonIconHelper.IcoGear16(), T("Bánh răng trụ răng thẳng (Module, Z) — biên dạng răng minh họa cho bản vẽ lắp, KHÔNG dùng xuất DXF cắt", "Spur gear — illustrative tooth form for assembly drawings, NOT for cutting DXF")),
                    SmallBtn(T("Puly & Đai", "Pulley & Belt"), "PULLEY_GEN", RibbonIconHelper.IcoFlange16(), T("Cặp Puly & Dây đai", "Pulley & timing belt")),
                    SmallBtn(T("Đĩa xích", "Sprocket"), "SPROCKET_GEN", RibbonIconHelper.IcoGear16(), T("Đĩa xích ANSI #35–#60 — biên dạng răng minh họa, KHÔNG dùng xuất DXF cắt", "ANSI #35-#60 sprocket — illustrative teeth, NOT for cutting DXF"))
                },
                new[]
                {
                    SmallBtn(T("Khớp nối", "Coupling"), "COUPLING_GEN", RibbonIconHelper.IcoShaft16(), T("Khớp nối trục", "Shaft coupling")),
                    SmallBtn(T("Giảm tốc", "Gearbox"), "GEARBOX_GEN", RibbonIconHelper.IcoBolt16(), T("Hộp giảm tốc", "Gear reducer"))
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_TR_LINEAR", T("Dẫn hướng & Ổ bi", "Linear & Bearing"),
                null,
                new[]
                {
                    SmallBtn(T("Ray trượt", "Linear Rail"), "RAIL_GEN", RibbonIconHelper.IcoRail16(), T("Ray trượt tuyến tính & con trượt HGR15–HGR30", "Linear guide rail HGR15-HGR30")),
                    SmallBtn(T("Vít me bi", "Ballscrew"), "BALLSCREW_GEN", RibbonIconHelper.IcoShaft16(), T("Vít me bi SFU, đai ốc & gối đỡ BK/BF", "Ballscrew SFU & BK/BF blocks")),
                    SmallBtn(T("Vòng bi", "Bearing"), "BEARING_GEN", RibbonIconHelper.IcoFlange16(), T("Gối đỡ vòng bi UCP / Vòng bi 6200", "Pillow block UCP / 6200 bearing"))
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_TR_PNEU", T("Khí nén", "Pneumatics"),
                null,
                new[]
                {
                    SmallBtn(T("Xi lanh", "Cylinder"), "CYLINDER_GEN", RibbonIconHelper.IcoPneumatic16(), T("Xi lanh khí nén / thủy lực theo Stroke", "Pneumatic / hydraulic cylinder")),
                    SmallBtn(T("Van 5/2", "5/2 Valve"), "VALVE_GEN", RibbonIconHelper.IcoBoxSteel16(), T("Van điện từ 5/2", "5/2 solenoid valve")),
                    SmallBtn(T("Bộ FRL", "FRL Unit"), "FRL_GEN", RibbonIconHelper.IcoPipe16(), T("Bộ lọc điều áp khí nén FRL", "Air FRL unit"))
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_TR_MOTOR", T("Động cơ & Điện", "Motors & Control"),
                null,
                new[]
                {
                    SmallBtn(T("Động cơ", "Motor"), "MOTOR_GEN", RibbonIconHelper.IcoMotor16(), T("Motor AC 3 pha / Stepper NEMA 17–34 / AC Servo", "3-phase AC / Stepper / Servo motor")),
                    SmallBtn(T("Cảm biến", "Sensor"), "SENSOR_GEN", RibbonIconHelper.IcoBolt16(), T("Cảm biến tiệm cận M12/M18 & Công tắc hành trình", "Proximity / limit sensor")),
                    SmallBtn(T("Tủ điều khiển", "Control Box"), "CONTROLBOX_GEN", RibbonIconHelper.IcoPlate16(), T("Module PLC & Hộp nút nhấn Start/Stop/E-Stop", "PLC & Pushbutton box"))
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_TR_ASSY", T("Lắp ghép & BOM", "Assembly & BOM"),
                null,
                new[]
                {
                    SmallBtn(T("Vòng phe", "Circlip"), "CIRCLIP_GEN", RibbonIconHelper.IcoFlange16(), T("Vòng phe trục DIN 471 / phe lỗ DIN 472", "DIN 471/472 retaining ring")),
                    SmallBtn(T("Then & Chốt", "Key & Pin"), "KEY_GEN", RibbonIconHelper.IcoShaft16(), T("Then bằng DIN 6885 & Chốt định vị", "DIN 6885 key & dowel pin"))
                },
                new[]
                {
                    SmallBtn(T("Băng tải", "Conveyor"), "CONVEYOR_ASSY", RibbonIconHelper.IcoFrame16(), T("Lắp ghép hoàn chỉnh cụm Máy Băng Tải từ 6 nhóm linh kiện", "Full conveyor assembly")),
                    SmallBtn(T("Bảng BOM", "BOM Table"), "MACHINE_BOM", RibbonIconHelper.IcoBom16(), T("BOM chuẩn xưởng (gia công / mua ngoài, chiều dài cắt, khối lượng) + phiếu cắt thanh + tổng hợp mua → bảng bản vẽ & Excel", "Shop BOM + bar cut list + purchase summary → drawing table & Excel")),
                    SmallBtn(T("Báo giá máy", "Machine Quote"), "MACHINE_QUOTE", RibbonIconHelper.IcoChart16(), T("Báo giá từ BOM + bảng giá xưởng (price-list.json): vật tư, hàng mua, công cắt/hàn/sơn, lắp ráp, quản lý, lợi nhuận, VAT → Excel", "Quote from BOM + shop price list → Excel"))
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_TR_ASSY", T("Lắp ráp", "Assembly"),
                null,
                new[]
                {
                    SmallBtn(T("Gá lắp", "Mate"), "MATE", RibbonIconHelper.IcoFrame16(), T("Áp mặt vào mặt (3 điểm) hoặc đồng trục (2 tâm), khe hở/dời dọc trục; chi tiết con đi theo; gắn làm con của chi tiết đích", "Face-to-face or coaxial placement")),
                    SmallBtn(T("Đối xứng cụm", "Mirror Assembly"), "MIRROR_ASSY", RibbonIconHelper.IcoCenter16(), T("Đối xứng cả cụm, cấp mã mới, bu lông vẫn ren phải, chi tiết gia công đánh dấu (ĐX) trong BOM", "Mirror assembly keeping right-hand threads")),
                    SmallBtn(T("Mảng cụm", "Pattern"), "PART_ARRAY", RibbonIconHelper.IcoBolt16(), T("Mảng tròn trên bích / chữ nhật trên tấm: lỗ được khoan thật vào tấm, bu lông đi kèm, mã mới", "Polar/rectangular pattern with real holes"))
                },
                new[]
                {
                    SmallBtn(T("Phát hành / khoá", "Release"), "PART_RELEASE", RibbonIconHelper.IcoCheck16(), T("Khoá cụm đã phát hành cho xưởng (chặn dời/xoay/cập nhật) + lưu ảnh chụp BOM; MoKhoa để sửa", "Lock released assembly + BOM snapshot")),
                    SmallBtn(T("Chụp BOM", "BOM Snapshot"), "BOM_SNAPSHOT", RibbonIconHelper.IcoBom16(), T("Lưu BOM hiện tại vào bản vẽ để so sánh khi sửa đổi", "Store BOM snapshot in drawing")),
                    SmallBtn(T("So sánh BOM", "BOM Compare"), "BOM_COMPARE", RibbonIconHelper.IcoChart16(), T("So BOM hiện tại với ảnh chụp/phiên bản DWG cũ: thêm, bỏ, đổi SL, đổi quy cách → Excel cho mua hàng", "Compare BOM versions"))
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_TR_SAFETY", T("An toàn máy", "Machine Safety"),
                null,
                new[]
                {
                    SmallBtn(T("Tấm che ISO 13857", "Guard Distance"), "GUARD_CHECK", RibbonIconHelper.IcoGuard16(), T("Khoảng cách an toàn qua lỗ lưới/khe/tôn đột lỗ theo ISO 13857 bảng 4; đo trên bản vẽ; lỗ lớn nhất cho phép", "ISO 13857 safety distance through openings")),
                    SmallBtn(T("Vùng quét", "Sweep Envelope"), "SWEEP_ENVELOPE", RibbonIconHelper.IcoCheck16(), T("Dựng vùng quét của xi lanh/cánh tay quay (tịnh tiến hoặc quay) và báo chi tiết nằm trong vùng quét", "Swept volume of moving parts + clash"))
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_TR_PARTS", T("Cấu kiện & Cập nhật", "Parts & Update"),
                LargeBtn(T("Cây cấu kiện", "Part Tree"), "PART_BROWSER", RibbonIconHelper.IcoMech32(),
                    T("Palette cây Cụm → Chi tiết: chi tiết cần cập nhật (⚠), cảnh báo, chọn & zoom, cô lập cụm, BOM cụm", "Assembly tree palette: dirty parts, warnings, select & zoom, isolate, BOM per assembly")),
                new[]
                {
                    SmallBtn(T("Cập nhật theo cha", "Update"), "PART_UPDATE", RibbonIconHelper.IcoCheck16(), T("Chi tiết con đi theo cấu kiện cha đã dời/xoay; bu lông tính lại theo lỗ", "Children follow moved parent; bolts re-planned from holes")),
                    SmallBtn(T("Thay quy cách", "Replace Spec"), "PART_REPLACE", RibbonIconHelper.IcoBolt16(), T("Đổi cỡ bu lông hàng loạt, đổi quy cách thanh cả khung (giữ vị trí & mã cấu kiện)", "Bulk bolt resize, whole-frame profile change")),
                    SmallBtn(T("Viền cần cập nhật", "Show Dirty"), "PART_DIRTY_SHOW", RibbonIconHelper.IcoCheck16(), T("Bật/tắt viền đỏ quanh chi tiết cần cập nhật", "Toggle red outline on parts needing update"))
                },
                new[]
                {
                    SmallBtn(T("Sao chép cụm", "Copy Assembly"), "PART_COPY", RibbonIconHelper.IcoFrame16(), T("Sao chép cả cụm và cấp lại toàn bộ mã cấu kiện/mã cụm (COPY thường làm trùng mã → BOM rối)", "Copy assembly with fresh part/assembly IDs")),
                    SmallBtn(T("Nhập STEP NCC", "Import STEP"), "PART_IMPORT_STEP", RibbonIconHelper.IcoMesh3d16(), T("Nhập file STEP của nhà cung cấp rồi gắn thông tin hàng mua", "Import vendor STEP and tag as purchased")),
                    SmallBtn(T("Gắn hàng mua", "Tag Vendor"), "PART_TAG_VENDOR", RibbonIconHelper.IcoMotor16(), T("Gắn nhà cung cấp, mã hàng, khối lượng, đơn giá cho linh kiện mua ngoài (vào BOM & báo giá)", "Tag vendor, part number, mass, price"))
                },
                new[]
                {
                    SmallBtn(T("Khối lượng & CG", "Mass & CG"), "MASS_CALC", RibbonIconHelper.IcoChart16(), T("Khối lượng theo vật liệu từng chi tiết, trọng tâm, tải mỗi chân", "Per-material mass, CG, load per support")),
                    SmallBtn(T("In cây (dòng lệnh)", "Print Tree"), "PART_TREE", RibbonIconHelper.IcoChart16(), T("In cây cấu kiện, chi tiết mồ côi, PartId trùng ra dòng lệnh", "Print part tree to command line")),
                    SmallBtn(T("Thư viện NCC", "Vendor Library"), "PART_LIBRARY", RibbonIconHelper.IcoPneumatic16(), T("Chèn linh kiện mua ngoài theo mã hàng (Airtac SC, Hiwin HG, chân, bánh xe + thư viện công ty vendor-catalog.json) — đủ NCC/khối lượng/giá cho BOM", "Insert vendor parts by part number"))
                }));
        }

        // ========================================================
        // TAB 5: HỆ THỐNG & 3D
        // ========================================================
        private static void AddSystem3dTab(RibbonControl ribbon)
        {
            var tab = new RibbonTab
            {
                Title = LocalizationService.Get("TabSystem3D", "Hệ thống & 3D"),
                Id = TabSystem3dId
            };
            ribbon.Tabs.Add(tab);

            tab.Panels.Add(BuildPanel(
                "PANEL_SYS_CORE", T("Hệ thống", "System"),
                null,
                new[]
                {
                    SmallBtn("MasterCAD", "MASTERCAD", RibbonIconHelper.IcoAi16(), T("Mở bảng điều khiển MasterCAD", "Open MasterCAD Palette")),
                    SmallBtn(T("Làm mới", "Refresh"), "INITRIBBON", RibbonIconHelper.IcoPurge16(), T("Làm mới lại toàn bộ Ribbon", "Rebuild all Ribbon tabs")),
                    SmallBtn(T("Hỏi nhanh thông số", "Quick Params"), "PARAM_MODE", RibbonIconHelper.IcoCheck16(), T("Bật/tắt: lệnh đã có thông số lần trước hỏi [LanTruoc/HopThoai] — Enter để chạy ngay", "Toggle reuse-last-parameters prompt"))
                },
                new[]
                {
                    SmallBtn("Shortcut", "MAKESHORTCUT", RibbonIconHelper.IcoDxf16(), T("Tạo shortcut Desktop khởi chạy AutoCAD nạp sẵn plugin", "Create Desktop shortcut")),
                    SmallBtn(T("Chuẩn layer", "Layer Standard"), "LAYER_STANDARD", RibbonIconHelper.IcoCheck16(), T("Áp chuẩn layer công ty (màu, kiểu nét, độ dày) từ layer-standard.json", "Apply company layer standard")),
                    SmallBtn(T("Cấu hình dự án", "Project Settings"), "PROJECT_SETTINGS", RibbonIconHelper.IcoCheck16(), T("Vật liệu, cấp bền bu lông, cây phôi, mạch cưa, giới hạn võng — lưu trong DWG, dùng làm mặc định cho các lệnh", "Project defaults stored in the DWG")),
                    SmallBtn(LocalizationService.Get("BtnLanguage", "Ngôn ngữ"), "CAD_LANG", RibbonIconHelper.IcoCheck16(),
                        T("Đổi ngôn ngữ giao diện Tiếng Việt / English (CAD_LANG)", "Switch UI language VI / EN (CAD_LANG)"))
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_SYS_3D", T("3D & Bồn bể", "3D & Vessels"),
                null,
                new[]
                {
                    SmallBtn("Mesh → Solid", "MESHTOSOLID", RibbonIconHelper.IcoMesh3d16(), T("Bảng Scan-to-CAD: dựng khối GẦN ĐÚNG (hộp bao + trụ/lỗ nhận diện). Lưới kín cần khối chính xác: dùng CONVTOSOLID của AutoCAD", "Scan-to-CAD: APPROXIMATE solid (bounding box + detected cylinders). For exact faceted solids use AutoCAD CONVTOSOLID")),
                    SmallBtn("Fit Primitives", "MESH_FITPRIMITIVES", RibbonIconHelper.IcoMesh3d16(), T("Nhận diện mặt phẳng, mặt trụ, tâm & trục lỗ từ Mesh (đo ngược)", "Detect planes, cylinders, hole centres & axes from mesh (reverse engineering)"))
                },
                new[]
                {
                    SmallBtn("Vessel App", "VESSEL_APP", RibbonIconHelper.IcoPipe16(), T("Mở ứng dụng thiết kế Bồn bể áp lực & Silo", "Open Pressure Vessel & Silo tab")),
                    SmallBtn("Vessel 3D", "VESSEL_GEN3D", RibbonIconHelper.IcoPipe16(), T("Dựng bồn bể 3D — chiều dày tính SƠ BỘ theo ASME VIII-1 (UG-27/UG-32), chưa gồm gia cường nozzle/áp suất ngoài", "3D vessel — PRELIMINARY ASME VIII-1 thickness (UG-27/32), excludes nozzle reinforcement/external pressure"))
                }));
        }

        private static string T(string vi, string en) => LocalizationService.T(vi, en);
    }
}
