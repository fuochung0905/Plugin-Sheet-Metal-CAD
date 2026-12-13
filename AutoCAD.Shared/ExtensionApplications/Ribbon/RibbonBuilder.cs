using System.Windows.Controls;
using System.Windows.Media;
using AutoCAD.Shared.Localization;
using Autodesk.Windows;

namespace AutoCAD.Shared.Utils
{
    public static partial class RibbonBuilder
    {
        private const string TabSheetMetalId = "TAB_AI_SHEETMETAL";
        private const string TabMechanicalId = "TAB_MECHANICAL_CAD";
        private const string TabMachineFrameId = "TAB_MACHINE_FRAME";
        private const string TabTransmissionId = "TAB_MACHINE_DRIVE";
        private const string TabSystem3dId = "TAB_SYSTEM_3D";

        private static readonly RibbonCommandHandler CommandHandler = new();

        public static void InitializeRibbon()
        {
            if (ComponentManager.Ribbon != null)
            {
                BuildAllRibbonTabs();
            }
            else
            {
                ComponentManager.ItemInitialized += ComponentManager_ItemInitialized;
            }
        }

        public static void BuildRibbonTabs() => BuildAllRibbonTabs();

        private static void ComponentManager_ItemInitialized(object? sender, RibbonItemEventArgs e)
        {
            if (ComponentManager.Ribbon != null)
            {
                ComponentManager.ItemInitialized -= ComponentManager_ItemInitialized;
                BuildAllRibbonTabs();
            }
        }

        public static void BuildAllRibbonTabs()
        {
            var ribbon = ComponentManager.Ribbon;
            if (ribbon == null) return;

            RemoveExistingTab(ribbon, "TAB_CAD_MASTER_2025");
            RemoveExistingTab(ribbon, "TAB_DEEPTECH_3D");
            RemoveExistingTab(ribbon, TabSheetMetalId);
            RemoveExistingTab(ribbon, TabMechanicalId);
            RemoveExistingTab(ribbon, TabMachineFrameId);
            RemoveExistingTab(ribbon, TabTransmissionId);
            RemoveExistingTab(ribbon, TabSystem3dId);

            // Theo trình tự làm máy: Khung → Chi tiết máy → Truyền động & BOM → Tôn & Laser → Hệ thống & 3D
            var activeTab = AddMachineFrameTab(ribbon);
            AddMechanicalTab(ribbon);
            AddTransmissionTab(ribbon);
            AddSheetMetalTab(ribbon);
            AddSystem3dTab(ribbon);
#if MYCAD
            AddModeling3dTab(ribbon);
#endif

            // Chỉ kích hoạt duy nhất tab Khung máy (tránh lỗi 2 tab cùng IsActive = true)
            foreach (var t in ribbon.Tabs)
            {
                t.IsActive = false;
            }
            ribbon.ActiveTab = activeTab;
        }

        private static void RemoveExistingTab(RibbonControl ribbon, string tabId)
        {
            var existing = ribbon.FindTab(tabId);
            if (existing != null) ribbon.Tabs.Remove(existing);
        }

