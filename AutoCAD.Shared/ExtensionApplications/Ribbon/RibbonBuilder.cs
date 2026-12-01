using System;
using System.Windows.Controls;
using Autodesk.Windows;

namespace AutoCAD.Shared.Utils
{
    public static class RibbonBuilder
    {
        private const string TabSheetMetalId = "TAB_AI_SHEETMETAL";
        private const string TabMechanicalId = "TAB_MECHANICAL_CAD";
        private const string TabDeepTechId = "TAB_DEEPTECH_3D";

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

            // Remove existing tabs to refresh cleanly
            RemoveExistingTab(ribbon, "TAB_CAD_MASTER_2025");
            RemoveExistingTab(ribbon, TabSheetMetalId);
            RemoveExistingTab(ribbon, TabMechanicalId);
            RemoveExistingTab(ribbon, TabDeepTechId);

            // ========================================================
            // TAB 1: AI SHEET METAL (GIA CÔNG KIM LOẠI TẤM & LASER)
            // ========================================================
            var tabSheetMetal = new RibbonTab
            {
                Title = "AI SHEET METAL",
                Id = TabSheetMetalId,
                IsActive = true
            };
            ribbon.Tabs.Add(tabSheetMetal);

            tabSheetMetal.Panels.Add(CreateSheetMetalTakeoffPanel());
            tabSheetMetal.Panels.Add(CreateSheetMetalBendingPanel());
            tabSheetMetal.Panels.Add(CreateSheetMetalNestingPanel());
            tabSheetMetal.Panels.Add(CreateSheetMetalAiPanel());

            // ========================================================
            // TAB 2: MECHANICAL CAD (CƠ KHÍ CHẾ TẠO THEO DOCS)
            // ========================================================
            var tabMechanical = new RibbonTab
            {
                Title = "MECHANICAL CAD",
                Id = TabMechanicalId
            };
            ribbon.Tabs.Add(tabMechanical);

            tabMechanical.Panels.Add(CreateMechFastenersPanel());
            tabMechanical.Panels.Add(CreateMechPartsPanel());
            tabMechanical.Panels.Add(CreateMechStructuralPanel());
            tabMechanical.Panels.Add(CreateMechPipingPanel());
            tabMechanical.Panels.Add(CreateMechSymbolsPanel());
            tabMechanical.Panels.Add(CreateMechDraftingPanel());
            tabMechanical.Panels.Add(CreateMechQualityPanel());

            // ========================================================
            // TAB 3: DEEP-TECH 3D (SCAN-TO-CAD & BỒN BỂ ÁP LỰC SILO)
            // ========================================================
            var tabDeepTech = new RibbonTab
            {
                Title = "DEEP-TECH 3D",
                Id = TabDeepTechId
            };
            ribbon.Tabs.Add(tabDeepTech);

            tabDeepTech.Panels.Add(CreateScanToCadPanel());
            tabDeepTech.Panels.Add(CreatePressureVesselPanel());
            tabDeepTech.Panels.Add(CreateDesktopShortcutPanel());
        }

        private static void RemoveExistingTab(RibbonControl ribbon, string tabId)
        {
            var existing = ribbon.FindTab(tabId);
            if (existing != null) ribbon.Tabs.Remove(existing);
        }

