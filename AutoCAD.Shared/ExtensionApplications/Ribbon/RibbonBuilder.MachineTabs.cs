using Autodesk.Windows;

namespace AutoCAD.Shared.Utils
{
    public static partial class RibbonBuilder
    {
        private static void AddMachineFrameTab(RibbonControl ribbon)
        {
            var tab = new RibbonTab
            {
                Title = "Khung máy",
                Id = TabMachineFrameId,
                IsActive = true
            };
            ribbon.Tabs.Add(tab);

            tab.Panels.Add(BuildPanel(
                "PANEL_MF_BRACKET", "Móng · Chân · Bản mã",
                null,
                new[]
                {
                    SmallBtn("Grid chân & Bolt", "GRID_FOOT_BOLT", RibbonIconHelper.IcoFoot16(), "Tạo lưới chân đế & bu lông móng theo hàng x cột"),
                    SmallBtn("Chân máy", "MF_CHAN_MAY", RibbonIconHelper.IcoFoot16(), "Chân máy tăng chỉnh độ cao"),
                    SmallBtn("Bản mã", "MF_BAN_MA", RibbonIconHelper.IcoPlate16(), "Bản mã liên kết chân / khung")
                },
                new[]
                {
                    SmallBtn("Bánh xe", "MF_BANH_XE", RibbonIconHelper.IcoGear16(), "Bánh xe chịu tải"),
                    SmallBtn("Giá đỡ", "MF_GIA_DO", RibbonIconHelper.IcoSteel16(), "Giá đỡ L-Bracket có gân tăng cứng"),
                    SmallBtn("Nối thanh khung", "CONNECT_MEMBERS", RibbonIconHelper.IcoBoxSteel16(), "Quét chọn chân/bolt hoặc pick điểm Snap để tự động nối thanh dầm")
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_MF_STEEL", "Thép hộp & Khung",
                LargeBtn("Khung 3D", "FRAME_GEN", RibbonIconHelper.IcoFrame32(),
                    "Dựng nhanh nguyên khung máy 3D kèm chân đế & mặt bàn"),
                new[]
                {
                    SmallBtn("Thép hộp", "MF_THEP_HOP", RibbonIconHelper.IcoBoxSteel16(), "Thép hộp khung máy SHS/RHS"),
                    SmallBtn("Thép tấm", "MF_THEP_TAM", RibbonIconHelper.IcoPlate16(), "Thép tấm / Vách khung"),
                    SmallBtn("Cắt 45°", "MF_CAT_VAT_45", RibbonIconHelper.IcoUnfold16(), "Thép hộp cắt vát 45° (Miter)")
                },
                new[]
                {
                    SmallBtn("Hàn khung", "MF_HAN_KHUNG", RibbonIconHelper.IcoWeld16(), "Ký hiệu mối hàn khung"),
                    SmallBtn("AI Tạo Khung", "AI_FRAME", RibbonIconHelper.IcoAi16(), "Nhập mô tả tiếng Việt để tự dựng khung máy 3D")
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_MF_ALU", "Nhôm định hình",
                null,
                new[]
                {
                    SmallBtn("Nhôm T-Slot", "MF_NHOM_PROFILE", RibbonIconHelper.IcoAlu16(), "Thanh nhôm định hình T-Slot 2020 / 3030 / 4040 / 4080"),
                    SmallBtn("Ke góc", "MF_KE_GOC_NHOM", RibbonIconHelper.IcoPlate16(), "Ke góc nhôm L-Bracket"),
                    SmallBtn("T-Nut", "MF_RANH_T_NUT", RibbonIconHelper.IcoBolt16(), "T-Nut & Bulong rãnh nhôm")
                },
                new[]
                {
                    SmallBtn("Nắp bít", "MF_NAP_BIT_NHOM", RibbonIconHelper.IcoBoxSteel16(), "Nắp bít đầu thanh nhôm")
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_MF_GUARD", "Tấm che bảo vệ",
                null,
                new[]
                {
                    SmallBtn("Tấm che", "MF_TAM_CHE", RibbonIconHelper.IcoGuard16(), "Tấm che bảo vệ khung máy"),
                    SmallBtn("Kính che", "MF_KINH_CHE", RibbonIconHelper.IcoBoxSteel16(), "Cửa sổ kính quan sát Polycarbonate/Mica"),
                    SmallBtn("Lưới che", "MF_LUOI_BAO_VE", RibbonIconHelper.IcoNest16(), "Lưới bảo vệ (Mesh Guard)")
                },
                new[]
                {
                    SmallBtn("Bản lề/Khóa", "MF_BAN_LE_KHOA", RibbonIconHelper.IcoBolt16(), "Bản lề & khóa cửa che")
                }));
        }

        // ========================================================
        // TAB 4: TRUYỀN ĐỘNG & BOM
        // ========================================================
        private static void AddTransmissionTab(RibbonControl ribbon)
        {
            var tab = new RibbonTab
            {
                Title = "Truyền động & BOM",
                Id = TabTransmissionId
            };
            ribbon.Tabs.Add(tab);

            tab.Panels.Add(BuildPanel(
                "PANEL_TR_DRIVE", "Truyền động",
                null,
                new[]
                {
                    SmallBtn("Bánh răng", "GEAR_GEN", RibbonIconHelper.IcoGear16(), "Bánh răng trụ răng thẳng (Module, số răng Z)"),
                    SmallBtn("Puly & Đai", "PULLEY_GEN", RibbonIconHelper.IcoFlange16(), "Cặp Puly & Dây đai"),
                    SmallBtn("Đĩa xích", "SPROCKET_GEN", RibbonIconHelper.IcoGear16(), "Đĩa xích ANSI #35–#60")
                },
                new[]
                {
                    SmallBtn("Khớp nối", "COUPLING_GEN", RibbonIconHelper.IcoShaft16(), "Khớp nối trục"),
                    SmallBtn("Giảm tốc", "GEARBOX_GEN", RibbonIconHelper.IcoBolt16(), "Hộp giảm tốc")
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_TR_LINEAR", "Dẫn hướng & Ổ bi",
                null,
                new[]
                {
                    SmallBtn("Ray trượt", "RAIL_GEN", RibbonIconHelper.IcoRail16(), "Ray trượt tuyến tính & con trượt HGR15–HGR30"),
                    SmallBtn("Vít me bi", "BALLSCREW_GEN", RibbonIconHelper.IcoShaft16(), "Vít me bi SFU, đai ốc & gối đỡ BK/BF"),
                    SmallBtn("Vòng bi", "BEARING_GEN", RibbonIconHelper.IcoFlange16(), "Gối đỡ vòng bi UCP / Vòng bi 6200")
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_TR_PNEU", "Khí nén",
                null,
                new[]
                {
                    SmallBtn("Xi lanh", "CYLINDER_GEN", RibbonIconHelper.IcoPneumatic16(), "Xi lanh khí nén / thủy lực theo Stroke"),
                    SmallBtn("Van 5/2", "VALVE_GEN", RibbonIconHelper.IcoBoxSteel16(), "Van điện từ 5/2"),
                    SmallBtn("Bộ FRL", "FRL_GEN", RibbonIconHelper.IcoPipe16(), "Bộ lọc điều áp khí nén FRL")
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_TR_MOTOR", "Động cơ & Điện",
                null,
                new[]
                {
                    SmallBtn("Động cơ", "MOTOR_GEN", RibbonIconHelper.IcoMotor16(), "Motor AC 3 pha / Stepper NEMA 17–34 / AC Servo"),
                    SmallBtn("Cảm biến", "SENSOR_GEN", RibbonIconHelper.IcoBolt16(), "Cảm biến tiệm cận M12/M18 & Công tắc hành trình"),
                    SmallBtn("Tủ điều khiển", "CONTROLBOX_GEN", RibbonIconHelper.IcoPlate16(), "Module PLC & Hộp nút nhấn Start/Stop/E-Stop")
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_TR_ASSY", "Lắp ghép & BOM",
                null,
                new[]
                {
                    SmallBtn("Vòng phe", "CIRCLIP_GEN", RibbonIconHelper.IcoFlange16(), "Vòng phe trục DIN 471 / phe lỗ DIN 472"),
                    SmallBtn("Then & Chốt", "KEY_GEN", RibbonIconHelper.IcoShaft16(), "Then bằng DIN 6885 & Chốt định vị")
                },
                new[]
                {
                    SmallBtn("Băng tải", "CONVEYOR_ASSY", RibbonIconHelper.IcoFrame16(), "Lắp ghép hoàn chỉnh cụm Máy Băng Tải từ 6 nhóm linh kiện"),
                    SmallBtn("Bảng BOM", "MACHINE_BOM", RibbonIconHelper.IcoBom16(), "Quét toàn bộ linh kiện trên bản vẽ, chèn bảng BOM AutoCAD & xuất CSV")
                }));
        }

        // ========================================================
        // TAB 5: HỆ THỐNG & 3D
        // ========================================================
        private static void AddSystem3dTab(RibbonControl ribbon)
        {
            var tab = new RibbonTab
            {
                Title = "Hệ thống & 3D",
                Id = TabSystem3dId
            };
            ribbon.Tabs.Add(tab);

            tab.Panels.Add(BuildPanel(
                "PANEL_SYS_CORE", "Hệ thống",
                null,
                new[]
                {
                    SmallBtn("MasterCAD", "MASTERCAD", RibbonIconHelper.IcoAi16(), "Mở bảng điều khiển MasterCAD"),
                    SmallBtn("AI WPF", "AIWPF", RibbonIconHelper.IcoAi16(), "Mở giao diện AI WPF"),
                    SmallBtn("Làm mới", "INITRIBBON", RibbonIconHelper.IcoPurge16(), "Làm mới lại toàn bộ Ribbon")
                },
                new[]
                {
                    SmallBtn("Shortcut", "MAKESHORTCUT", RibbonIconHelper.IcoDxf16(), "Tạo shortcut Desktop khởi chạy AutoCAD 2025")
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_SYS_3D", "3D & Bồn bể",
                null,
                new[]
                {
                    SmallBtn("Mesh → Solid", "MESHTOSOLID", RibbonIconHelper.IcoMesh3d16(), "Chuyển đổi Mesh sang khối Solid 3D"),
                    SmallBtn("Scan2CAD", "SCAN2CAD", RibbonIconHelper.IcoMesh3d16(), "Mở bảng Scan-to-CAD"),
                    SmallBtn("Fit Primitives", "MESH_FITPRIMITIVES", RibbonIconHelper.IcoMesh3d16(), "Nhận diện mặt phẳng & mặt trụ từ Mesh")
                },
                new[]
                {
                    SmallBtn("Vessel App", "VESSEL_APP", RibbonIconHelper.IcoPipe16(), "Mở ứng dụng thiết kế Bồn bể áp lực & Silo"),
                    SmallBtn("Vessel 3D", "VESSEL_GEN3D", RibbonIconHelper.IcoPipe16(), "Dựng nhanh bồn bể 3D Solid")
                }));
        }
    }
}