        // ========================================================
        // TAB 1: AI SHEET METAL
        // ========================================================
        private static void AddSheetMetalTab(RibbonControl ribbon)
        {
            var tab = new RibbonTab
            {
                Title = LocalizationService.Get("TabSheetMetal", T("Tôn & Laser", "Sheet Metal & Laser")),
                Id = TabSheetMetalId
            };
            ribbon.Tabs.Add(tab);

            tab.Panels.Add(BuildPanel(
                "PANEL_SM_LASER", T("Tôn & Laser", "Laser Cutting"),
                LargeBtn("Laser App", "LASER_APP", RibbonIconHelper.IcoLaser32(),
                    T("Mở tab Laser: vật liệu, khổ tôn, xếp phôi, báo giá (vật tư + mét cắt + đâm thủng + nhát chấn + sơn)",
                        "Open laser settings for material, sheet size, nesting and costing.")),
                new[]
                {
                    SmallBtn(T("Làm sạch nét", "Clean Profiles"), "LASER_CLEAN", RibbonIconHelper.IcoClean16(),
                        T("Dọn nét trùng/vụn (Overkill), nối Polyline khép kín, tách biên dạng ngoài & lỗ khoét, cảnh báo nét hở",
                            "Remove duplicate segments, join profiles and flag open contours.")),
                    SmallBtn(T("Trải phẳng", "Unfold Profile"), "LASER_UNFOLD", RibbonIconHelper.IcoUnfold16(),
                        T("Trải phẳng chi tiết chấn NHIỀU đường chấn từ polyline biên dạng (kích thước ngoài/trong/tâm, góc nhọn hoặc bo cung). K theo DIN 6935 (R/T) hoặc nhập tay; vẽ phôi + đường chấn + chiều/góc",
                            "Unfold a multi-bend profile with a DIN 6935 or custom K-factor.")),
                    SmallBtn(T("Xếp phôi 2D", "Nest Parts"), "LASER_NEST", RibbonIconHelper.IcoNest16(),
                        T("Xếp phôi 2D theo hình bao chữ nhật — dùng để ƯỚC số tấm & báo giá, không thay phần mềm nesting của máy cắt",
                            "Arrange part bounding boxes to estimate sheet use and costing.")),
                    SmallBtn(T("Xuất DXF laser", "Export Laser DXF"), "LASER_DXF_EXPORT", RibbonIconHelper.IcoDxf16(),
                        T("Mỗi phôi một file DXF R2000: layer CUT_OUTER / CUT_INNER / BEND / ENGRAVE, gốc về góc phôi, tên file Mã_VậtLiệu_tDày_SL + danh sách CSV",
                            "Export one R2000 DXF per part with cut, bend and engraving layers and a CSV summary."))
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_SM_BRAKE", T("Chấn thực tế", "Press Brake"),
                null,
                new[]
                {
                    SmallBtn(T("Trải từ khối 3D", "Unfold 3D Part"), "SHEET_UNFOLD3D", RibbonIconHelper.IcoUnfold16(),
                        T("Chọn chi tiết chấn dựng 3D (đùn theo bề rộng): tự đo chiều dày, lấy mặt cắt, trải phẳng nhiều đường chấn + kiểm tra máy chấn",
                            "Measure and section an extruded sheet-metal part to create its flat pattern.")),
                    SmallBtn(T("Kiểm tra chấn", "Check Bends"), "BEND_CHECK", RibbonIconHelper.IcoCheck16(),
                        T("Khuôn V, lực chấn (tấn) từng đường chấn, cánh tối thiểu, lỗ quá gần đường chấn, chiều dài bàn chấn",
                            "Check press brake tonnage, die opening, minimum flange, hole clearance and bed length."))
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_SM_EXPORT", T("Xuất & Tra lệnh", "Export & Commands"),
                null,
                new[]
                {
                    SmallBtn(T("Xuất DXF", "Export DXF"), "DXF_EXPORT", RibbonIconHelper.IcoDxf16(),
                        T("Xuất file DXF sạch chỉ chứa biên dạng cắt CNC/Laser",
                            "Export CNC and laser cut profiles to DXF.")),
                    SmallBtn(T("Tìm lệnh", "Find Commands"), "CADMASTER", RibbonIconHelper.IcoAi16(),
                        T("Gõ mô tả (vd \"trải phẳng\", \"bu lông\", \"bồn\") để mở đúng lệnh — tìm theo từ khóa",
                            "Find a command by keyword."))
                }));
        }

        // ========================================================
        // TAB 2: CƠ KHÍ
        // ========================================================
        private static void AddMechanicalTab(RibbonControl ribbon)
        {
            var tab = new RibbonTab
            {
                Title = LocalizationService.Get("TabMechanical", T("Cơ khí", "Mechanical")),
                Id = TabMechanicalId
            };
            ribbon.Tabs.Add(tab);

            tab.Panels.Add(BuildPanel(
                "PANEL_MECH_CORE", T("Liên kết & Móng", "Fasteners & Base"),
                LargeBtn(T("Cơ khí", "Mech"), "MECH_APP", RibbonIconHelper.IcoMech32(),
                    T("Mở tab Cơ khí trên PaletteSet", "Open Mechanical tab on PaletteSet")),
                new[]
                {
                    SmallBtn(T("Bu lông", "Bolt"), "BOLT_GEN", RibbonIconHelper.IcoBolt16(),
                        T("Chọn đường tròn lỗ → tự ra cỡ M & chiều dài theo chiều dày kẹp; DIN 933/912 + đai ốc DIN 934 + vòng đệm DIN 125 (tách riêng cho BOM)", "Pick hole circles → auto M-size & length from grip; DIN 933/912 + DIN 934 nut + DIN 125 washers")),
                    SmallBtn(T("Lỗ khoan", "Hole"), "HOLE_GEN", RibbonIconHelper.IcoHole16(),
                        T("Khoan lỗ thật vào khối 3D theo cỡ ren: lỗ thông ISO 273, lỗ taro, lỗ bậc DIN 974; hướng theo UCS; đo chiều dày kẹp cho BOLT_GEN", "Cut real holes by thread size (ISO 273 clearance, tapped, DIN 974 counterbore) along UCS Z; measures grip for BOLT_GEN")),
                    SmallBtn(T("Bản mã", "Gusset Plate"), "GUSSET_PLATE", RibbonIconHelper.IcoPlate16(),
                        T("Tạo bản mã liên kết kèm mảng lỗ bu lông", "Create gusset plate with bolt pattern"))
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_MECH_SHAFT_PIPE", T("Thép · Bích · Trục · Ống", "Steel · Flange · Shaft · Pipe"),
                null,
                new[]
                {
                    SmallBtn(T("Thép hình", "Steel"), "STEEL_GEN", RibbonIconHelper.IcoSteel16(),
                        T("Tạo thép hình H/I, U/C, góc L, thép hộp 2D/3D", "Create H/I/U/L/Box structural steel")),
                    SmallBtn(T("Mặt bích", "Flange"), "FLANGE_GEN", RibbonIconHelper.IcoFlange16(),
                        T("Tạo mặt bích tròn + vòng chia lỗ bu lông PCD", "Create circular flange + PCD bolt holes")),
                    SmallBtn(T("Trục bậc", "Shaft"), "SHAFT_GEN", RibbonIconHelper.IcoShaft16(),
                        T("Tạo trục bậc nhiều đoạn (D x L) kèm đường tâm 2D/3D", "Create multi-stepped shaft 2D/3D"))
                },
                new[]
                {
                    SmallBtn(T("Ống SCH40", "Pipe SCH40"), "PIPE_GEN", RibbonIconHelper.IcoPipe16(),
                        T("Tạo đoạn ống công nghiệp DN25–DN200 SCH40", "Create SCH40 pipe DN25-DN200")),
                    SmallBtn(T("Co 90°", "Elbow 90°"), "ELBOW_GEN", RibbonIconHelper.IcoElbow16(),
                        T("Tạo co hàn 90° R=1.5D", "Create 90° weld elbow R=1.5D")),
                    SmallBtn(T("Tuyến ống 3D", "Pipe Route"), "PIPE_ROUTE", RibbonIconHelper.IcoPipe16(),
                        T("Pick các góc tuyến → ống thẳng cắt đúng chiều dài (trừ tâm-đầu co LR ASME B16.9, khe hàn) + co tự động + BOM", "Route pipe: straight cuts minus LR elbow center-to-end, auto elbows, BOM"))
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_MECH_DRAFT", T("Bản vẽ & Kiểm tra", "Drafting & QA"),
                null,
                new[]
                {
                    SmallBtn(T("Bảng lỗ", "Hole Chart"), "HOLE_CHART", RibbonIconHelper.IcoChart16(),
                        T("Gom lỗ theo đường kính (A1, A2… B1…), bảng toạ độ X, Y, Ø, ghi chú taro", "Hole table grouped by diameter")),
                    SmallBtn("Balloon", "AUTO_BALLOON", RibbonIconHelper.IcoBalloon16(),
                        T("Đánh số chi tiết theo đúng số dòng BOM (chọn liên tục nhiều chi tiết)", "Balloons numbered from BOM rows")),
                    SmallBtn(T("Hình chiếu 3D→2D", "Drawing Views"), "DRAWING_VIEWS", RibbonIconHelper.IcoCenter16(),
                        T("Hình chiếu liên kết từ mô hình 3D (VIEWBASE) cho chi tiết/cụm, gợi ý tỷ lệ chuẩn", "Associative views from 3D via VIEWBASE")),
                    SmallBtn(T("Bản vẽ chi tiết", "Detail Sheet"), "DETAIL_SHEET", RibbonIconHelper.IcoPlate16(),
                        T("Tạo layout + khung tên A3 (tên, vật liệu, tỷ lệ) rồi đặt hình chiếu bằng VIEWBASE", "New layout + A3 title block + VIEWBASE")),
                    SmallBtn(T("Ký hiệu hàn", "Weld Symbol"), "WELD_SYMBOL", RibbonIconHelper.IcoWeld16(),
                        T("Chèn ký hiệu mối hàn theo đường chuẩn", "Insert weld symbol"))
                },
                new[]
                {
                    SmallBtn(T("Đường tâm", "Centerline"), "AUTO_CENTERLINE", RibbonIconHelper.IcoCenter16(),
                        T("Tự động vẽ đường tâm chữ thập cho đường tròn/cung tròn", "Auto centerlines for circles/arcs")),
                    SmallBtn(T("Ghi KT", "Auto Dim"), "AUTO_DIM", RibbonIconHelper.IcoDim16(),
                        T("Tự động ghi kích thước cho biên dạng được chọn", "Auto dimension selected geometry")),
                    SmallBtn(T("Kiểm tra", "Check DWG"), "DRAWING_CHECK", RibbonIconHelper.IcoCheck16(),
                        T("Kiểm tra lỗi bản vẽ (nét trùng, biên dạng hở, đối tượng ở Layer 0)", "Check duplicate/open/Layer 0"))
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_MECH_CALC", T("Tính toán chọn", "Design Calcs"),
                null,
                new[]
                {
                    SmallBtn(T("Động cơ", "Motor"), "CALC_MOTOR", RibbonIconHelper.IcoMotor16(),
                        T("Chọn động cơ băng tải / vít me bi / bàn xoay: mô-men, tốc độ, công suất, tỉ số truyền", "Motor sizing: conveyor, ball screw, rotary table")),
                    SmallBtn(T("Ổ lăn L10h", "Bearing Life"), "CALC_BEARING", RibbonIconHelper.IcoGear16(),
                        T("Tuổi thọ ổ bi theo ISO 281 (tải hướng tâm + dọc trục), an toàn tĩnh", "ISO 281 bearing life")),
                    SmallBtn(T("Siết bu lông", "Bolt Torque"), "CALC_BOLT", RibbonIconHelper.IcoBolt16(),
                        T("Lực xiết & mô-men siết theo VDI 2230, khả năng chịu cắt; ghi mô-men vào BOM", "VDI 2230 preload & tightening torque"))
                },
                new[]
                {
                    SmallBtn(T("Trục & then", "Shaft & Key"), "CALC_SHAFT", RibbonIconHelper.IcoShaft16(),
                        T("Ứng suất uốn + xoắn, an toàn tĩnh/mỏi, đường kính tối thiểu; áp suất dập then DIN 6885", "Shaft stress and key check")),
                    SmallBtn(T("Xi lanh khí", "Cylinder"), "CALC_CYLINDER", RibbonIconHelper.IcoPneumatic16(),
                        T("Chọn lòng xi lanh chuẩn theo lực & áp suất, lưu lượng khí Nl/phút", "Pneumatic cylinder sizing")),
                    SmallBtn(T("Mối hàn góc", "Fillet Weld"), "CALC_WELD", RibbonIconHelper.IcoWeld16(),
                        T("Kiểm tra bền mối hàn góc (EN 1993-1-8), khối lượng que hàn cho báo giá", "Fillet weld check"))
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_MECH_SHOPDWG", T("Bản vẽ chế tạo", "Shop Drawings"),
                null,
                new[]
                {
                    SmallBtn(T("KT phôi phẳng", "Flat Dims"), "FLAT_DIM", RibbonIconHelper.IcoDim16(),
                        T("Kích thước toạ độ từ góc chuẩn cho mép, tâm lỗ, đường chấn; gom lỗ theo Ø; bảng lỗ", "Ordinate dimensions for flat patterns")),
                    SmallBtn(T("Phiếu thanh", "Bar Sheet"), "FRAME_CUT_SHEET", RibbonIconHelper.IcoSteel16(),
                        T("Hình phác từng loại thanh: chiều dài cắt, góc vát, mã, SL", "Bar sketches with cut length, miters, qty")),
                    SmallBtn(T("Đánh mã CT", "Part Numbers"), "PART_NUMBER", RibbonIconHelper.IcoBom16(),
                        T("Cấp mã chi tiết theo quy tắc {DuAn}-{Nhom}-{STT}: cùng quy cách cùng mã, giữ mã đã phát hành", "Company part numbering"))
                },
                new[]
                {
                    SmallBtn(T("Thêm sửa đổi", "Add Revision"), "REV_ADD", RibbonIconHelper.IcoCheck16(),
                        T("Ghi lần sửa đổi (ký hiệu, ngày, nội dung, người sửa), đặt tam giác △ và làm mới bảng", "Add revision, markers and table")),
                    SmallBtn(T("Bảng sửa đổi", "Rev Table"), "REV_TABLE", RibbonIconHelper.IcoChart16(),
                        T("Dựng lại bảng sửa đổi tại vị trí cũ trong layout hiện hành", "Refresh revision table")),
                    SmallBtn(T("In bộ PDF", "Plot Set PDF"), "PLOT_SET", RibbonIconHelper.IcoDxf16(),
                        T("In mọi layout theo thứ tự tab ra MỘT file PDF nhiều trang", "Plot all layouts to one multi-page PDF"))
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_MECH_CNC", T("Dọn dẹp & CNC", "Cleanup & CNC"),
                null,
                new[]
                {
                    SmallBtn(T("Sửa thông số", "Edit Params"), "EDIT_PART_PARAMS", RibbonIconHelper.IcoDim16(),
                        T("Chọn cấu kiện đã insert để xem, chỉnh sửa thông số & cập nhật lại hình học", "Inspect & edit inserted part parameters")),
                    SmallBtn(T("Dọn rác", "Purge"), "BATCH_PURGE", RibbonIconHelper.IcoPurge16(),
                        T("Dọn rác sâu Block/Layer không dùng", "Deep purge unused blocks/layers")),
                    SmallBtn(T("Xuất DXF", "Export DXF"), "DXF_EXPORT", RibbonIconHelper.IcoDxf16(),
                        T("Xuất file DXF sạch cho máy cắt CNC", "Export clean DXF for CNC/Laser"))
                }));

            tab.Panels.Add(BuildPanel(
                "PANEL_MECH_STD", T("Tiêu chuẩn & Tính toán", "Standards & Calc"),
                null,
                new[]
                {
                    SmallBtn("Layer ISO", "ISO_LAYERS", RibbonIconHelper.IcoCheck16(),
                        T("Khởi tạo bộ Layer cơ khí chuẩn ISO 128 / ISO 13567", "Create ISO 128/13567 mechanical layers")),
                    SmallBtn(T("Khung tên A0-A4", "Title Block"), "TITLE_BLOCK", RibbonIconHelper.IcoPlate16(),
                        T("Tạo khung bản vẽ A0–A4 (ISO 5457) và khung tên (ISO 7200)", "Create A0-A4 border & ISO 7200 title block")),
                    SmallBtn(T("Khối lượng & CG", "Mass & CG"), "MASS_CALC", RibbonIconHelper.IcoChart16(),
                        T("Khối lượng theo vật liệu của TỪNG chi tiết, bảng theo vật liệu, trọng tâm CG chung, tải mỗi chân/bánh xe", "Per-part material mass, totals by material, combined CG, load per support"))
                },
                new[]
                {
                    SmallBtn(T("Dung sai ISO 286", "ISO 286 Fit"), "TOL_FIT_CHECK", RibbonIconHelper.IcoDim16(),
                        T("Tra lắp ghép ISO 286 (H7/g6, H7/p6...) & chèn ký hiệu độ nhám Ra / GD&T", "ISO 286 fit lookup & Ra/GD&T symbol")),
                    SmallBtn(T("Gắn lắp ghép", "Assign Fit"), "FIT_ASSIGN", RibbonIconHelper.IcoDim16(),
                        T("Chọn chi tiết → gợi ý kiểu lắp theo ứng dụng (ổ lăn, chốt, bạc ép…) → lưu vào metadata + ghi chú sai lệch", "Assign ISO 286 fit by application, store in part metadata")),
                    SmallBtn(T("Kiểm tra dầm", "Beam Check"), "BEAM_CHECK", RibbonIconHelper.IcoSteel16(),
                        T("Độ võng ≤ L/500 & ứng suất uốn của thanh khung chịu tải (SHS/RHS/nhôm định hình), tải tối đa còn đạt", "Deflection & bending stress check of frame members")),
                    SmallBtn(T("Va chạm 3D", "Clash Check"), "CLASH_CHECK", RibbonIconHelper.IcoCheck16(),
                        T("Tìm các khối 3D chồng lấn (kể cả trong block bu lông), vẽ khối giao lên layer MECH_CLASH", "Find interfering solids, mark intersections"))
                }));
        }

        // ========================================================
        // SHARED RIBBON PANEL BUILDERS (FLAT, NO-COLLAPSE)
        // ========================================================
        private static RibbonPanel BuildPanel(
            string id,
            string title,
            RibbonButton? largeButton,
            RibbonButton[] stack1,
            RibbonButton[]? stack2 = null,
            RibbonButton[]? stack3 = null)
        {
            var source = new RibbonPanelSource { Title = title, Id = id };
            if (largeButton != null) source.Items.Add(largeButton);
            AddRowStack(source, stack1);
            if (stack2 != null && stack2.Length > 0) AddRowStack(source, stack2);
            if (stack3 != null && stack3.Length > 0) AddRowStack(source, stack3);
            return new RibbonPanel
            {
                Source = source,
                ResizeStyle = (RibbonResizeStyles)0
            };
        }

        private static void AddRowStack(RibbonPanelSource source, RibbonButton[] buttons)
        {
            var rowPanel = new RibbonRowPanel
            {
                ResizeStyle = RibbonItemResizeStyles.NoResize
            };
            for (int i = 0; i < buttons.Length; i++)
            {
                if (i > 0) rowPanel.Items.Add(new RibbonRowBreak());
                rowPanel.Items.Add(buttons[i]);
            }
            source.Items.Add(rowPanel);
        }

        private static RibbonButton LargeBtn(string text, string command, ImageSource icon, string tooltip) => new()
        {
            Text = text,
            ShowText = true,
            ShowImage = true,
            Size = RibbonItemSize.Large,
            Orientation = Orientation.Vertical,
            CommandParameter = command,
            CommandHandler = CommandHandler,
            LargeImage = icon,
            Image = icon,
            ResizeStyle = RibbonItemResizeStyles.NoResize,
            ToolTip = new RibbonToolTip { Title = $"{text.Replace("\n", " ")} ({command})", Content = tooltip }
        };

        private static RibbonButton SmallBtn(string text, string command, ImageSource icon, string tooltip) => new()
        {
            Text = text,
            ShowText = true,
            ShowImage = true,
            Size = RibbonItemSize.Standard,
            Orientation = Orientation.Horizontal,
            CommandParameter = command,
            CommandHandler = CommandHandler,
            Image = icon,
            ResizeStyle = RibbonItemResizeStyles.NoResize,
            ToolTip = new RibbonToolTip { Title = $"{text} ({command})", Content = tooltip }
        };
    }
}