        // ========================================================
        // TAB 1: AI SHEET METAL PANELS
        // ========================================================
        private static RibbonPanel CreateSheetMetalTakeoffPanel()
        {
            var source = new RibbonPanelSource { Title = "1. Bóc Tách / Takeoff", Id = "PANEL_SM_TAKEOFF" };
            var panel = new RibbonPanel { Source = source };

            var btnClean = new RibbonButton
            {
                Text = "Dọn Nét &\nBóc Tách Bản Vẽ",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "LASER_CLEAN",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreateCleanupIcon(),
                Image = RibbonIconHelper.CreateCleanupIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Dọn Nét & Bóc Tách (LASER_CLEAN) | Clean & Takeoff",
                    Content = "• Xóa nét đè, nét vụn (Overkill).\n• Nối các đoạn rời thành Polyline khép kín.\n• Phân tách viền ngoài (Outer) và lỗ khoét trong (Holes).\n• Khoanh đỏ cảnh báo các đường nét bị hở."
                }
            };
            source.Items.Add(btnClean);
            return panel;
        }

        private static RibbonPanel CreateSheetMetalBendingPanel()
        {
            var source = new RibbonPanelSource { Title = "2. Chấn Gấp / Bending", Id = "PANEL_SM_BENDING" };
            var panel = new RibbonPanel { Source = source };

            var btnUnfold = new RibbonButton
            {
                Text = "Trải Phẳng Chấn\nK-Factor (DIN)",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "LASER_UNFOLD",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreateSheetMetalBendIcon(),
                Image = RibbonIconHelper.CreateSheetMetalBendIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Trải Phẳng Chấn K-Factor (LASER_UNFOLD) | Sheet Metal Unfold",
                    Content = "• Chuẩn DIN 6935 cho Thép SS400, Inox 304, Nhôm A5052.\n• Tính độ giãn nở kim loại (Bend Allowance & Setback).\n• Khai triển phôi phẳng và tự động vẽ đường tim chấn nét đứt."
                }
            };
            source.Items.Add(btnUnfold);
            return panel;
        }

        private static RibbonPanel CreateSheetMetalNestingPanel()
        {
            var source = new RibbonPanelSource { Title = "3. Xếp Phôi & Báo Giá / Nesting", Id = "PANEL_SM_NESTING" };
            var panel = new RibbonPanel { Source = source };

            var btnApp = new RibbonButton
            {
                Text = "Bảng Xếp Phôi\n& Báo Giá Laser",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "LASER_APP",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreateLaserNestingIcon(),
                Image = RibbonIconHelper.CreateLaserNestingIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Bảng Điều Khiển Xếp Phôi & Báo Giá (LASER_APP) | Nesting Dashboard",
                    Content = "• Xếp phôi tự động lên khổ tôn 1.2x2.4m, 1.5x3.0m.\n• Tính tổng mét cắt, đếm số lần đâm thủng, khối lượng tôn.\n• Xuất bảng báo giá CAD Table và file Excel trong 30 giây."
                }
            };
            source.Items.Add(btnApp);

            var btnNest = new RibbonButton
            {
                Text = "Xếp Tôn\nTự Động (2D)",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "LASER_NEST",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreateLaserNestingIcon(),
                Image = RibbonIconHelper.CreateLaserNestingIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Xếp Phôi Tự Động (LASER_NEST) | Auto Nest 2D",
                    Content = "Tự động sắp đặt phôi lên tấm tôn và tối ưu diện tích."
                }
            };
            source.Items.Add(btnNest);

            var btnDxf = new RibbonButton
            {
                Text = "Xuất DXF Sạch\nCho Cắt Laser",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "DXF_EXPORT",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreateDxfExportIcon(),
                Image = RibbonIconHelper.CreateDxfExportIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Xuất File DXF Sạch (DXF_EXPORT) | Clean DXF Export",
                    Content = "Xuất trực tiếp file DXF sạch chỉ chứa biên dạng cắt cho phần mềm CypCut/CNC Laser, loại bỏ kích thước và chữ thừa."
                }
            };
            source.Items.Add(btnDxf);

            return panel;
        }

        private static RibbonPanel CreateSheetMetalAiPanel()
        {
            var source = new RibbonPanelSource { Title = "Trợ Lý AI / Assistant", Id = "PANEL_SM_AI" };
            var panel = new RibbonPanel { Source = source };

            var btnAi = new RibbonButton
            {
                Text = "Trợ Lý AI\nSheet Metal",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "CADMASTER",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreateAiAssistantIcon(),
                Image = RibbonIconHelper.CreateAiAssistantIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Trợ Lý AI Sheet Metal (CADMASTER) | AI Assistant",
                    Content = "Bảng điều khiển AI WPF thông minh, nhận lệnh tiếng Việt tự nhiên."
                }
            };
            source.Items.Add(btnAi);
            return panel;
        }

        // ========================================================
        // TAB 2: MECHANICAL CAD TOOLKIT PANELS
        // ========================================================
        private static RibbonPanel CreateMechFastenersPanel()
        {
            var source = new RibbonPanelSource { Title = "Liên Kết / Fasteners", Id = "PANEL_MECH_FASTENERS" };
            var panel = new RibbonPanel { Source = source };

            var btnHole = new RibbonButton
            {
                Text = "Tạo Lỗ Khoan\nHole Generator",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "HOLE_GEN",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreateHoleIcon(),
                Image = RibbonIconHelper.CreateHoleIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Tạo Lỗ Khoan Tham Số (HOLE_GEN) | Hole Generator",
                    Content = "Tạo lỗ xuyên suốt, lỗ bậc (Counterbore), lỗ chìm (Countersink), lỗ taro ren ở cả 2D và 3D Solid."
                }
            };
            source.Items.Add(btnHole);

            var btnBolt = new RibbonButton
            {
                Text = "Bu Lông & Đai Ốc\nBolt Assembly",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "BOLT_GEN",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreateBoltIcon(),
                Image = RibbonIconHelper.CreateBoltIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Lắp Cụm Bu Lông Tiêu Chuẩn (BOLT_GEN) | Bolt Assembly",
                    Content = "Bu lông lục giác DIN 933, lục giác chìm DIN 912 kèm đai ốc và vòng đệm M6 - M24."
                }
            };
            source.Items.Add(btnBolt);

            return panel;
        }

        private static RibbonPanel CreateMechPartsPanel()
        {
            var source = new RibbonPanelSource { Title = "Chi Tiết Máy / Mechanism", Id = "PANEL_MECH_PARTS" };
            var panel = new RibbonPanel { Source = source };

            var btnFlange = new RibbonButton
            {
                Text = "Mặt Bích PCD\nFlange Pattern",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "FLANGE_GEN",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreateFlangeIcon(),
                Image = RibbonIconHelper.CreateFlangeIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Tạo Mặt Bích & Vòng Chia Lỗ PCD (FLANGE_GEN) | Flange Generator",
                    Content = "Tạo mặt bích tròn với vòng chia bu lông PCD, đường kính ngoài, đường kính trong và số lỗ phân bố đều."
                }
            };
            source.Items.Add(btnFlange);

            var btnShaft = new RibbonButton
            {
                Text = "Trục Bậc Cơ Khí\nStepped Shaft",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "SHAFT_GEN",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreateShaftIcon(),
                Image = RibbonIconHelper.CreateShaftIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Tạo Trục Bậc Tham Số (SHAFT_GEN) | Shaft Generator",
                    Content = "Tự động sinh trục bậc nhiều đoạn (Đường kính x Chiều dài) kèm đường tâm, vát mép và 3D Solid."
                }
            };
            source.Items.Add(btnShaft);

            return panel;
        }

        private static RibbonPanel CreateMechStructuralPanel()
        {
            var source = new RibbonPanelSource { Title = "Kết Cấu Thép / Steel", Id = "PANEL_MECH_STEEL" };
            var panel = new RibbonPanel { Source = source };

            var btnBeam = new RibbonButton
            {
                Text = "Dầm Thép H / I\nSteel Beam",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "STEEL_GEN",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreateSteelBeamIcon(),
                Image = RibbonIconHelper.CreateSteelBeamIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Dầm Thép H/I/U/V (STEEL_GEN) | Steel Section Generator",
                    Content = "Tạo dầm, cột thép hình H200x200, I250, U-Channel, Thép hộp trong không gian 2D và 3D Solid."
                }
            };
            source.Items.Add(btnBeam);

            var btnGusset = new RibbonButton
            {
                Text = "Bản Mã Liên Kết\nGusset Plate",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "GUSSET_PLATE",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreateSteelBeamIcon(),
                Image = RibbonIconHelper.CreateSteelBeamIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Bản Mã Liên Kết (GUSSET_PLATE) | Gusset Plate Generator",
                    Content = "Tạo bản mã thép vát góc kèm mảng lỗ bu lông liên kết kết cấu dầm cột."
                }
            };
            source.Items.Add(btnGusset);

            return panel;
        }

        private static RibbonPanel CreateMechPipingPanel()
        {
            var source = new RibbonPanelSource { Title = "Đường Ống / Piping", Id = "PANEL_MECH_PIPING" };
            var panel = new RibbonPanel { Source = source };

            var btnPipe = new RibbonButton
            {
                Text = "Đoạn Ống Dẫn\nPipe Generator",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "PIPE_GEN",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreatePipeIcon(),
                Image = RibbonIconHelper.CreatePipeIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Đoạn Ống Tiêu Chuẩn (PIPE_GEN) | Pipe Generator",
                    Content = "Tạo tuyến ống thép DN25..DN200 chuẩn ASME B36.10 SCH40/SCH80."
                }
            };
            source.Items.Add(btnPipe);

            var btnElbow = new RibbonButton
            {
                Text = "Co Hàn 90°\nElbow Fitting",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "ELBOW_GEN",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreatePipeIcon(),
                Image = RibbonIconHelper.CreatePipeIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Co Cút Hàn 90 Độ (ELBOW_GEN) | Pipe Elbow 90",
                    Content = "Tạo cút co hàn 90 độ R=1.5D chuẩn công nghiệp."
                }
            };
            source.Items.Add(btnElbow);

            return panel;
        }

        private static RibbonPanel CreateMechSymbolsPanel()
        {
            var source = new RibbonPanelSource { Title = "Ký Hiệu & Bảng / Symbols", Id = "PANEL_MECH_SYMBOLS" };
            var panel = new RibbonPanel { Source = source };

            var btnHoleChart = new RibbonButton
            {
                Text = "Bảng Tọa Độ Lỗ\nHole Table",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "HOLE_CHART",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreateHoleChartIcon(),
                Image = RibbonIconHelper.CreateHoleChartIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Bảng Tọa Độ Lỗ Khoan (HOLE_CHART) | Hole Table",
                    Content = "Tự động gắn tag (H1, H2...) cho các lỗ và tạo bảng tọa độ X, Y, Đường kính %%cD vào bản vẽ."
                }
            };
            source.Items.Add(btnHoleChart);

            var btnBalloon = new RibbonButton
            {
                Text = "Đánh Số Balloon\nItem Balloon",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "AUTO_BALLOON",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreateBalloonIcon(),
                Image = RibbonIconHelper.CreateBalloonIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Đánh Số Chi Tiết (AUTO_BALLOON) | Auto Balloon",
                    Content = "Chèn bóng tròn đánh số chi tiết lắp ráp liên kết bảng BOM."
                }
            };
            source.Items.Add(btnBalloon);

            var btnWeld = new RibbonButton
            {
                Text = "Ký Hiệu Hàn\nWeld Symbol",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "WELD_SYMBOL",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreateBalloonIcon(),
                Image = RibbonIconHelper.CreateBalloonIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Ký Hiệu Mối Hàn (WELD_SYMBOL) | Welding Symbol",
                    Content = "Chèn đường chuẩn và ký hiệu mối hàn góc/giáp mối theo tiêu chuẩn kỹ thuật."
                }
            };
            source.Items.Add(btnWeld);

            return panel;
        }

        private static RibbonPanel CreateMechDraftingPanel()
        {
            var source = new RibbonPanelSource { Title = "Lập Bản Vẽ & Xuất / Drafting", Id = "PANEL_MECH_DRAFTING" };
            var panel = new RibbonPanel { Source = source };

            var btnCenter = new RibbonButton
            {
                Text = "Vẽ Đường Tâm\nAuto Centerline",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "AUTO_CENTERLINE",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreateHoleIcon(),
                Image = RibbonIconHelper.CreateHoleIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Vẽ Đường Tâm Tự Động (AUTO_CENTERLINE) | Auto Centerline",
                    Content = "Quét chọn đường tròn / cung tròn để tự động vẽ đường tâm chữ thập chuẩn kỹ thuật."
                }
            };
            source.Items.Add(btnCenter);

            var btnDim = new RibbonButton
            {
                Text = "Ghi Kích Thước\nAuto Dimension",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "AUTO_DIM",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreateHoleIcon(),
                Image = RibbonIconHelper.CreateHoleIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Ghi Kích Thước Tự Động (AUTO_DIM) | Auto Dimension",
                    Content = "Tự động đo kích thước chiều dài, chiều rộng, đường kính cho các biên dạng hình học."
                }
            };
            source.Items.Add(btnDim);

            var btnDxf = new RibbonButton
            {
                Text = "Xuất DXF CNC\nClean DXF Export",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "DXF_EXPORT",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreateDxfExportIcon(),
                Image = RibbonIconHelper.CreateDxfExportIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Xuất File DXF Cho CNC (DXF_EXPORT) | Clean DXF Export",
                    Content = "Xuất các chi tiết được chọn sang file DXF sạch cho máy cắt CNC / Laser."
                }
            };
            source.Items.Add(btnDxf);

            return panel;
        }

        private static RibbonPanel CreateMechQualityPanel()
        {
            var source = new RibbonPanelSource { Title = "Kiểm Tra & Dọn Dẹp / Quality", Id = "PANEL_MECH_QUALITY" };
            var panel = new RibbonPanel { Source = source };

            var btnCheck = new RibbonButton
            {
                Text = "Kiểm Tra Lỗi Vẽ\nDrawing Inspector",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "DRAWING_CHECK",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreateDrawingCheckIcon(),
                Image = RibbonIconHelper.CreateDrawingCheckIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Kiểm Tra Lỗi Bản Vẽ (DRAWING_CHECK) | Drawing Quality Checker",
                    Content = "Phát hiện nét trùng lặp (Duplicates), biên dạng hở (Open profiles), đối tượng vẽ sai Layer."
                }
            };
            source.Items.Add(btnCheck);

            var btnPurge = new RibbonButton
            {
                Text = "Dọn Rác Bản Vẽ\nDeep Purge",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "BATCH_PURGE",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreateDrawingCheckIcon(),
                Image = RibbonIconHelper.CreateDrawingCheckIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Dọn Rác Sâu (BATCH_PURGE) | Deep Purge Drawing",
                    Content = "Dọn dẹp triệt để các Block, Layer, RegApp không dùng giúp file CAD nhẹ và mượt mà hơn."
                }
            };
            source.Items.Add(btnPurge);

            var btnSuite = new RibbonButton
            {
                Text = "Mechanical Suite\nBảng Điều Khiển",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "MECH_APP",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreateShaftIcon(),
                Image = RibbonIconHelper.CreateShaftIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Bộ Công Cụ Cơ Khí Toàn Diện (MECH_APP) | Mechanical Suite",
                    Content = "Mở giao diện điều khiển trung tâm với đầy đủ các công cụ theo tài liệu Mechanical CAD Toolkit."
                }
            };
            source.Items.Add(btnSuite);

            return panel;
        }

        // ========================================================
        // TAB 3: DEEP-TECH 3D (SCAN & VESSEL) PANELS
        // ========================================================
        private static RibbonPanel CreateScanToCadPanel()
        {
            var source = new RibbonPanelSource { Title = "Scan-to-CAD (B-Rep)", Id = "PANEL_DT_SCAN" };
            var panel = new RibbonPanel { Source = source };

            var btnApp = new RibbonButton
            {
                Text = "Mesh to Solid\n(Scan-to-CAD)",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "MESHTOSOLID",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreateScanToSolidIcon(),
                Image = RibbonIconHelper.CreateScanToSolidIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Chuyển Đổi Scan Sang Solid B-Rep (MESHTOSOLID) | Mesh to Solid",
                    Content = "Chuyển lưới tam giác 3D Scan (STL/OBJ/SubDMesh) thành khối AcDb3dSolid cơ khí CNC B-Rep."
                }
            };
            source.Items.Add(btnApp);

            var btnFit = new RibbonButton
            {
                Text = "Fit Mặt Trụ & Lỗ\nFit Cylinders",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "MESH_FITPRIMITIVES",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreateScanToSolidIcon(),
                Image = RibbonIconHelper.CreateScanToSolidIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Nhận Diện Mặt Trụ & Lỗ Khoan (MESH_FITPRIMITIVES) | Fit Primitives",
                    Content = "Tự động phát hiện đường tâm trục và bán kính lỗ khoan trên mô hình scan."
                }
            };
            source.Items.Add(btnFit);

            return panel;
        }

        private static RibbonPanel CreatePressureVesselPanel()
        {
            var source = new RibbonPanelSource { Title = "Bồn Bể Áp Lực & Silo", Id = "PANEL_DT_VESSEL" };
            var panel = new RibbonPanel { Source = source };

            var btnApp = new RibbonButton
            {
                Text = "Thiết Kế Bồn\nASME VIII / Silo",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "VESSEL_APP",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreatePressureVesselIcon(),
                Image = RibbonIconHelper.CreatePressureVesselIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Thiết Kế Bồn Bể Áp Lực & Silo (VESSEL_APP) | Pressure Vessel Designer",
                    Content = "Tính toán độ dày ASME Section VIII, tự động dựng 3D Solid bồn, bổ bản vẽ 2D + Dim và xuất BOM vật tư."
                }
            };
            source.Items.Add(btnApp);

            var btnGen3D = new RibbonButton
            {
                Text = "Dựng 3D Nhanh\nQuick 3D Model",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "VESSEL_GEN3D",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreatePressureVesselIcon(),
                Image = RibbonIconHelper.CreatePressureVesselIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Dựng Nhanh 3D Solid (VESSEL_GEN3D) | Quick 3D Vessel",
                    Content = "Dựng nhanh mô hình bồn 3D Solid trực tiếp tại điểm chỉ định."
                }
            };
            source.Items.Add(btnGen3D);

            return panel;
        }

        private static RibbonPanel CreateDesktopShortcutPanel()
        {
            var source = new RibbonPanelSource { Title = "Lối Tắt / Utilities", Id = "PANEL_DT_UTILS" };
            var panel = new RibbonPanel { Source = source };

            var btnShortcut = new RibbonButton
            {
                Text = "Tạo Lối Tắt\nDesktop Shortcut",
                ShowText = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                CommandParameter = "MAKESHORTCUT",
                CommandHandler = CommandHandler,
                LargeImage = RibbonIconHelper.CreateAiAssistantIcon(),
                Image = RibbonIconHelper.CreateAiAssistantIcon(),
                ToolTip = new RibbonToolTip
                {
                    Title = "Tạo Lối Tắt Khởi Động (MAKESHORTCUT) | Create Desktop Shortcut",
                    Content = "Tạo biểu tượng Desktop khởi động AutoCAD 2025 nạp sẵn toàn bộ các thanh Ribbon Tab chuyên nghiệp."
                }
            };
            source.Items.Add(btnShortcut);

            return panel;
        }
    }
}
